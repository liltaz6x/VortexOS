using System.Runtime.InteropServices;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Recovery;

namespace Vortex.Tests;

public class EngineTests : IDisposable
{
    private readonly Scratch scratch = new();
    private readonly FakeOperation handler = new();
    private readonly OperationSpec spec = TestData.Operation();
    private ChangeJournal Journal => new(scratch.Directory);
    private OptimisationEngine Engine => new(TestData.Catalog(spec), Journal, [handler]);
    private CompatibilityResult Approval => TestData.Approval(spec.Id);
    private VortexConfiguration Configuration => TestData.Configuration(spec.Id);

    [Fact]
    public async Task PreviewDoesNotWriteSettingOrJournal()
    {
        var result = await Engine.PreviewAsync(Configuration, TestData.System(), Approval);
        Assert.Equal(PreviewState.Ready, Assert.Single(result).State);
        Assert.Equal(0, handler.Writes);
        Assert.False(File.Exists(scratch.PathFor("journal.json")));
    }

    [Fact]
    public async Task NoMutationOnUnknownRevision()
    {
        var denied = Approval with { State = MatchState.DiagnosticOnly };
        var result = await Engine.PreviewAsync(Configuration, TestData.System(), denied);
        Assert.Equal(PreviewState.Blocked, Assert.Single(result).State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Engine.ApplyAsync(Configuration, TestData.System(), denied));
        Assert.Equal(0, handler.Writes);
    }

    [Theory]
    [InlineData("appearance.vortex", MatchState.DiagnosticOnly, Architecture.X64)]
    [InlineData("power.balanced", MatchState.DiagnosticOnly, Architecture.X64)]
    [InlineData("visual.reduce-window-animation", MatchState.DiagnosticOnly, Architecture.X64)]
    [InlineData("appearance.vortex", MatchState.Unknown, Architecture.Arm64)]
    [InlineData("power.balanced", MatchState.Unknown, Architecture.Arm64)]
    public async Task RuntimeGuardedSelectionCanApplyAndRollbackWithoutVmEvidence(
        string operationId, MatchState compatibilityState, Architecture architecture)
    {
        var operation = TestData.RuntimeGuardedOperation(operationId);
        var engine = new OptimisationEngine(TestData.Catalog(operation), Journal, [handler]);
        var compatibility = Approval with { State = compatibilityState };
        var configuration = TestData.Configuration(operation.Id);

        var result = await engine.ApplyAsync(configuration, TestData.System(architecture: architecture), compatibility);
        Assert.Equal(1, result.Applied);
        Assert.Equal(1, await engine.RollbackAsync(null, compatibility: compatibility));
        Assert.Equal("off", handler.Value);
    }

    [Fact]
    public async Task RuntimeGuardedWallpaperStillRequiresAnApprovedWindowsBuild()
    {
        var wallpaper = TestData.RuntimeGuardedOperation();
        var engine = new OptimisationEngine(TestData.Catalog(wallpaper), Journal, [handler]);
        var plan = await engine.PreviewAsync(TestData.Configuration(wallpaper.Id),
            TestData.System(build: 12345), Approval with { State = MatchState.DiagnosticOnly });

        Assert.Equal(PreviewState.Blocked, Assert.Single(plan).State);
        Assert.Equal(0, handler.Writes);
    }

    [Fact]
    public async Task RepeatedApplyIsIdempotentAndRollbackRestoresBaseline()
    {
        var first = await Engine.ApplyAsync(Configuration, TestData.System(), Approval);
        var second = await Engine.ApplyAsync(Configuration, TestData.System(), Approval);
        Assert.Equal(1, first.Applied);
        Assert.Equal(1, second.AlreadySet);
        Assert.Equal(1, handler.Writes);
        Assert.Single(await Engine.VerifyAsync());
        var entry = Assert.Single(await Journal.ReadAsync());
        Assert.Equal(1, await Engine.RollbackAsync(entry.Id));
        Assert.Equal("off", handler.Value);
        Assert.Equal(ChangeStatus.Reverted, Assert.Single(await Journal.ReadAsync()).Status);
        Assert.Equal(0, await Engine.RollbackAsync(null));
    }

    [Fact]
    public async Task RollsBackIfWindowsFailsAfterMutating()
    {
        handler.FailAfterWrite = true;
        await Assert.ThrowsAsync<IOException>(() => Engine.ApplyAsync(Configuration, TestData.System(), Approval));
        Assert.Equal("off", handler.Value);
        Assert.Equal(ChangeStatus.Reverted, Assert.Single(await Journal.ReadAsync()).Status);
    }

    [Fact]
    public async Task RejectsFailedReadbackVerification()
    {
        handler.IgnoreWrite = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Engine.ApplyAsync(Configuration, TestData.System(), Approval));
        Assert.Equal(ChangeStatus.Reverted, Assert.Single(await Journal.ReadAsync()).Status);
    }

    [Theory]
    [InlineData(ChangeStatus.Prepared)]
    [InlineData(ChangeStatus.Reverting)]
    public async Task RecoversAnInterruptedOperation(ChangeStatus status)
    {
        var entry = new ChangeRecord(Guid.NewGuid(), Guid.NewGuid(), spec.Id, spec.Handler, "off", "on",
            status, DateTimeOffset.UtcNow, false);
        await Journal.SaveAsync([entry]);
        handler.Value = "on";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Engine.ApplyAsync(Configuration, TestData.System(), Approval));
        Assert.Equal(1, await Engine.RollbackAsync(null));
        Assert.Equal("off", handler.Value);
    }

    [Fact]
    public async Task RecordsConflictInsteadOfOverwritingExternalChange()
    {
        await Engine.ApplyAsync(Configuration, TestData.System(), Approval);
        handler.Value = "external";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Engine.RollbackAsync(null));
        Assert.Equal("external", handler.Value);
        Assert.Equal(ChangeStatus.Conflict, Assert.Single(await Journal.ReadAsync()).Status);
    }

    [Fact]
    public async Task ConcurrentRequestsProduceOneMutationAndOneJournalRecord()
    {
        var requests = Enumerable.Range(0, 6).Select(_ => Engine.ApplyAsync(Configuration, TestData.System(), Approval));
        var results = await Task.WhenAll(requests);
        Assert.Equal(1, results.Sum(result => result.Applied));
        Assert.Equal(5, results.Sum(result => result.AlreadySet));
        Assert.Single(await Journal.ReadAsync());
    }

    public void Dispose() => scratch.Dispose();
}
