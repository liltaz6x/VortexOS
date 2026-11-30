using System.ComponentModel;
using System.Runtime.InteropServices;
using Vortex.Core;
using Vortex.Engine;

namespace Vortex.Windows;

public sealed class PowerOperation : IOperationHandler
{
    private static readonly Guid Balanced = Guid.Parse("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Guid HighPerformance = Guid.Parse("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    public string Key => "power";
    public Privilege Privilege => Privilege.CurrentUser;
    public bool Accepts(string desired) => desired is "balanced" or "gaming";
    public bool IsEqual(string expected, string actual) => Guid.TryParse(expected, out var id) && Guid.TryParse(actual, out var other) && id == other;

    public Task<string> DetectAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Check(PowerGetActiveScheme(IntPtr.Zero, out var pointer));
        try { return Task.FromResult(Marshal.PtrToStructure<Guid>(pointer).ToString()); }
        finally { LocalFree(pointer); }
    }

    public Task<string> ResolveAsync(string desired, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Accepts(desired)) throw new InvalidDataException("Unknown power selection.");
        var scheme = desired == "balanced" ? Balanced : HighPerformance;
        if (scheme == HighPerformance && (!GetSystemPowerStatus(out var status) || status.AcLine != 1))
            throw new InvalidOperationException("High performance requires an AC power connection.");
        uint size = 0;
        Check(PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size));
        if (size == 0) throw new InvalidOperationException("The requested power scheme is missing.");
        return Task.FromResult(scheme.ToString());
    }

    public Task WriteAsync(string value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var scheme = Guid.Parse(value);
        Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme));
        return Task.CompletedTask;
    }

    private static void Check(uint error)
    {
        if (error != 0) throw new Win32Exception((int)error);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLine, Battery, BatteryPercent, SystemStatus;
        public uint RemainingSeconds, FullSeconds;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr pointer);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr user, out IntPtr scheme);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr user, ref Guid scheme);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(IntPtr user, ref Guid scheme, IntPtr subgroup,
        IntPtr setting, IntPtr buffer, ref uint bufferSize);
}

public sealed class AnimationOperation : IOperationHandler
{
    public string Key => "min-animation";
    public Privilege Privilege => Privilege.CurrentUser;
    public bool Accepts(string desired) => desired == "off";

    public Task<string> ResolveAsync(string desired, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Accepts(desired)) throw new InvalidDataException("Unknown animation selection.");
        return Task.FromResult(desired);
    }

    public Task<string> DetectAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>() };
        if (!SystemParametersInfo(0x0048, info.Size, ref info, 0)) throw new Win32Exception();
        return Task.FromResult(info.Minimise == 0 ? "off" : "on");
    }

    public Task WriteAsync(string value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new AnimationInfo
        {
            Size = (uint)Marshal.SizeOf<AnimationInfo>(),
            Minimise = value switch { "off" => 0, "on" => 1, _ => throw new InvalidDataException("Unknown animation state.") }
        };
        if (!SystemParametersInfo(0x0049, info.Size, ref info, 3)) throw new Win32Exception();
        return Task.CompletedTask;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo
    {
        public uint Size;
        public int Minimise;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, ref AnimationInfo data, uint flags);
}

public sealed record WallpaperMonitor(string Id, int Height);
public sealed record MonitorWallpaper(string Monitor, string Path);

public interface IWallpaperDesktop : IDisposable
{
    IReadOnlyList<WallpaperMonitor> Monitors { get; }
    void EnsureStatic();
    string GetWallpaper(string monitor);
    void SetWallpaper(string monitor, string path);
}

public sealed class WallpaperOperation(string installation, Func<IWallpaperDesktop>? openDesktop = null) : IOperationHandler
{
    private const string Prefix = "vortex-wallpaper-v1:";
    public string Key => "wallpaper";
    public Privilege Privilege => Privilege.CurrentUser;
    public bool Accepts(string desired) => desired == "vortex";
    public bool IsEqual(string expected, string actual) => expected.Equals(actual, StringComparison.OrdinalIgnoreCase);
    private IWallpaperDesktop Open() => openDesktop?.Invoke() ?? new NativeWallpaperDesktop();

