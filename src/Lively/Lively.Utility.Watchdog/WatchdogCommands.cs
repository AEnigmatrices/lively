using Microsoft.Win32.SafeHandles;
using System;
using System.Globalization;

namespace Lively.Utility.Watchdog
{
    internal static class WatchdogCommands
    {
        // Acknowledgements are emitted only after the command has been applied.
        internal static string Apply(string line, OwnedProcessHandles owned)
        {
            var fields = line.Split(' ');
            if (fields.Length == 1 && fields[0] == "CLR")
            {
                owned.Clear();
                return "CLEARED";
            }
            if (fields.Length == 2 && fields[0] == "RMV" &&
                Guid.TryParseExact(fields[1], "N", out var removed))
            {
                owned.Remove(removed);
                return "REMOVED " + removed.ToString("N");
            }
            if (fields.Length == 3 && fields[0] == "ADD" &&
                Guid.TryParseExact(fields[1], "N", out var added) && TryReadHandle(fields[2], out var handle))
                return owned.Add(added, handle) ? "ADDED " + added.ToString("N") : "REJECTED";
            return "REJECTED";
        }

        internal static bool TryReadHandle(string value, out SafeProcessHandle handle)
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
