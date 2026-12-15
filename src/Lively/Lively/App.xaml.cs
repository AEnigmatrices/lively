using CommandLine;
using GrpcDotNetNamedPipes;
using Lively.Commandline;
using Lively.Common;
using Lively.Common.Factories;
using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.Services;
using Lively.Core;
using Lively.Core.Display;
using Lively.Core.Suspend;
using Lively.Core.Watchdog;
using Lively.Core.Wallpapers;
using Lively.Factories;
using Lively.Grpc.Common.Proto.Commands;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Grpc.Common.Proto.Display;
using Lively.Grpc.Common.Proto.Update;
using Lively.Helpers;
using Lively.Models.Enums;
using Lively.Models.Services;
using Lively.RPC;
using Lively.Services;
using Lively.ViewModels;
using Lively.Views.WindowMsg;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using static Lively.Common.CommandlineArgs;

namespace Lively
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly NamedPipeServer grpcServer;
        private readonly RpcServerLifetime rpcLifetime = new RpcServerLifetime();
        private readonly IDesktopCore desktopCore;
        private readonly ScreensaverService screensaverService;
        private readonly RunnerService runnerService;
        private readonly WatchdogProcess watchdogService;
        private readonly Playback playbackService;
        private readonly PlayerInputReleaseTracker playerInputReleases;
        private int quitRequested;
        // Intentionally retained until OS process teardown, including shutdown of background writers.
        private static CoreInstanceLease instanceLease;

        private readonly IServiceProvider _serviceProvider;
        /// <summary>
        /// Gets the <see cref="IServiceProvider"/> instance for the current application instance.
        /// </summary>
        public static IServiceProvider Services
        {
            get
            {
                IServiceProvider serviceProvider = ((App)Current)._serviceProvider;
                return serviceProvider ?? throw new InvalidOperationException("The service provider is not initialized");
            }
        }
        public static bool IsExclusiveScreensaverMode { get; private set; }

        public App()
        {
            // Commandline args, first element is application path.
            var commandArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
            try
            {
                instanceLease = CoreInstanceLease.TryAcquire(
                    Constants.SingleInstance.UniqueAppName,
                    Constants.SingleInstance.DataWriterMutexName,
                    out var sameSession);

                if (instanceLease == null)
                {
                    if (sameSession)
                    {
                        // Only the fork endpoint for this Windows user and session.
                        // A bounded synchronous call avoids discarding an unfinished RPC on exit.
                        var channel = new NamedPipeChannel(".", Constants.SingleInstance.GrpcPipeServerName,
                            new NamedPipeChannelOptions
                            {
                                CurrentUserOnly = true,
                                ImpersonationLevel = TokenImpersonationLevel.Identification,
                                ConnectionTimeout = 5000
                            });
                        var client = new CommandsService.CommandsServiceClient(channel);
                        var request = new AutomationCommandRequest();
                        request.Args.AddRange(commandArgs.Length != 0 ? commandArgs : ["--showApp", "true"]);
                        _ = client.AutomationCommand(request, deadline: DateTime.UtcNow.AddSeconds(5));
                    }
                    else
                    {
                        _ = MessageBox.Show("The fork is already running in another session for this Windows user.",
                            "Lively Wallpaper (personal fork)");
                    }

                    QuitApp();
                    return;
                }
            }
            catch (Exception e)
            {
                // Failure to acquire or contact the fork never falls back to official Lively.
                _ = MessageBox.Show($"Failed to establish fork instance ownership or communication:\n{e.Message}",
                    "Lively Wallpaper (personal fork)");
                QuitApp();
                return;
            }
            // Parse commands (if any) before configuring services
            if (commandArgs.Length != 0)
            {
                var opts = new ScreenSaverOptions();
                Parser.Default.ParseArguments<ScreenSaverOptions>(commandArgs)
                    .WithParsed((x) => opts = x)
                    .WithNotParsed((x) => Debug.WriteLine(x));

                if (opts.ShowExclusive != null)
                    IsExclusiveScreensaverMode = opts.ShowExclusive == true && !PackageUtil.IsRunningAsPackaged;
            }

            try
            {
                StartupStoragePolicy.PrepareForkStorage();
            }
            catch (Exception e)
            {
                _ = MessageBox.Show($"Fork storage validation failed:\n{e.Message}", "Lively Wallpaper (personal fork)");
                QuitApp();
                return;
            }

            SetupUnhandledExceptionLogging();
            Logger.Info(LogUtil.GetHardwareInfo());

            //App() -> OnStartup() -> App.Startup event.
            _serviceProvider = ConfigureServices();
            IUserSettingsService userSettings;
            try
            {
                userSettings = Services.GetRequiredService<IUserSettingsService>();
            }
            catch (Exception error)
            {
                Logger.Error(error, "Application settings could not be loaded.");
                _ = MessageBox.Show($"Application settings could not be loaded. Startup stopped without resetting unreadable data.\n{error.Message}",
                    "Lively Wallpaper (personal fork)");
                QuitApp();
                return;
            }
            desktopCore = Services.GetRequiredService<IDesktopCore>();
            screensaverService = (ScreensaverService)Services.GetRequiredService<IScreensaverService>();
            runnerService = (RunnerService)Services.GetRequiredService<IRunnerService>();
            watchdogService = (WatchdogProcess)Services.GetRequiredService<IWatchdogService>();
            playbackService = (Playback)Services.GetRequiredService<IPlayback>();
            playerInputReleases = Services.GetRequiredService<PlayerInputReleaseTracker>();
            grpcServer = ConfigureGrpcServer();

            try
            {
                // Run startup tasks.
                Services.GetRequiredService<AppInitializer>().Run();
                // Set application language.
                Services.GetRequiredService<IResourceService>().SetCulture(userSettings.Settings.Language);
                Services.GetRequiredService<WndProcMsgWindow>().Show();
                Services.GetRequiredService<RawInputMsgWindow>().Show();
                Services.GetRequiredService<IPlayback>().Start();
                Services.GetRequiredService<ISystray>();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                MessageBox.Show(ex.ToString(), ex.Message, MessageBoxButton.OK, MessageBoxImage.Error);
                QuitApp();
                return;
            }

            Services.GetRequiredService<WndProcMsgWindow>().WindowMessageReceived += (s, args) =>
            {
                if (args.Message == (uint)NativeMethods.WM.ENDSESSION)
                {
                    QuitApp();
                }
                else if (args.Message == (uint)NativeMethods.WM.QUERYENDSESSION)
                {
                    // ENDSESSION_CLOSEAPP
                    if (args.LParam != IntPtr.Zero && args.LParam == (IntPtr)0x00000001)
                    {
                        // Keep both instance guards until process termination, even if shutdown is canceled.
                        //The app is being queried if it can close for an update.
                        _ = NativeMethods.RegisterApplicationRestart(
                            null,
                            (int)NativeMethods.RestartFlags.RESTART_NO_CRASH |
                            (int)NativeMethods.RestartFlags.RESTART_NO_HANG |
                            (int)NativeMethods.RestartFlags.RESTART_NO_REBOOT);

                        args.Result = (IntPtr)1;
                    }
                }
            };

            // System notification.
            Services.GetRequiredService<IDesktopCore>().WallpaperError += (s, e) =>
            {
                if (!Services.GetRequiredService<IRunnerService>().IsVisibleUI)
                    Services.GetRequiredService<ISystray>().ShowBalloonNotification(4000, Lively.Properties.Resources.TextError, e.Message);
            };

            if (IsExclusiveScreensaverMode)
            {
                Logger.Info("Starting in exclusive screensaver mode, skipping wallpaper restore..");
                var screenSaverService = Services.GetRequiredService<IScreensaverService>();
                screenSaverService.Stopped += (_, _) => {
                    App.QuitApp();
                };
                // Custom theme resources are not this early, make sure not to call any window or control using it.
                _ = StartExclusiveScreensaverAsync(screenSaverService);
            }
            else
            {
                // Restore wallpaper(s) from previous run.
                Services.GetRequiredService<IDesktopCore>().RestoreWallpaper();
            }

            // First run setup wizard show.
            if (userSettings.Settings.IsFirstRun)
                Services.GetRequiredService<IRunnerService>().ShowUI();

            if (userSettings.Settings.SystemTaskbarTheme != TaskbarTheme.none)
                Services.GetRequiredService<ITransparentTbService>().Start(userSettings.Settings.SystemTaskbarTheme);

            _ = WindowsStartup.TrySetStartup(userSettings.Settings.Startup);

            // Need to load theme later stage of startup to update.
            this.Startup += (s, e) => {
                ChangeTheme(userSettings.Settings.ApplicationTheme);
            };

            //Ref: https://github.com/Kinnara/ModernWpf/blob/master/ModernWpf/Helpers/ColorsHelper.cs
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) => {
                if (e.Category == Microsoft.Win32.UserPreferenceCategory.General)
                {
                    if (userSettings.Settings.ApplicationTheme == Models.Enums.AppTheme.Auto)
                    {
                        ChangeTheme(Models.Enums.AppTheme.Auto);
                    }
                }
            };

            this.SessionEnding += (s, e) => {
                if (e.ReasonSessionEnding == ReasonSessionEnding.Shutdown || e.ReasonSessionEnding == ReasonSessionEnding.Logoff)
                {
                    e.Cancel = true;
                    QuitApp();
                }
            };

        }

        private IServiceProvider ConfigureServices()
        {
            //TODO: Logger abstraction.
            var provider = new ServiceCollection()
                // Singleton
                .AddSingleton<IUserSettingsService, UserSettingsService>()
                .AddSingleton<IDesktopCore, WinDesktopCore>()
                .AddSingleton<IWatchdogService, WatchdogProcess>()
                .AddSingleton(_ => new PlayerInputReleaseTracker())
                .AddSingleton<IDisplayManager, DisplayManager>()
                .AddSingleton<IScreensaverService, ScreensaverService>()
                .AddSingleton<IPlayback, Playback>()
                .AddSingleton<IRunnerService, RunnerService>()
                .AddSingleton<ISystray, Systray>()
                .AddSingleton<IAppUpdaterService, GithubUpdaterService>()
                .AddSingleton<ITransparentTbService, TranslucentTBService>()
                .AddSingleton<RawInputMsgWindow>()
                .AddSingleton<WndProcMsgWindow>()
                .AddSingleton(rpcLifetime)
                .AddSingleton<WinDesktopCoreServer>()
                .AddSingleton<DisplayManagerServer>()
                .AddSingleton<UserSettingsServer>()
                .AddSingleton<CommandsServer>()
                .AddSingleton<AppUpdateServer>()
                .AddSingleton<IResourceService, ResourceService>()
                .AddSingleton<IWindowService, WindowService>()
                // Transient
                .AddTransient<AppInitializer>()
                .AddTransient<LibraryPreviewViewModel>()
                .AddTransient<DiagnosticViewModel>()
                .AddTransient<IWallpaperLibraryFactory, WallpaperLibraryFactory>()
                .AddTransient<IWallpaperPluginFactory>(services => new WallpaperPluginFactory(
                    services.GetRequiredService<ILivelyPropertyFactory>(),
                    services.GetRequiredService<IWebView2UserDataFactory>(),
                    services.GetRequiredService<IDisplayManager>(),
                    services.GetRequiredService<IUserSettingsService>(),
                    services.GetRequiredService<IWatchdogService>())
                {
                    InputReleaseTracker = services.GetRequiredService<PlayerInputReleaseTracker>()
                })
                .AddTransient<ILivelyPropertyFactory, LivelyPropertyFactory>()
                .AddTransient<IWebView2UserDataFactory, WebView2UserDataFactory>()
                //.AddTransient<IScreenRecorder, ScreenRecorderlibScreen>()
                .AddTransient<ICommandHandler, CommandHandler>()
                .AddTransient<IDownloadService, HttpDownloadService>()
                //https://docs.microsoft.com/en-us/dotnet/architecture/microservices/implement-resilient-applications/use-httpclientfactory-to-implement-resilient-http-requests
                .AddHttpClient()
                //.AddTransient<SetupView>()
                /*
                .AddLogging(loggingBuilder =>
                {
                    // configure Logging with
                NLog
                    loggingBuilder.ClearProviders();
                    loggingBuilder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
                    loggingBuilder.AddNLog("Nlog.config");
                })
                */
                .BuildServiceProvider();

            return provider;
        }

        private NamedPipeServer ConfigureGrpcServer()
        {
            var server = new NamedPipeServer(Constants.SingleInstance.GrpcPipeServerName,
                new NamedPipeServerOptions { CurrentUserOnly = true });
            var binder = new RpcAdmissionBinder(server.ServiceBinder, rpcLifetime);
            DesktopService.BindService(binder, Services.GetRequiredService<WinDesktopCoreServer>());
            Grpc.Common.Proto.Settings.SettingsService.BindService(binder, Services.GetRequiredService<UserSettingsServer>());
            DisplayService.BindService(binder, Services.GetRequiredService<DisplayManagerServer>());
            CommandsService.BindService(binder, Services.GetRequiredService<CommandsServer>());
            UpdateService.BindService(binder, Services.GetRequiredService<AppUpdateServer>());
            server.Start();

            return server;
        }

        /// <summary>
        /// Actual apptheme, no Auto allowed.
        /// </summary>
        private static Models.Enums.AppTheme currentTheme = Models.Enums.AppTheme.Dark;
        public static void ChangeTheme(Models.Enums.AppTheme theme)
        {
            theme = theme == Models.Enums.AppTheme.Auto ? ThemeUtil.GetWindowsTheme() : theme;
            if (currentTheme == theme)
                return;

            Uri uri = theme switch
            {
                Models.Enums.AppTheme.Light => new Uri("Themes/Light.xaml", UriKind.Relative),
                Models.Enums.AppTheme.Dark => new Uri("Themes/Dark.xaml", UriKind.Relative),
                _ => new Uri("Themes/Dark.xaml", UriKind.Relative)
            };

            try
            {
                // WPF theme
                ResourceDictionary resourceDict = Application.LoadComponent(uri) as ResourceDictionary;
                Application.Current.Resources.MergedDictionaries.Clear();
                Application.Current.Resources.MergedDictionaries.Add(resourceDict);
                // Tray theme
                Services.GetRequiredService<ISystray>().SetTheme(theme);
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
            Logger.Info($"Theme changed: {theme}");
            currentTheme = theme;
        }

        private void SetupUnhandledExceptionLogging()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                LogUnhandledException((Exception)e.ExceptionObject, "AppDomain.CurrentDomain.UnhandledException");

            Dispatcher.UnhandledException += (s, e) =>
                LogUnhandledException(e.Exception, "Application.Current.DispatcherUnhandledException");

            //ref: https://docs.microsoft.com/en-us/dotnet/api/system.threading.tasks.taskscheduler.unobservedtaskexception?redirectedfrom=MSDN&view=net-6.0
            TaskScheduler.UnobservedTaskException += (s, e) => {
                //LogUnhandledException(e.Exception, "TaskScheduler.UnobservedTaskException");
            };
        }

        private static async Task StartExclusiveScreensaverAsync(IScreensaverService service)
        {
            try { await service.StartAsync(false); }
            catch (Exception error)
            {
                Logger.Error(error, "Exclusive screensaver startup failed.");
                QuitApp();
            }
        }

        private void LogUnhandledException(Exception exception, string source) => Logger.Error(exception);

        public static void QuitApp()
        {
            if (Current is not App app || Interlocked.Exchange(ref app.quitRequested, 1) != 0)
                return;

            app.screensaverService?.SealForShutdown();
            app.runnerService?.SealForShutdown();
            _ = app.watchdogService?.SealRecoveryAsync();
            app.playbackService?.SealForShutdown();
            _ = app.rpcLifetime.Stop();

            // Always queue, including RPC and startup callers. Do not block the
            // dispatcher or dispose a server from inside its own request handler.
            _ = app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(async () =>
                await app.QuitCoreAsync()));
        }

        private async Task QuitCoreAsync()
        {
            try
            {
                // Closing the last window during dependency disposal must not
                // end the dispatcher before our explicit shutdown boundary.
                ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                await ApplicationShutdownSequence.RunAsync(
                    token => rpcLifetime.DrainThenAsync(
                        drainToken => desktopCore?.ShutdownAsync(drainToken) ?? Task.FromResult(true), token),
                    () => Task.Run(() => grpcServer?.Dispose()),
                    () => (_serviceProvider as ServiceProvider)?.Dispose(),
                    TimeSpan.FromSeconds(30),
                    error => Logger.Error(error, "Application shutdown incomplete; watchdog retains registered processes."),
                    Shutdown,
                    () => screensaverService?.ShutdownAsync() ?? Task.CompletedTask,
                    () => runnerService?.ShutdownAsync() ?? Task.CompletedTask,
                    () => watchdogService?.SealRecoveryAsync() ?? Task.CompletedTask,
                    () => playbackService?.ShutdownAsync() ?? Task.CompletedTask,
                    () => playerInputReleases?.DrainAsync() ?? Task.CompletedTask,
                    () => watchdogService?.SealTransportAsync() ?? Task.CompletedTask);
            }
            catch (Exception error)
            {
                Logger.Error(error, "Application quit failed.");
                Shutdown();
            }
        }
    }
}
