using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Grpc.Common.Proto.Commands;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public class CommandsClient : ICommandsClient
    {
        private readonly CommandsService.CommandsServiceClient client;
        private static readonly TimeSpan CommandBudget = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ExtendedCommandBudget = TimeSpan.FromSeconds(60);

        private static Task InvokeAsync(Func<CancellationToken, AsyncUnaryCall<Empty>> start, TimeSpan budget)
        {
            return BoundedCommandWait.RunAsync(async token =>
            {
                using var call = start(token);
                await call.ResponseAsync.ConfigureAwait(false);
            }, budget);
        }

        public CommandsClient()
        {
            client = new CommandsService.CommandsServiceClient(ForkPipeChannel.Create());
            
            //workaround: initialize to prevent startup delay..
            //AutomationCommand(new string[] { });
        }

        public async Task ShowUI()
        {
            await InvokeAsync(token => client.ShowUIAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task CloseUI()
        {
            await InvokeAsync(token => client.CloseUIAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task RestartUI()
        {
            await InvokeAsync(token => client.RestartUIAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task RestartUI(string startArgs)
        {
            await InvokeAsync(token => client.RestartUIWithArgsAsync(new RestartRequest() { StartArgs = startArgs }, cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task ShowDebugger()
        {
            await InvokeAsync(token => client.ShowDebuggerAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task ShowScreensaver(bool isFadeIn)
        {
            await InvokeAsync(token => client.ScreensaverAsync(new ScreensaverRequest()
            {
                State =ScreensaverState.Start,
                FadeIn = isFadeIn
            }, cancellationToken: token), ExtendedCommandBudget).ConfigureAwait(false);
        }

        public async Task StopScreensaver()
        {
            await InvokeAsync(token => client.ScreensaverAsync(new ScreensaverRequest()
            {
                State = ScreensaverState.Stop
            }, cancellationToken: token), ExtendedCommandBudget).ConfigureAwait(false);
        }

        public async Task ScreensaverConfigure()
        {
            await InvokeAsync(token => client.ScreensaverAsync(new ScreensaverRequest()
            {
                State = ScreensaverState.Configure,
            }, cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task ScreensaverPreview(int previewHandle)
        {
            await InvokeAsync(token => client.ScreensaverAsync(new ScreensaverRequest()
            {
                State = ScreensaverState.Preview,
                PreviewHwnd = previewHandle,
            }, cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task ShutDown()
        {
            await InvokeAsync(token => client.ShutDownAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }

        public async Task AutomationCommandAsync(string[] args)
        {
            var request = new AutomationCommandRequest();
            request.Args.AddRange(args);
            await InvokeAsync(token => client.AutomationCommandAsync(request, cancellationToken: token), ExtendedCommandBudget).ConfigureAwait(false);
        }

        public void AutomationCommand(string[] args)
        {
            AutomationCommandAsync(args).GetAwaiter().GetResult();
        }

        public void SaveRectUI()
        {
            SaveRectUIAsync().GetAwaiter().GetResult();
        }

        public async Task SaveRectUIAsync()
        {
            await InvokeAsync(token => client.SaveRectUIAsync(new Empty(), cancellationToken: token), CommandBudget).ConfigureAwait(false);
        }
    }
}
