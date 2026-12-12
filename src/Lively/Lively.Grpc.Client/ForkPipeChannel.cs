using GrpcDotNetNamedPipes;
using Lively.Common;
using System.Security.Principal;

namespace Lively.Grpc.Client
{
    internal static class ForkPipeChannel
    {
        internal static NamedPipeChannel Create() =>
            new NamedPipeChannel(".", Constants.SingleInstance.GrpcPipeServerName,
                new NamedPipeChannelOptions
                {
                    ImpersonationLevel = TokenImpersonationLevel.Identification
                });
    }
}
