using System.Collections.Concurrent;
using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     What happened to each Starfield layered material a submesh build examined (SF-LAYERS Part B, N7): one log line
///     per material path, written on its first sighting only, and the counters the Diagnostics tab lists.
///     Platform-neutral and thread-safe: the submesh build can run off the UI thread, so the set of seen paths is a
///     concurrent dictionary keyed OrdinalIgnoreCase and every counter moves by <see cref="Interlocked" />.
/// </summary>
/// <remarks>
///     <para>
///         Two kinds of instance: one per <c>ReferenceMeshCache12</c> (the world view), which the cache registers
///         itself with <c>ResourceRegistry.Instance.Register(instance, WorldInstanceTag)</c> (display name
///         <c>StarfieldLayerStacks[starfield-layer-stacks]</c>) and whose handle it disposes with its other rows; and
///         the process-wide <see cref="Viewer" />, registered once under
///         <see cref="ViewerInstanceTag" /> and passed by every viewer render session (Model Tools, the Explore &gt;
///         Assets preview and the asset tiles), so it logs each path once per run however many sessions draw it.
///     </para>
///     <para>
///         Counters (each moves only on a path's first sighting): <see cref="ResourceStats.EntryCount" /> = layered
///         materials examined; <see cref="ResourceStats.Hits" /> = materials whose stack draws (a stack-only
///         <c>no-color:</c> draw included); <see cref="ResourceStats.Misses" /> = materials kept on the base layer;
///         <see cref="ResourceStats.Processed" /> = <c>budget:</c> refusals only; <see cref="ResourceStats.Failures" />
///         = all refusals (a <c>no-draw:</c> record included); <see cref="ResourceStats.LastError" /> = the last refusal
///         text. Every refusal is a material kept on the base layer, so Misses and Failures agree; both are kept
///         because the Diagnostics grid's Hit rate column reads Hits and Misses and its copied text reads Failures.
///     </para>
/// </remarks>
internal sealed class StarfieldLayerStackDiagnostics : ITrackableResource
{
    /// <summary>The registry tag of a world view's instance (one per <c>ReferenceMeshCache12</c>).</summary>
    internal const string WorldInstanceTag = "starfield-layer-stacks";

    /// <summary>The registry tag of the process-wide <see cref="Viewer" /> instance.</summary>
    internal const string ViewerInstanceTag = "starfield-layer-stacks-viewer";

    /// <summary>The prefix of every line this writes.</summary>
    internal const string LinePrefix = "[Starfield layers] ";

    /// <summary>The prefix of a refusal the texture and descriptor budget made (B21); counted in Processed.</summary>
    internal const string BudgetRefusalPrefix = "budget:";

    private static readonly Lazy<StarfieldLayerStackDiagnostics> LazyViewer = new(CreateViewer);

    private readonly ConcurrentDictionary<string, byte> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<string> _write;
    private long _budgetRefusals;
    private long _drawn;
    private long _examined;
    private string? _lastRefusal;
    private long _refused;

    /// <summary>Creates an instance that writes its lines through <paramref name="write" /> (production: the GUI log).</summary>
    internal StarfieldLayerStackDiagnostics(Action<string> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        _write = write;
    }

    /// <summary>
    ///     The process-wide instance of the viewer sessions, created on first use with <c>Logger.Instance.Info</c> as
    ///     its write delegate and registered once with <see cref="ResourceRegistry.Instance" /> under
    ///     <see cref="ViewerInstanceTag" />. Never unregistered (a process-lifetime row).
    /// </summary>
    internal static StarfieldLayerStackDiagnostics Viewer => LazyViewer.Value;

    public string ResourceName => "StarfieldLayerStacks";

    public ResourceCategory Category => ResourceCategory.GpuMeta;

    public ResourceStats GetStats()
    {
        return new ResourceStats
        {
            EntryCount = Interlocked.Read(ref _examined),
            Hits = Interlocked.Read(ref _drawn),
            Misses = Interlocked.Read(ref _refused),
            Processed = Interlocked.Read(ref _budgetRefusals),
            Failures = Interlocked.Read(ref _refused),
            LastError = Volatile.Read(ref _lastRefusal)
        };
    }

    /// <summary>
    ///     Records what one submesh build decided for the layered material at <paramref name="materialPath" />. Only
    ///     the first sighting of a path (compared OrdinalIgnoreCase) counts and writes; every later record of it is
    ///     ignored. The line is <c>[Starfield layers] {path}: kept the base layer: {refusal}</c> for a refusal, or
    ///     <c>[Starfield layers] {path}: drew {drawnCount} layers; {notes joined by "; "}</c> for a drawn stack (with
    ///     no notes, the line ends after <c>layers</c>).
    /// </summary>
    /// <param name="materialPath">The material path; not null or empty.</param>
    /// <param name="refusal">The refusal text (the base layer is kept), or null when the stack draws.</param>
    /// <param name="notes">The drawn stack's notes (a <c>no-color:</c> note appended last, 11 U9); ignored for a refusal.</param>
    /// <param name="drawnCount">
    ///     The drawn count n (<c>StarfieldLayerStackDraw.DrawnCount</c>, 2 to 5) when <paramref name="refusal" /> is
    ///     null; ignored for a refusal (pass 0).
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="materialPath" /> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="notes" /> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="refusal" /> is null and <paramref name="drawnCount" /> is outside 2 to 5.
    /// </exception>
    internal void Record(string materialPath, string? refusal, IReadOnlyList<string> notes, int drawnCount)
    {
        ArgumentException.ThrowIfNullOrEmpty(materialPath);
        ArgumentNullException.ThrowIfNull(notes);
        if (refusal is null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(drawnCount, 2);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(drawnCount, 5);
        }

        if (!_seen.TryAdd(materialPath, 0))
        {
            return;
        }

        Interlocked.Increment(ref _examined);
        string line;
        if (refusal is null)
        {
            Interlocked.Increment(ref _drawn);
            line = notes.Count == 0
                ? string.Create(CultureInfo.InvariantCulture, $"{LinePrefix}{materialPath}: drew {drawnCount} layers")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{LinePrefix}{materialPath}: drew {drawnCount} layers; {string.Join("; ", notes)}");
        }
        else
        {
            Interlocked.Increment(ref _refused);
            if (refusal.StartsWith(BudgetRefusalPrefix, StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _budgetRefusals);
            }

            Volatile.Write(ref _lastRefusal, refusal);
            line = LinePrefix + materialPath + ": kept the base layer: " + refusal;
        }

        _write(line);
    }

    private static StarfieldLayerStackDiagnostics CreateViewer()
    {
        var viewer = new StarfieldLayerStackDiagnostics(static message => Logger.Instance.Info(message));
        // A process-lifetime row: the handle is never disposed (ResourceRegistry's contract for such resources).
        ResourceRegistry.Instance.Register(viewer, ViewerInstanceTag);
        return viewer;
    }
}
