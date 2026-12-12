using Microsoft.Win32.SafeHandles;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Lively.Utility.Watchdog
{
    public class Program
    {
        // Private redirected stdin protocol: handles in THIS process, not PIDs.
        static void Main(string[] args)
        {
            if (args.Length != 1 || args[0] != "--owned-handles-v2")
                return;

            try
            {
                var initial = Console.In.ReadLine()?.Split(' ');
                if (initial == null || initial.Length != 2 || initial[0] != "PARENT" ||
                    !WatchdogCommands.TryReadHandle(initial[1], out var parent))
                    return;

                using (parent)
                using (var owned = new OwnedProcessHandles())
                {
                    Console.Out.WriteLine("READY");
                    Console.Out.Flush();
                    var reader = Task.Run(() => ReadRegistrations(owned));
                    if (!OwnedProcessHandles.WaitForParent(parent))
                        return;

                    // Drain registrations after parent exit, with a bounded wait.
                    try { reader.Wait(500); }
                    catch { }
                    owned.TerminateRemaining();
                }
            }
            catch { /* No PID/name fallback or system wallpaper mutation. */ }
        }

        private static void ReadRegistrations(OwnedProcessHandles owned)
        {
            try
            {
                string line;
                while ((line = Console.In.ReadLine()) != null)
                {
                    Console.Out.WriteLine(WatchdogCommands.Apply(line, owned));
                    Console.Out.Flush();
                }
            }
            catch { /* Parent handle remains authoritative. */ }
        }

    }
}
