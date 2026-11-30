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

public sealed class WallpaperOperation(string installation) : IOperationHandler
{
    public string Key => "wallpaper";
    public Privilege Privilege => Privilege.CurrentUser;
    public bool Accepts(string desired) => desired == "vortex";
    public bool IsEqual(string expected, string actual) => expected.Equals(actual, StringComparison.OrdinalIgnoreCase);

    public Task<string> DetectAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(UseDesktop((desktop, monitor) =>
        {
            desktop.GetWallpaper(monitor, out var wallpaper);
            if (string.IsNullOrWhiteSpace(wallpaper) || !File.Exists(wallpaper))
                throw new InvalidOperationException("A restorable static wallpaper file is required.");
            return wallpaper;
        }));
    }

    public Task<string> ResolveAsync(string desired, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Accepts(desired)) throw new InvalidDataException("Unknown wallpaper selection.");
        return Task.FromResult(UseDesktop((desktop, monitor) =>
        {
            desktop.GetMonitorRECT(monitor, out var bounds);
            var height = bounds.Bottom - bounds.Top;
            var sizes = new[] { 1080, 1440, 2160 }.OrderBy(size => Math.Abs(size - height));
            foreach (var size in sizes)
            {
                var path = Path.Combine(installation, "assets", "wallpapers", $"Vortex-{size}p.jpg");
                if (File.Exists(path)) return path;
            }
            throw new FileNotFoundException("VORTEX wallpaper assets are unavailable.");
        }));
    }

    public Task WriteAsync(string value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(value) || !File.Exists(value))
            throw new FileNotFoundException("The saved wallpaper is unavailable.");
        UseDesktop((desktop, monitor) => { desktop.SetWallpaper(monitor, value); return true; });
        return Task.CompletedTask;
    }

    private static T UseDesktop<T>(Func<IDesktopWallpaper, string, T> action)
    {
        var type = Type.GetTypeFromCLSID(Guid.Parse("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), throwOnError: true)!;
        var desktop = (IDesktopWallpaper)Activator.CreateInstance(type)!;
        try
        {
            desktop.GetMonitorDevicePathCount(out var count);
            if (count != 1) throw new InvalidOperationException("Wallpaper changes require exactly one display.");
            desktop.GetStatus(out var status);
            if ((status & 6) != 0) throw new InvalidOperationException("Wallpaper changes require a static desktop background.");
            desktop.GetMonitorDevicePathAt(0, out var monitor);
            return action(desktop, monitor);
        }
        finally { Marshal.FinalReleaseComObject(desktop); }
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
