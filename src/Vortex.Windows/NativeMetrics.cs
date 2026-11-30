using System.Runtime.InteropServices;
using Vortex.Core;

namespace Vortex.Windows;

public sealed class NativeMetrics
{
    private ulong previousIdle, previousTotal;
    private uint[] processIds = new uint[512];

    public void Reset() => (previousIdle, previousTotal) = (0, 0);

    public LiveMetrics Sample()
    {
        double? cpu = null;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var nowTotal = kernel.Value + user.Value;
            var nowIdle = idle.Value;
            if (previousTotal != 0 && nowTotal > previousTotal && nowIdle >= previousIdle)
                cpu = Math.Clamp(100.0 * (1 - (double)(nowIdle - previousIdle) / (nowTotal - previousTotal)), 0, 100);
            (previousIdle, previousTotal) = (nowIdle, nowTotal);
        }
        var memory = MemoryStatus();
        return new(cpu, memory?.Load, ReadProcessCount());
    }

    private int ReadProcessCount()
    {
        while (processIds.Length < 32768)
        {
            var capacity = (uint)(processIds.Length * sizeof(uint));
            if (!K32EnumProcesses(processIds, capacity, out var needed)) return -1;
            if (needed < capacity) return (int)(needed / sizeof(uint));
            Array.Resize(ref processIds, processIds.Length * 2);
        }
        return -1;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32EnumProcesses([Out] uint[] processes, uint capacity, out uint bytes);

    public static long TotalMemory() => (long)(MemoryStatus()?.TotalPhysical ?? 0);

    private static Memory? MemoryStatus()
    {
        var status = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        return GlobalMemoryStatusEx(ref status) ? status : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low, High;
        public readonly ulong Value => (ulong)High << 32 | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref Memory status);
}