    public Task<string> DetectAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var desktop = Open();
        desktop.EnsureStatic();
        return Task.FromResult(Encode(Monitors(desktop).Select(m => new MonitorWallpaper(m.Id, Restorable(desktop.GetWallpaper(m.Id)))).ToArray()));
    }

    public Task<string> ResolveAsync(string desired, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Accepts(desired)) throw new InvalidDataException("Unknown wallpaper selection.");
        using var desktop = Open();
        desktop.EnsureStatic();
        return Task.FromResult(Encode(Monitors(desktop).Select(m => new MonitorWallpaper(m.Id,
            new[] {1080, 1440, 2160}.OrderBy(size => Math.Abs(size - m.Height))
                .Select(size => Path.Combine(installation, "assets", "wallpapers", $"Vortex-{size}p.jpg"))
                .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("VORTEX wallpaper assets are missing. Reinstall VORTEX and retry the preview."))).ToArray()));
    }

    public Task WriteAsync(string value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var desktop = Open();
        desktop.EnsureStatic();
        var monitors = Monitors(desktop);
        MonitorWallpaper[] target;
        if (value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            target = System.Text.Json.JsonSerializer.Deserialize<MonitorWallpaper[]>(value[Prefix.Length..])
                ?? throw new InvalidDataException("Invalid wallpaper recovery record.");
            if (!target.Select(m => m.Monitor).Order(StringComparer.Ordinal).SequenceEqual(monitors.Select(m => m.Id).Order(StringComparer.Ordinal)))
                throw new InvalidOperationException("Display layout changed. Reconnect the saved displays before applying or restoring wallpaper.");
        }
        else
        {
            if (monitors.Length != 1) throw new InvalidOperationException("This older wallpaper record supports one display. Restore the original display layout before rollback.");
            target = [new(monitors[0].Id, value)];
        }
        foreach (var item in target) Restorable(item.Path);
        var previous = target.ToDictionary(m => m.Monitor, m => Restorable(desktop.GetWallpaper(m.Monitor)));
        List<MonitorWallpaper> attempted = [];
        try
        {
            foreach (var item in target)
            {
                token.ThrowIfCancellationRequested();
                attempted.Add(item);
                desktop.SetWallpaper(item.Monitor, item.Path);
                if (!IsEqual(item.Path, desktop.GetWallpaper(item.Monitor)))
                    throw new IOException("Windows did not keep the selected wallpaper.");
            }
        }
        catch (Exception failure)
        {
            List<Exception> failures = [failure];
            foreach (var item in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var current = desktop.GetWallpaper(item.Monitor);
                    if (IsEqual(current, previous[item.Monitor])) continue;
                    if (!IsEqual(current, item.Path)) throw new IOException("Wallpaper changed externally during recovery; review the recovery journal.");
                    desktop.SetWallpaper(item.Monitor, previous[item.Monitor]);
                    if (!IsEqual(previous[item.Monitor], desktop.GetWallpaper(item.Monitor))) throw new IOException("Wallpaper recovery verification failed.");
                }
                catch (Exception recovery) { failures.Add(recovery); }
            }
            if (failures.Count > 1) throw new AggregateException("Wallpaper update and recovery need review in Recovery.", failures);
            throw;
        }
        return Task.CompletedTask;
    }

    private static WallpaperMonitor[] Monitors(IWallpaperDesktop desktop)
    {
        var monitors = desktop.Monitors.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
        if (monitors.Length == 0) throw new InvalidOperationException("No active display is available. Connect a display and retry the preview.");
        return monitors;
    }
    private static string Restorable(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new FileNotFoundException("Choose a Picture background with an accessible image in Windows Settings > Personalisation > Background, then retry. VORTEX needs the original image for rollback.");
        return path;
    }
    private static string Encode(MonitorWallpaper[] values) => values.Length == 1 ? values[0].Path
        : Prefix + System.Text.Json.JsonSerializer.Serialize(values);

    public static void ValidateStaticBackground(int? mode, uint slideshowStatus)
    {
        if (mode is not null and not 0 || (slideshowStatus & 2) != 0)
            throw new InvalidOperationException("Choose Picture in Windows Settings > Personalisation > Background, then retry the preview. VORTEX can restore static images, but not Windows Spotlight, slideshows or solid-colour modes.");
    }

    private sealed class NativeWallpaperDesktop : IWallpaperDesktop
    {
        private readonly IDesktopWallpaper desktop = (IDesktopWallpaper)Activator.CreateInstance(
            Type.GetTypeFromCLSID(Guid.Parse("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), throwOnError: true)!)!;
        public IReadOnlyList<WallpaperMonitor> Monitors
        {
            get
            {
                desktop.GetMonitorDevicePathCount(out var count);
                List<WallpaperMonitor> attached = [];
                for (uint index = 0; index < count; index++)
                {
                    desktop.GetMonitorDevicePathAt(index, out var id);
                    desktop.GetMonitorRECT(id, out var bounds);
                    if (bounds.Right > bounds.Left && bounds.Bottom > bounds.Top) attached.Add(new(id, bounds.Bottom - bounds.Top));
                }
                return attached;
            }
        }
        public void EnsureStatic()
        {
            desktop.GetStatus(out var status);
            using var preferences = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers");
            ValidateStaticBackground(preferences?.GetValue("BackgroundType") as int?, status);
        }
        public string GetWallpaper(string monitor) { desktop.GetWallpaper(monitor, out var path); return path; }
        public void SetWallpaper(string monitor, string path) => desktop.SetWallpaper(monitor, path);
        public void Dispose() => Marshal.FinalReleaseComObject(desktop);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
        void GetMonitorDevicePathCount(out uint count);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out Rectangle bounds);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(int position);
        void GetPosition(out int position);
        void SetSlideshow(IntPtr items);
        void GetSlideshow(out IntPtr items);
        void SetSlideshowOptions(uint options, uint milliseconds);
        void GetSlideshowOptions(out uint options, out uint milliseconds);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitor, int direction);
        void GetStatus(out uint status);
    }
}
