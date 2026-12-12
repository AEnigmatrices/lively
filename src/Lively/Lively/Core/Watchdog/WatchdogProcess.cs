using Lively.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Lively.Core.Watchdog
{
    public class WatchdogProcess : IWatchdogService
    {
        private Process subProcess;
        private readonly object gate = new();
        private readonly Dictionary<Process, Guid> registrations = new();
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public bool IsRunning
        {
            get
            {
                lock (gate)
                {
                    try { return subProcess != null && !subProcess.HasExited; }
                    catch { return false; }
                }
            }
        }

        public void Start()
        {
            lock (gate)
            {
                if (IsRunning)
                    return;
                subProcess?.Dispose();
                subProcess = null;
                if (registrations.Count != 0)
                    Logger.Warn("Previous watchdog exited; prior registrations cannot be assumed protected.");
                registrations.Clear();

                Process candidate = null;
                try
                {
                    candidate = new Process
                    {
                        StartInfo = new ProcessStartInfo
                        {
                            Arguments = "--owned-handles-v1",
                            FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                "Plugins", "Watchdog", ForkIdentity.WatchdogExecutableName),
                            RedirectStandardInput = true,
                            UseShellExecute = false,
                        }
                    };
                    candidate.Start();
                    candidate.StandardInput.AutoFlush = true;
                    using var parent = Process.GetCurrentProcess();
                    var parentHandle = WatchdogHandleTransfer.DuplicateFor(parent, candidate, false);
                    candidate.StandardInput.WriteLine("PARENT " + FormatHandle(parentHandle));
                    subProcess = candidate;
                    candidate = null;
                }
                catch (Exception e)
                {
                    Logger.Error($"Failed to start watchdog service: {e.Message}");
                    if (candidate != null)
                    {
                        try { candidate.StandardInput.Close(); }
                        catch { }
                        candidate.Dispose();
                    }
                }
            }
        }

        public bool Add(Process process)
        {
            if (process == null)
                return false;
            lock (gate)
            {
                if (!IsRunning)
                    return false;
                if (registrations.ContainsKey(process))
                    return true;
                try
                {
                    if (process.HasExited)
                        return false;
                    var id = Guid.NewGuid();
                    var handle = WatchdogHandleTransfer.DuplicateFor(process, subProcess, true);
                    subProcess.StandardInput.WriteLine("ADD " + id.ToString("N") + " " + FormatHandle(handle));
                    registrations.Add(process, id);
                    return true;
                }
                catch (Exception e)
                {
                    Logger.Error($"Failed to register owned process with watchdog: {e.Message}");
                    return false;
                }
            }
        }

        public void Remove(Process process)
        {
            if (process == null)
                return;
            lock (gate)
            {
                if (registrations.Remove(process, out var id))
                    SendMessage("RMV " + id.ToString("N"));
            }
        }

        public void Clear()
        {
            lock (gate)
            {
                registrations.Clear();
                SendMessage("CLR");
            }
        }

        private void SendMessage(string text)
        {
            try { subProcess?.StandardInput.WriteLine(text); }
            catch (Exception e) { Logger.Error($"Failed to communicate with watchdog service: {e.Message}"); }
        }

        private static string FormatHandle(IntPtr handle) =>
            handle.ToInt64().ToString(CultureInfo.InvariantCulture);
    }
}
