using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Grpc.Common.Proto.Update;
using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.RPC
{
    // Retain the existing wire contract, but no mutable updater state,
    // downloader, filesystem or process-launch dependencies are reachable.
    internal class AppUpdateServer : UpdateService.UpdateServiceBase
    {
        private static RpcException Disabled() =>
            new RpcException(new Status(StatusCode.Unimplemented, "Application updates are disabled in this fork."));

        public override Task<Empty> CheckUpdate(Empty _, ServerCallContext context) =>
            Task.FromException<Empty>(Disabled());

        public override Task<GetLatestReleaseResponse> GetLatestRelease(GetLatestReleaseRequest request, ServerCallContext context) =>
            Task.FromException<GetLatestReleaseResponse>(Disabled());

        public override Task<Empty> StartUpdate(Empty _, ServerCallContext context) =>
            Task.FromException<Empty>(Disabled());

        public override Task<Empty> SwitchReleaseChannel(SwitchReleaseChannelRequest request, ServerCallContext context) =>
            Task.FromException<Empty>(Disabled());

        public override Task<UpdateResponse> GetUpdateStatus(Empty _, ServerCallContext context) =>
            Task.FromResult(new UpdateResponse
            {
                Status = (UpdateStatus)(int)AppUpdateStatus.notchecked,
                Time = Timestamp.FromDateTime(DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc))
            });

        public override Task SubscribeUpdateChecked(Empty _, IServerStreamWriter<Empty> responseStream, ServerCallContext context) =>
            Task.CompletedTask;
    }
}
