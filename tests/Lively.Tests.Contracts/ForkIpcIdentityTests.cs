using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using Lively.Common;
using Lively.Common.Helpers;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ForkIpcIdentityTests
{
    [TestMethod]
    public void NamesMatchContractAndSeparateUsersAndSessions()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Identity", "installation-identity.json")));
        var contract = document.RootElement;
        Assert.AreEqual(contract.GetProperty("coreMutex").GetString(), ForkIdentity.CoreMutex);
        Assert.AreEqual(contract.GetProperty("grpcPipePrefix").GetString(), ForkIdentity.GrpcPipePrefix);
        Assert.AreEqual(contract.GetProperty("dataWriterMutexPrefix").GetString(), ForkIdentity.DataWriterMutexPrefix);
        const string sid = "S-1-5-21-100";
        const string otherSid = "S-1-5-21-200";
        Assert.AreEqual("AEnigmatrices.Lively.Grpc.S-1-5-21-100.12", ForkIdentity.GetGrpcPipeName(sid, 12));
        Assert.AreNotEqual(ForkIdentity.GetGrpcPipeName(sid, 12), ForkIdentity.GetGrpcPipeName(sid, 13));
        Assert.AreNotEqual(ForkIdentity.GetGrpcPipeName(sid, 12), ForkIdentity.GetGrpcPipeName(otherSid, 12));
        Assert.AreEqual(@"Global\AEnigmatrices.Lively.DataWriter.S-1-5-21-100", ForkIdentity.GetDataWriterMutexName(sid));
        Assert.AreNotEqual(ForkIdentity.GetDataWriterMutexName(sid), ForkIdentity.GetDataWriterMutexName(otherSid));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("S-1-5-21-evil")]
    public void InvalidSidIsRejected(string sid)
    {
        Assert.ThrowsExactly<ArgumentException>(() => ForkIdentity.GetGrpcPipeName(sid, 1));
        Assert.ThrowsExactly<ArgumentException>(() => ForkIdentity.GetDataWriterMutexName(sid));
    }

    [TestMethod]
    public void NegativeSessionIsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ForkIdentity.GetGrpcPipeName("S-1-5-21-100", -1));
    }

    [TestMethod]
    public void RuntimeIdentityUsesWindowsSidAndProcessSession()
    {
        Assert.IsTrue(OperatingSystem.IsWindows(), "The IPC integration contract requires Windows CI.");
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var sid = identity.User!.Value;
        Assert.AreEqual(ForkIdentity.CoreMutex, Constants.SingleInstance.UniqueAppName);
        Assert.AreEqual(ForkIdentity.GetGrpcPipeName(sid, process.SessionId), Constants.SingleInstance.GrpcPipeServerName);
        Assert.AreEqual(ForkIdentity.GetDataWriterMutexName(sid), Constants.SingleInstance.DataWriterMutexName);
    }

    private static string SessionName() => @"Local\AEnigmatrices.Lively.Contract." + Guid.NewGuid().ToString("N");
    private static string WriterName() => @"Global\AEnigmatrices.Lively.Contract." + Guid.NewGuid().ToString("N");

    [TestMethod]
    public void LeaseRejectsSameSessionAndAllowsReacquisition()
    {
        var session = SessionName();
        var writer = WriterName();
        using (var first = CoreInstanceLease.TryAcquire(session, writer, out var firstSameSession))
        {
            Assert.IsNotNull(first);
            Assert.IsFalse(firstSameSession);
            using var duplicate = CoreInstanceLease.TryAcquire(session, writer, out var sameSession);
            Assert.IsNull(duplicate);
            Assert.IsTrue(sameSession);
        }
        using var replacement = CoreInstanceLease.TryAcquire(session, writer, out var replacementSameSession);
        Assert.IsNotNull(replacement);
        Assert.IsFalse(replacementSameSession);
    }

    [TestMethod]
    public void GlobalWriterRejectsAnotherSessionNameAndReleasesProvisionalHandle()
    {
        var firstSession = SessionName();
        var secondSession = SessionName();
        var writer = WriterName();
        using (var first = CoreInstanceLease.TryAcquire(firstSession, writer, out _))
        {
            Assert.IsNotNull(first);
            using var second = CoreInstanceLease.TryAcquire(secondSession, writer, out var sameSession);
            Assert.IsNull(second);
            Assert.IsFalse(sameSession);
            Assert.IsFalse(Mutex.TryOpenExisting(secondSession, out var provisional));
            provisional?.Dispose();
        }
        using var replacement = CoreInstanceLease.TryAcquire(secondSession, writer, out _);
        Assert.IsNotNull(replacement);
    }

    [TestMethod]
    public void DistinctSessionAndWriterNamesCanBeAcquiredIndependently()
    {
        using var first = CoreInstanceLease.TryAcquire(SessionName(), WriterName(), out _);
        using var second = CoreInstanceLease.TryAcquire(SessionName(), WriterName(), out _);
        Assert.IsNotNull(first);
        Assert.IsNotNull(second);
    }
}
