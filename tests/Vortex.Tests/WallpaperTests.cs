using Vortex.Windows;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Recovery;

namespace Vortex.Tests;

public class WallpaperTests : IDisposable
{
    private readonly Scratch scratch = new();
    private string Image(string name)
    {
        var path = scratch.PathFor(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "synthetic image bytes");
        return path;
    }

    [Fact]
    public async Task MultiDisplayPreviewApplyRepeatAndRollbackPreserveEachOriginal()
    {
        var first = Image("first.jpg"); var second = Image("second.jpg");
        Image("assets/wallpapers/Vortex-1080p.jpg"); Image("assets/wallpapers/Vortex-1440p.jpg");
        var desktop = new FakeDesktop(new("a",1080), new("b",1440));
        desktop.Images["a"] = first; desktop.Images["b"] = second;
        var handler = new WallpaperOperation(scratch.Directory, () => desktop);
        var spec = TestData.RuntimeGuardedOperation("appearance.vortex", "wallpaper") with { Desired = "vortex" };
        var engine = new OptimisationEngine(TestData.Catalog(spec), new ChangeJournal(scratch.Directory), [handler]);
        var config = TestData.Configuration(spec.Id);
        var permit = TestData.Approval(spec.Id);
        Assert.Equal(PreviewState.Ready, Assert.Single(await engine.PreviewAsync(config, TestData.System(), permit)).State);
        Assert.Equal(0, desktop.Writes);
        Assert.Equal(1, (await engine.ApplyAsync(config, TestData.System(), permit)).Applied);
        Assert.Equal(1, (await engine.ApplyAsync(config, TestData.System(), permit)).AlreadySet);
        Assert.EndsWith("Vortex-1080p.jpg", desktop.Images["a"]);
        Assert.EndsWith("Vortex-1440p.jpg", desktop.Images["b"]);
        Assert.Equal(1, await engine.RollbackAsync(null, compatibility: permit));
        Assert.Equal(first, desktop.Images["a"]); Assert.Equal(second, desktop.Images["b"]);
    }

    [Fact]
    public async Task FailureAfterSecondDisplayWriteRestoresBothDisplays()
    {
        var first=Image("one.jpg"); var second=Image("two.jpg"); Image("assets/wallpapers/Vortex-1080p.jpg");
        var desktop=new FakeDesktop(new("a",1080),new("b",1080));
        desktop.Images["a"]=first; desktop.Images["b"]=second;
        var handler=new WallpaperOperation(scratch.Directory,()=>desktop);
        var desired=await handler.ResolveAsync("vortex",default);
        desktop.FailOnceOn="b";
        await Assert.ThrowsAsync<IOException>(()=>handler.WriteAsync(desired,default));
        Assert.Equal(first,desktop.Images["a"]); Assert.Equal(second,desktop.Images["b"]);
    }

    [Fact]
    public async Task ChangedLayoutRefusesMutation()
    {
        Image("assets/wallpapers/Vortex-1080p.jpg");
        var desktop=new FakeDesktop(new("a",1080),new("b",1080));
        var handler=new WallpaperOperation(scratch.Directory,()=>desktop);
        var desired=await handler.ResolveAsync("vortex",default);
        desktop.Active=[new("a",1080)];
        await Assert.ThrowsAsync<InvalidOperationException>(()=>handler.WriteAsync(desired,default));
        Assert.Equal(0,desktop.Writes);
    }

    [Fact]
    public async Task SingleDisplayRetainsLegacyPathRecoveryFormat()
    {
        var original=Image("original.jpg");var replacement=Image("replacement.jpg");
        var desktop=new FakeDesktop(new WallpaperMonitor("a",1080));desktop.Images["a"]=original;
        var handler=new WallpaperOperation(scratch.Directory,()=>desktop);
        Assert.Equal(original,await handler.DetectAsync(default));
        await handler.WriteAsync(replacement,default);await handler.WriteAsync(original,default);
        Assert.Equal(original,desktop.Images["a"]);
    }

    [Theory]
    [InlineData(1,0u)] [InlineData(2,0u)] [InlineData(3,0u)] [InlineData(0,2u)]
    public void NonStaticModesExplainHowToProceed(int mode,uint status)
    {
        var error=Assert.Throws<InvalidOperationException>(()=>WallpaperOperation.ValidateStaticBackground(mode,status));
        Assert.Contains("Choose Picture",error.Message);
    }
    [Fact]
    public void RemoteSessionFlagAloneDoesNotMistakeStaticImageForSlideshow() => WallpaperOperation.ValidateStaticBackground(0,4);

    public void Dispose()=>scratch.Dispose();
    private sealed class FakeDesktop(params WallpaperMonitor[] monitors) : IWallpaperDesktop
    {
        public WallpaperMonitor[] Active=monitors;
        public IReadOnlyList<WallpaperMonitor> Monitors=>Active;
        public Dictionary<string,string> Images=new();
        public string? FailOnceOn;
        public int Writes;
        public void EnsureStatic() { }
        public string GetWallpaper(string monitor)=>Images[monitor];
        public void SetWallpaper(string monitor,string path)
        {
            Writes++;Images[monitor]=path;
            if(FailOnceOn==monitor) { FailOnceOn=null;throw new IOException("Simulated interrupted display update."); }
        }
        public void Dispose() { }
    }
}
