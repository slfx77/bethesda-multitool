using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Reads this process's memory counters for the renderer-profiler trace. Callers sample at the trace's aggregate
///     cadence (a <c>frame-aggregate</c> flush, a <c>profile-window</c> phase) and never per frame, and every sample
///     carries its own cost (<see cref="RendererProcessMemorySample.SampleMicroseconds" />).
///     <para>
///         On Windows the counters come from <c>K32GetProcessMemoryInfo</c> on the current-process pseudo-handle
///         (<see cref="WindowsCountersSource" />): <c>PrivateUsage</c>, <c>WorkingSetSize</c>,
///         <c>PeakWorkingSetSize</c> and <c>PeakPagefileUsage</c>, the same values
///         <see cref="Process.PrivateMemorySize64" />, <see cref="Process.WorkingSet64" />,
///         <see cref="Process.PeakWorkingSet64" /> and <see cref="Process.PeakPagedMemorySize64" /> report, read in
///         microseconds. A <see cref="Process" /> reading is the fallback (<see cref="ProcessSource" />) for other
///         platforms and for a refused call. On Windows it takes a system-wide snapshot of every process and thread,
///         measured at 10 to 17 ms with <see cref="Process.Refresh" /> on a desktop running 726 processes and 13,522
///         threads (2026-10-09); on the UI thread that would put a hitch into one frame of every aggregate, in the
///         very p99 and 1% low the profiler scores.
///     </para>
///     <para>
///         A reading neither path can take is returned with <see langword="null" /> counters and an error rather than
///         thrown: the World tab samples inside its frame loop, where an exception would count as a failed frame.
///     </para>
/// </summary>
internal static class RendererProcessMemorySampler
{
    /// <summary><see cref="RendererProcessMemorySample.Source" /> of a <c>K32GetProcessMemoryInfo</c> reading.</summary>
    internal const string WindowsCountersSource = "GetProcessMemoryInfo";

    /// <summary><see cref="RendererProcessMemorySample.Source" /> of a <see cref="Process" /> reading.</summary>
    internal const string ProcessSource = "System.Diagnostics.Process";

    /// <summary>Reads the process counters, then the managed heap, as one sample.</summary>
    /// <returns>The sample; its process counters are <see langword="null" /> and its error set when no read succeeded.</returns>
    internal static RendererProcessMemorySample Sample()
    {
        var started = Stopwatch.GetTimestamp();
        string? windowsError = null;
        var counters = OperatingSystem.IsWindows() ? TryReadWindowsCounters(out windowsError) : null;
        var source = counters is null ? null : WindowsCountersSource;
        string? error = null;
        if (counters is null)
        {
            counters = TryReadProcessCounters(out var processError);
            if (counters is not null)
            {
                source = ProcessSource;
            }
            else if (windowsError is not null)
            {
                error = $"{windowsError}; {processError}";
            }
            else
            {
                error = processError;
            }
        }

        var managedHeapBytes = GC.GetTotalMemory(false);
        var managedCommittedBytes = GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes;
        return new RendererProcessMemorySample(
            counters?.Private,
            counters?.WorkingSet,
            counters?.PeakWorkingSet,
            counters?.PeakPagefile,
            managedHeapBytes,
            managedCommittedBytes,
            Stopwatch.GetElapsedTime(started).TotalMicroseconds,
            source,
            error);
    }

    private static Counters? TryReadWindowsCounters(out string? error)
    {
        error = null;
        try
        {
            var counters = new ProcessMemoryCountersEx { Size = (uint)Marshal.SizeOf<ProcessMemoryCountersEx>() };
            if (K32GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.Size))
            {
                return new Counters(
                    checked((long)counters.PrivateUsage),
                    checked((long)counters.WorkingSetSize),
                    checked((long)counters.PeakWorkingSetSize),
                    checked((long)counters.PeakPagefileUsage));
            }

            error = $"K32GetProcessMemoryInfo failed: Win32 error {Marshal.GetLastPInvokeError()}";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
        }

        return null;
    }

    /// <summary>
    ///     Reads the four counters through a fresh <see cref="Process" />, which needs no <see cref="Process.Refresh" />:
    ///     its first counter read fills its process information and the other three are read from the same fill.
    /// </summary>
    private static Counters? TryReadProcessCounters(out string? error)
    {
        error = null;
        try
        {
            using var process = Process.GetCurrentProcess();
            return new Counters(
                process.PrivateMemorySize64,
                process.WorkingSet64,
                process.PeakWorkingSet64,
                process.PeakPagedMemorySize64);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(
        IntPtr processHandle,
        ref ProcessMemoryCountersEx counters,
        uint size);

    /// <summary>The four process counters of one reading, in bytes.</summary>
    private readonly record struct Counters(long Private, long WorkingSet, long PeakWorkingSet, long PeakPagefile);

    /// <summary>Win32 <c>PROCESS_MEMORY_COUNTERS_EX</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx
    {
        internal uint Size;
        internal uint PageFaultCount;
        internal nuint PeakWorkingSetSize;
        internal nuint WorkingSetSize;
        internal nuint QuotaPeakPagedPoolUsage;
        internal nuint QuotaPagedPoolUsage;
        internal nuint QuotaPeakNonPagedPoolUsage;
        internal nuint QuotaNonPagedPoolUsage;
        internal nuint PagefileUsage;
        internal nuint PeakPagefileUsage;
        internal nuint PrivateUsage;
    }
}
