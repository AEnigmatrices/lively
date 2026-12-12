using Lively.Models;

namespace Lively.Utility.Screensaver
{
    internal static class ForkLaunchPath
    {
        internal static bool TryResolve(string registeredRoot, string expectedRoot, out string executable) =>
            ForkIdentity.TryResolveInstalledCore(registeredRoot, expectedRoot, out executable);
    }
}
