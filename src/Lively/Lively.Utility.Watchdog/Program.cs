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
            if (args.Length != 1 || args[0] != "--owned-handles-v1")
                return;

            try
            {
                var initial = Console.In.ReadLine()?.Split(' ');
                if (initial == null || initial.Length != 2 || initial[0] != "PARENT" ||
                    !TryReadHandle(initial[1], out var parent))
                    return;

                using (parent)
                using (var owned = new OwnedProcessHandles())
                {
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
                    var fields = line.Split(' ');
                    if (fields.Length == 1 && fields[0] == "CLR")
                        owned.Clear();
                    else if (fields.Length == 2 && fields[0] == "RMV" && Guid.TryParseExact(fields[1], "N", out var removed))
                        owned.Remove(removed);
                    else if (fields.Length == 3 && fields[0] == "ADD" &&
                        Guid.TryParseExact(fields[1], "N", out var added) && TryReadHandle(fields[2], out var handle))
                        owned.Add(added, handle);
                }
            }
            catch { /* Parent handle remains authoritative. */ }
        }

        private static bool TryReadHandle(string value, out SafeProcessHandle handle)
        {
            handle = null;
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long raw) || raw <= 0 ||
                (IntPtr.Size == 4 && raw > int.MaxValue))
                return false;

            handle = new SafeProcessHandle(new IntPtr(raw), true);
            return true;
        }
    }
}
