using Lively.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lively.Core.Watchdog
{
    public class WatchdogProcess : IWatchdogService, IDisposable
    {
        private Process subProcess;
        private readonly object gate = new();
        private readonly Dictionary<Process, WatchdogRegistration> registrations = new();
        private readonly Timer recovery;
        private bool healthy;
        private bool disposed;
        private static readonly TimeSpan ExchangeTimeout = TimeSpan.FromSeconds(2);
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public WatchdogProcess()
        {
            recovery = new Timer(Recover, null, Timeout.Infinite, Timeout.Infinite);
        }

        public bool IsRunning
        {
            get
            {
                lock (gate)
                {
                    try { return !disposed && healthy && subProcess != null && !subProcess.HasExited; }
                    catch { return false; }
                }
            }
        }

        public void Start()
        {
            lock (gate)
            {
                if (disposed || IsRunning)
                    return;
                if (!RetireTransport())
                    return;

                try
                {
                    subProcess = new Process
                    {
                        StartInfo = new ProcessStartInfo
                        {
                            Arguments = "--owned-handles-v2",
                            FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                "Plugins", "Watchdog", ForkIdentity.WatchdogExecutableName),
                            RedirectStandardInput = true,
                            RedirectStandardOutput = true,
                            UseShellExecute = false,
                        }
                    };
                    if (!subProcess.Start())
                        throw new InvalidOperationException("Watchdog process did not start.");
                    using var parent = Process.GetCurrentProcess();
                    var parentHandle = WatchdogHandleTransfer.DuplicateFor(parent, subProcess, false);
                    Exchange("PARENT " + FormatHandle(parentHandle), "READY");

                    // Replay existing local handles, not process names or PIDs.
                    foreach (var entry in registrations.ToArray())
                    {
                        if (!entry.Value.IsAlive)
                        {
                            registrations.Remove(entry.Key);
                            entry.Value.Dispose();
                            continue;
                        }
                        try { RegisterRemote(entry.Value); }
                        catch
                        {
                            if (entry.Value.IsAlive)
                                throw;
                            // The process exited during replay. Retire the
                            // uncertain generation rather than reuse its pipe.
                            registrations.Remove(entry.Key);
                            entry.Value.Dispose();
                            throw;
                        }
                    }
                    healthy = true;
                    Logger.Info("Watchdog ready; owned registrations restored.");
                }
                catch (Exception e)
                {
                    Logger.Error($"Failed to start or restore watchdog service: {e.Message}");
                    RetireTransport();
                }
            }
        }

        public bool Add(Process process)
        {
            if (process == null)
                return false;
            lock (gate)
            {
                if (disposed)
                    return false;
                Start();
                if (!IsRunning)
                    return false;
                if (registrations.ContainsKey(process))
                    return true;

                WatchdogRegistration entry = null;
                try
                {
                    if (process.HasExited)
                        return false;
                    entry = new WatchdogRegistration(process);
                    if (!entry.IsAlive)
                        return false;
                    RegisterRemote(entry);
                    registrations.Add(process, entry);
                    entry = null;
                    recovery.Change(5000, 5000);
                    return true;
                }
                catch (Exception e)
                {
                    Logger.Error($"Failed to register owned process with watchdog: {e.Message}");
                    RetireTransport();
                    return false;
                }
                finally { entry?.Dispose(); }
            }
        }

        public void Remove(Process process)
        {
            if (process == null)
                return;
            lock (gate)
            {
                if (!registrations.Remove(process, out var entry))
                    return;
                using (entry)
                {
                    if (IsRunning)
                    {
                        try { Exchange("RMV " + entry.Id.ToString("N"), "REMOVED " + entry.Id.ToString("N")); }
                        catch (Exception e)
                        {
                            Logger.Error($"Failed to release watchdog registration: {e.Message}");
                            RetireTransport();
                        }
                    }
                }
                if (registrations.Count == 0 && !disposed)
                    recovery.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }

        public void Clear()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                foreach (var entry in registrations.Values)
                    entry.Dispose();
                registrations.Clear();
                recovery.Change(Timeout.Infinite, Timeout.Infinite);
                if (IsRunning)
                {
                    try { Exchange("CLR", "CLEARED"); }
                    catch (Exception e)
                    {
                        Logger.Error($"Failed to clear watchdog registrations: {e.Message}");
                        RetireTransport();
                    }
                }
            }
        }

        private void Recover(object state)
        {
            // Do not queue behind another recovery or a launch.
            if (!Monitor.TryEnter(gate))
                return;
            try
            {
                if (!disposed && registrations.Count != 0)
                    Start();
            }
            catch (Exception e) { Logger.Error($"Watchdog recovery failed: {e.Message}"); }
            finally { Monitor.Exit(gate); }
        }

        private void RegisterRemote(WatchdogRegistration entry)
        {
            var handle = entry.TransferTo(subProcess);
            var id = entry.Id.ToString("N");
            Exchange("ADD " + id + " " + FormatHandle(handle), "ADDED " + id);
        }

        private void Exchange(string command, string expected) =>
            WatchdogExchange.Require(subProcess.StandardInput, subProcess.StandardOutput,
                command, expected, ExchangeTimeout);

        private bool RetireTransport()
        {
            healthy = false;
            if (subProcess == null)
                return true;

            // Do not replace a failed transport until its exact owned process
            // has exited. Never kill a process discovered by name or PID.
            try
            {
                if (subProcess.Id != 0 && !subProcess.HasExited)
                {
                    subProcess.Kill();
                    if (!subProcess.WaitForExit(2000))
                        return false;
                }
            }
            catch (InvalidOperationException)
            {
                // Unstarted Process has no associated process to retire.
                try { _ = subProcess.Id; return false; }
                catch (InvalidOperationException) { }
            }
            catch (Exception e)
            {
                Logger.Error($"Failed to retire watchdog transport: {e.Message}");
                return false;
            }
            subProcess.Dispose();
            subProcess = null;
            return true;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                recovery.Dispose();
                foreach (var entry in registrations.Values)
                    entry.Dispose();
                registrations.Clear();
                // Normal Core shutdown must not kill or clear the watchdog.
                // Its independently duplicated handles remain valid until
                // it observes Core exit and performs cleanup.
                subProcess?.Dispose();
                subProcess = null;
                healthy = false;
            }
        }

        private static string FormatHandle(IntPtr handle) =>
            handle.ToInt64().ToString(CultureInfo.InvariantCulture);
    }
}
