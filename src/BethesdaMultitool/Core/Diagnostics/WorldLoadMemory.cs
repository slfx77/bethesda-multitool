using System.Runtime;

namespace BethesdaMultitool.Core.Diagnostics;

/// <summary>Gives back what reading a world left behind, before the viewer starts to stream it.</summary>
internal static class WorldLoadMemory
{
    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     Collects and compacts the whole heap once. Reading Fallout 4 ends with several times the memory held that is
    ///     still in use (3.4 GB became 0.7 GB), and the collector keeps the rest for the streaming that follows. Run off
    ///     the window thread, while the loading message is still shown: every thread stops for about half a second.
    /// </summary>
    internal static void ReleaseLeftovers()
    {
        var held = GC.GetGCMemoryInfo().TotalCommittedBytes;
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
#pragma warning disable S1215
        // One collection per loaded world, at the one moment nothing is drawn.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#pragma warning restore S1215
        var info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        Log.Info("World loaded: the heap went from {0:N0} to {1:N0} MB in {2:N0} ms.",
            held / 1048576, info.TotalCommittedBytes / 1048576, info.PauseDurations[0].TotalMilliseconds);
    }
}
