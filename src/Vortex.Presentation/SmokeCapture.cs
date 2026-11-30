using System.IO;
using System.Diagnostics;
using Vortex.Core;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Vortex.Presentation;

public static class SmokeCapture
{
    public static async Task RunIfRequestedAsync(string[] args, Window window, Func<bool> isBusy, Func<bool> initialized, Action<int> shutdown,
        Action? prepareCapture = null)
    {
        var index = Array.IndexOf(args, "--smoke-test");
        if (index < 0) return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            while (isBusy()) await Task.Delay(100, timeout.Token);
            if (!initialized()) throw new InvalidOperationException("Initialisation failed.");
            prepareCapture?.Invoke();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            if (window.ActualWidth < 100 || window.ActualHeight < 100 || window.DataContext is null)
                throw new InvalidOperationException("The initial window did not render.");
            if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoded = new PngBitmapEncoder();
                encoded.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(args[index + 1]);
                encoded.Save(output);
            }
            var benchmark = Array.IndexOf(args, "--benchmark");
            if (benchmark >= 0 && benchmark + 1 < args.Length)
                await MeasureAsync(args[benchmark + 1], timeout.Token);
            shutdown(0);
        }
        catch { shutdown(1); }
    }

    private static async Task MeasureAsync(string destination, CancellationToken token)
    {
        using var process = Process.GetCurrentProcess();
        var readyMs = (DateTime.Now - process.StartTime).TotalMilliseconds;
        await Task.Delay(TimeSpan.FromSeconds(2), token);
        var interval = Stopwatch.StartNew();
        var before = process.TotalProcessorTime;
        await Task.Delay(TimeSpan.FromSeconds(12), token);
        process.Refresh();
        var cpu = (process.TotalProcessorTime - before).TotalMilliseconds;
        await VortexJson.WriteAsync(destination, new
        {
            ReadyMilliseconds = Math.Round(readyMs),
            IdleSampleSeconds = Math.Round(interval.Elapsed.TotalSeconds, 2),
            ProcessCpuMilliseconds = Math.Round(cpu, 1),
            MeanCpuPercent = Math.Round(100 * cpu / (interval.Elapsed.TotalMilliseconds * Environment.ProcessorCount), 3),
            WorkingSetMiB = Math.Round(process.WorkingSet64 / 1048576d, 1),
            PrivateMemoryMiB = Math.Round(process.PrivateMemorySize64 / 1048576d, 1),
            LogicalProcessors = Environment.ProcessorCount
        }, token);
    }
}
