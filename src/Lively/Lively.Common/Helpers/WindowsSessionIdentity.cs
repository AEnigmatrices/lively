using System;
using System.Diagnostics;
using System.Security.Principal;
using Lively.Models;

namespace Lively.Common.Helpers
{
    /// <summary>Resolve the Windows identity once per process; do not fall back to the username.</summary>
    public static class WindowsSessionIdentity
    {
        public static string UserSid { get; } = GetUserSid();
        public static int SessionId { get; } = GetSessionId();
        public static string GrpcPipeName => ForkIdentity.GetGrpcPipeName(UserSid, SessionId);
        public static string DataWriterMutexName => ForkIdentity.GetDataWriterMutexName(UserSid);

        private static string GetUserSid()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value
                ?? throw new InvalidOperationException("Cannot determine the Windows user SID.");
        }

        private static int GetSessionId()
        {
            using var process = Process.GetCurrentProcess();
            return process.SessionId;
        }
    }
}
