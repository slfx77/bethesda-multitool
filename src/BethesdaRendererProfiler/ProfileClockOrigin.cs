using System.ComponentModel;
using System.Diagnostics;

namespace BethesdaRendererProfiler;

/// <summary>
///     The origin of the profiler's monotonic clock: the <see cref="Stopwatch" /> timestamp taken by the first
///     statement of <c>Program.Main</c>, and the one wall-clock term that places it after process start.
///     <para>
///         Managed code cannot read a <see cref="Stopwatch" /> before its entry point, so "since process start" is the
///         entry point's offset from <see cref="Process.StartTime" /> (read once, from the wall clock) plus monotonic
///         time since the entry point. The offset is a constant, so every difference between two later times stays
///         monotonic.
///     </para>
/// </summary>
/// <param name="EntryTimestamp">The <see cref="Stopwatch" /> timestamp of the profiler's entry point.</param>
/// <param name="ProcessStartToEntryMilliseconds">
///     Milliseconds from <see cref="Process.StartTime" /> to <paramref name="EntryTimestamp" />, or
///     <see langword="null" /> when the start time could not be read; times since process start are then times since
///     the entry point.
/// </param>
internal readonly record struct ProfileClockOrigin(long EntryTimestamp, double? ProcessStartToEntryMilliseconds)
{
    /// <summary>Captures the origin now. Call it first in <c>Program.Main</c>.</summary>
    /// <returns>The entry timestamp and, when the operating system reports the start time, its offset.</returns>
    internal static ProfileClockOrigin Capture()
    {
        var entryTimestamp = Stopwatch.GetTimestamp();
        var nowUtc = DateTime.UtcNow;
        try
        {
            using var process = Process.GetCurrentProcess();
            var offset = (nowUtc - process.StartTime.ToUniversalTime()).TotalMilliseconds;
            return new ProfileClockOrigin(entryTimestamp, Math.Max(0d, offset));
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return new ProfileClockOrigin(entryTimestamp, null);
        }
    }
}
