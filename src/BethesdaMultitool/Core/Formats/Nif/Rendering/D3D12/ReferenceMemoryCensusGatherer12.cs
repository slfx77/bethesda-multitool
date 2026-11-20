using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Procedural;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>What one live memory census covers and against which state it was started.</summary>
/// <param name="Origin">Census origin: the camera when the census began.</param>
/// <param name="Radius">Drawn radius in world units when the census began.</param>
/// <param name="Slack">Per-axis envelope slack S.</param>
/// <param name="Visibility">The renderer's visibility key when the census began.</param>
/// <param name="WorldGeneration">The renderer's world generation when the census began.</param>
/// <param name="BoundsCount">The renderer's resolved-bounds count when the census began.</param>
internal readonly record struct ReferenceMemoryCensusRequest12(
    Vector2 Origin,
    float Radius,
    float Slack,
    ReferenceVisibilityKey Visibility,
    int WorldGeneration,
    int BoundsCount);

/// <summary>Admits one placement into a census: the drawn cull's visibility and non-frustum reach.</summary>
/// <param name="reference">Placement under test.</param>
/// <param name="request">The census being gathered.</param>
/// <returns>Whether the placement belongs to the census.</returns>
internal delegate bool ReferenceMemoryCensusFilter12(
    in RenderableReference reference,
    in ReferenceMemoryCensusRequest12 request);

/// <summary>Outcome of one <see cref="ReferenceMemoryCensusGatherer12{TCell}.Advance" />.</summary>
internal enum ReferenceMemoryCensusAdvanceResult12
{
    /// <summary>Cells remain; nothing is published.</summary>
    Incomplete,

    /// <summary>Every cell was gathered; the builder holds a complete census to publish.</summary>
    Complete,

    /// <summary>A storage bound was reached; the census must never be published.</summary>
    Overflowed,

    /// <summary>The census was cancelled (a world change, or a cancel requested during the slice).</summary>
    Cancelled
}

/// <summary>
///     Gathers the live memory census in bounded slices, apart from the drawn cull, into its own
///     <see cref="ReferenceMeshDemandCensusBuilder12" />. Pure: the cell query, the filter, the source-key and
///     identity functions and the clock are collaborators passed once, so tests drive it with synthetic cells.
///     <para>
///         Re-entry: the source-key function can pump on the render thread. A nested <see cref="Advance" /> does
///         no work; a <see cref="Cancel" /> or <see cref="ReleaseStorage" /> requested during a slice is performed
///         when the slice exits; each placement's inputs are copied out before the source-key call.
///     </para>
/// </summary>
/// <typeparam name="TCell">The renderer's cell type.</typeparam>
internal sealed class ReferenceMemoryCensusGatherer12<TCell>
{
    private readonly Func<TCell, ReferenceMemoryCensusRequest12, List<RenderableReference>, bool> _queryCell;
    private readonly ReferenceMemoryCensusFilter12 _filter;
    private readonly Func<string, string> _sourceKey;
    private readonly Func<string, AlternateTextureSet?, bool, Vector3?, ReferenceMeshDemandIdentity12> _identity;
    private readonly Func<long> _timestamp;
    private readonly int _maxPlacements;
    private readonly int _maxKeys;
    private readonly List<TCell> _cells = [];
    private readonly List<RenderableReference> _scratch = new(256);
    // Both memos live for one frame's slice only (decision C.10). That does not make the published keys a
    // frame old: a key staged in an early slice is published unchanged, so a path whose asset identity changes
    // before publication is caught at admission instead (ReferenceMeshDemand12.NoteRequest, changed identities).
    private readonly Dictionary<string, string> _sourceKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ReferenceMeshDemandIdentity12, int> _identitySlots = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private int _nextCell;
    private int _nextPlacement;
    private bool _hasCurrentCell;
    private int _completedPathCount;
    private bool _pathsOverflowed;
    private bool _advancing;
    private bool _cancelRequested;
    private CensusCancelReason _requestedCancelReason;
    private bool _releaseRequested;

    /// <summary>Creates an idle gatherer.</summary>
    /// <param name="queryCell">Fills the list with one cell's candidates; returns whether its index existed.</param>
    /// <param name="filter">Admits one placement.</param>
    /// <param name="sourceKey">The mesh cache's current source key of a model path.</param>
    /// <param name="identity">The mesh cache's complete identity of a source key and appearance.</param>
    /// <param name="timestamp">A <see cref="Stopwatch" /> timestamp source.</param>
    /// <param name="maxPlacements">Placement bound; tests pass a small one.</param>
    /// <param name="maxKeys">Distinct key (and path) bound; tests pass a small one.</param>
    internal ReferenceMemoryCensusGatherer12(
        Func<TCell, ReferenceMemoryCensusRequest12, List<RenderableReference>, bool> queryCell,
        ReferenceMemoryCensusFilter12 filter,
        Func<string, string> sourceKey,
        Func<string, AlternateTextureSet?, bool, Vector3?, ReferenceMeshDemandIdentity12> identity,
        Func<long> timestamp,
        int maxPlacements = ReferenceMemoryCensusPolicy12.MaxCensusPlacements,
        int maxKeys = ReferenceMemoryCensusPolicy12.MaxCensusKeys)
    {
        ArgumentNullException.ThrowIfNull(queryCell);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(sourceKey);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(timestamp);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPlacements);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxKeys);
        _queryCell = queryCell;
        _filter = filter;
        _sourceKey = sourceKey;
        _identity = identity;
        _timestamp = timestamp;
        _maxPlacements = maxPlacements;
        _maxKeys = maxKeys;
    }

    /// <summary>Gets the gatherer's state.</summary>
    internal CensusPhase Phase { get; private set; }

    /// <summary>Gets the census being (or last) gathered.</summary>
    internal ReferenceMemoryCensusRequest12 Request { get; private set; }

    /// <summary>Gets the staging builder; complete only after <see cref="Advance" /> returned Complete.</summary>
    internal ReferenceMeshDemandCensusBuilder12 Builder { get; } = new();

    /// <summary>Gets the cells gathered so far.</summary>
    internal int CellsDone { get; private set; }

    /// <summary>Gets the cells of the census.</summary>
    internal int CellsTotal { get; private set; }

    /// <summary>Gets the cell snapshots queried this slice, excluding a retained snapshot's continuation.</summary>
    internal int SliceCellsVisited { get; private set; }

    /// <summary>Gets the cells this slice visited whose placement index did not exist before.</summary>
    internal int SliceCellBakes { get; private set; }

    /// <summary>Gets the slowest cell portion of this slice, its query (if any) and placements included.</summary>
    internal double SliceMaxCellMilliseconds { get; private set; }

    /// <summary>Gets the placements this slice walked.</summary>
    internal int SlicePlacementsWalked { get; private set; }

    /// <summary>Gets the source-key calls this slice made.</summary>
    internal int SliceSourceKeyCalls { get; private set; }

    /// <summary>Gets the placements included so far.</summary>
    internal int PlacementsIncluded { get; private set; }

    /// <summary>Gets the census's distinct model paths so far (the whole census's once it completed).</summary>
    internal int DistinctPaths => Phase == CensusPhase.Published ? _completedPathCount : _paths.Count;

    /// <summary>Gets the census's distinct admission keys so far.</summary>
    internal int DistinctIdentities => Builder.SlotCount;

    /// <summary>Gets the frames this census has advanced.</summary>
    internal int GatherFrames { get; private set; }

    /// <summary>Gets the reason of the last cancel that stopped a census.</summary>
    internal CensusCancelReason LastCancelReason { get; private set; }

    /// <summary>Gets the cells retained for the census.</summary>
    internal int RetainedCellCount => _cells.Count;

    /// <summary>Gets the placements staged in the builder.</summary>
    internal int StagedEntryCount => Builder.PlacementCount;

    /// <summary>Starts a census over a world's cells, discarding anything staged.</summary>
    /// <param name="request">What the census covers.</param>
    /// <param name="cells">The census cells; copied.</param>
    /// <exception cref="InvalidOperationException">Called during a slice.</exception>
    internal void Begin(in ReferenceMemoryCensusRequest12 request, IEnumerable<TCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (_advancing)
        {
            throw new InvalidOperationException("A memory census cannot begin during its own slice.");
        }
        ClearWork();
        Request = request;
        _cells.AddRange(cells);
        CellsTotal = _cells.Count;
        Builder.Begin(request.Origin, request.Radius, request.Slack, _maxPlacements, _maxKeys);
        Phase = CensusPhase.Gathering;
    }

    /// <summary>
    ///     Gathers until the budget is spent, yielding within dense cells. At least one placement (or empty cell)
    ///     advances; a single cell query or placement callback can exceed the best-effort budget.
    /// </summary>
    /// <param name="sliceStartTimestamp">Timestamp the budget counts from.</param>
    /// <param name="budgetMilliseconds">Slice budget.</param>
    /// <param name="currentWorldGeneration">The renderer's world generation now.</param>
    /// <returns>The outcome; Cancelled when not gathering or when the world changed.</returns>
    internal ReferenceMemoryCensusAdvanceResult12 Advance(long sliceStartTimestamp, double budgetMilliseconds,
        int currentWorldGeneration)
    {
        if (_advancing)
        {
            return ReferenceMemoryCensusAdvanceResult12.Incomplete;
        }
        SliceCellsVisited = 0;
        SliceCellBakes = 0;
        SliceMaxCellMilliseconds = 0;
        SlicePlacementsWalked = 0;
        SliceSourceKeyCalls = 0;
        if (Phase != CensusPhase.Gathering)
        {
            return ReferenceMemoryCensusAdvanceResult12.Cancelled;
        }
        if (Request.WorldGeneration != currentWorldGeneration)
        {
            CancelNow(CensusCancelReason.World);
            return ReferenceMemoryCensusAdvanceResult12.Cancelled;
        }

        _advancing = true;
        try
        {
            GatherFrames++;
            _sourceKeys.Clear();
            _identitySlots.Clear();
            var request = Request;
            var first = true;
            while (_nextCell < _cells.Count && !_cancelRequested)
            {
                if (!first && ElapsedMilliseconds(sliceStartTimestamp) >= budgetMilliseconds)
                {
                    break;
                }
                var cellStarted = _timestamp();
                if (!_hasCurrentCell)
                {
                    _scratch.Clear();
                    var indexExisted = _queryCell(_cells[_nextCell], request, _scratch);
                    _hasCurrentCell = true;
                    SliceCellsVisited++;
                    if (!indexExisted)
                    {
                        SliceCellBakes++;
                    }
                }
                var gathered = GatherCell(in request, sliceStartTimestamp, budgetMilliseconds, ref first);
                SliceMaxCellMilliseconds = Math.Max(SliceMaxCellMilliseconds, ElapsedMilliseconds(cellStarted));
                if (!gathered)
                {
                    break;
                }
                first = false;
                _scratch.Clear();
                _hasCurrentCell = false;
                _nextPlacement = 0;
                _nextCell++;
                CellsDone = _nextCell;
            }
        }
        finally
        {
            _advancing = false;
        }

        if (_cancelRequested)
        {
            var release = _releaseRequested;
            CancelNow(_requestedCancelReason);
            if (release)
            {
                ReleaseStorage();
            }
            return ReferenceMemoryCensusAdvanceResult12.Cancelled;
        }
        if (Builder.Overflowed || _pathsOverflowed)
        {
            Phase = CensusPhase.Overflowed;
            return ReferenceMemoryCensusAdvanceResult12.Overflowed;
        }
        if (_nextCell < _cells.Count)
        {
            return ReferenceMemoryCensusAdvanceResult12.Incomplete;
        }
        // The builder keeps the complete census for publication; the walk's own storage is released now.
        _completedPathCount = _paths.Count;
        _cells.Clear();
        _sourceKeys.Clear();
        _identitySlots.Clear();
        _paths.Clear();
        Phase = CensusPhase.Published;
        return ReferenceMemoryCensusAdvanceResult12.Complete;
    }

    /// <summary>Cancels the census and clears its storage (references released, capacity kept).</summary>
    /// <param name="reason">Why; recorded as <see cref="LastCancelReason" /> when a census was stopped.</param>
    internal void Cancel(CensusCancelReason reason)
    {
        if (_advancing)
        {
            _cancelRequested = true;
            _requestedCancelReason = reason;
            return;
        }
        CancelNow(reason);
    }

    /// <summary>Cancels the census and drops the capacity of every list it owns, the builder's included.</summary>
    internal void ReleaseStorage()
    {
        if (_advancing)
        {
            _cancelRequested = true;
            _releaseRequested = true;
            if (_requestedCancelReason == CensusCancelReason.None)
            {
                _requestedCancelReason = CensusCancelReason.World;
            }
            return;
        }
        CancelNow(CensusCancelReason.World);
        // Builder.Clear keeps the lists of an already clear builder (C2); disposal drops them (FB-8).
        Builder.ReleaseStorage();
        _cells.TrimExcess();
        _scratch.TrimExcess();
        _sourceKeys.TrimExcess();
        _identitySlots.TrimExcess();
        _paths.TrimExcess();
    }

    /// <summary>Resumes a cell snapshot, retaining its cursor when the slice expires.</summary>
    /// <param name="request">The census being gathered.</param>
    /// <param name="sliceStartTimestamp">Timestamp the budget counts from.</param>
    /// <param name="budgetMilliseconds">Slice budget.</param>
    /// <param name="first">Whether this slice has yet to walk a placement or finish an empty cell.</param>
    /// <returns>False when the budget expires, the census overflows or a cancel is requested.</returns>
    private bool GatherCell(in ReferenceMemoryCensusRequest12 request, long sliceStartTimestamp,
        double budgetMilliseconds, ref bool first)
    {
        var candidates = CollectionsMarshal.AsSpan(_scratch);
        while (_nextPlacement < candidates.Length && !_cancelRequested)
        {
            if (!first && ElapsedMilliseconds(sliceStartTimestamp) >= budgetMilliseconds)
            {
                return false;
            }
            first = false;
            ref readonly var reference = ref candidates[_nextPlacement];
            SlicePlacementsWalked++;
            if (!_filter(in reference, in request))
            {
                _nextPlacement++;
                continue;
            }
            // Copied out before the source-key call, which may pump on this thread (VERIFY.md 2(d)).
            var modelPath = reference.ModelPath;
            var alternateTextures = reference.AlternateTextures;
            var flamesOff = reference.FlamesOff;
            var combinedOrigin = reference.CombinedGeometryOrigin;
            var generated = reference.BendableSplineMesh;
            var boundsCenter = reference.BoundsCenter;
            var slot = GetPlacementSlot(modelPath, alternateTextures, flamesOff, combinedOrigin, generated);
            if (slot < 0 || !Builder.TryAdd(slot, new Vector2(boundsCenter.X, boundsCenter.Y)))
            {
                return false;
            }
            PlacementsIncluded++;
            _nextPlacement++;
        }
        return !_cancelRequested;
    }

    /// <summary>Reuses an exact admission identity's builder slot for this slice. Generated meshes use their own key.</summary>
    /// <param name="modelPath">Copied model path.</param>
    /// <param name="alternateTextures">Copied appearance set.</param>
    /// <param name="flamesOff">Copied flame mode.</param>
    /// <param name="combinedOrigin">Copied combined-geometry origin.</param>
    /// <param name="generated">Copied generated mesh.</param>
    /// <returns>The case-insensitive builder slot, or -1 on overflow or cancellation.</returns>
    private int GetPlacementSlot(string modelPath, AlternateTextureSet? alternateTextures, bool flamesOff,
        Vector3? combinedOrigin, BendableSplineRenderMesh? generated)
    {
        if (generated is not null)
        {
            return Builder.SlotFor(generated.CacheKey);
        }
        if (!_sourceKeys.TryGetValue(modelPath, out var sourceKey))
        {
            SliceSourceKeyCalls++;
            sourceKey = _sourceKey(modelPath);
            if (_cancelRequested)
            {
                return -1;
            }
            _sourceKeys[modelPath] = sourceKey;
            if (!_paths.Contains(modelPath))
            {
                if (_paths.Count >= _maxKeys)
                {
                    _pathsOverflowed = true;
                    return -1;
                }
                _paths.Add(modelPath);
            }
        }
        var identity = _identity(sourceKey, alternateTextures, flamesOff, combinedOrigin);
        if (!_identitySlots.TryGetValue(identity, out var slot))
        {
            slot = Builder.SlotFor(identity.ToCacheKey());
            _identitySlots.Add(identity, slot);
        }
        return slot;
    }

    /// <summary>Stops the census at once and clears every list it owns, keeping their capacity.</summary>
    /// <param name="reason">Recorded when a census was stopped.</param>
    private void CancelNow(CensusCancelReason reason)
    {
        if (Phase != CensusPhase.Idle && reason != CensusCancelReason.None)
        {
            LastCancelReason = reason;
        }
        ClearWork();
        Phase = CensusPhase.Idle;
    }

    /// <summary>Clears the walk's storage and the builder; counters of the slice survive for the frame log.</summary>
    private void ClearWork()
    {
        _cells.Clear();
        _scratch.Clear();
        _sourceKeys.Clear();
        _identitySlots.Clear();
        _paths.Clear();
        Builder.Clear();
        _nextCell = 0;
        _nextPlacement = 0;
        _hasCurrentCell = false;
        _completedPathCount = 0;
        _pathsOverflowed = false;
        _cancelRequested = false;
        _requestedCancelReason = CensusCancelReason.None;
        _releaseRequested = false;
        CellsDone = 0;
        CellsTotal = 0;
        PlacementsIncluded = 0;
        GatherFrames = 0;
    }

    /// <summary>Milliseconds since a timestamp of the clock source.</summary>
    /// <param name="started">Earlier timestamp.</param>
    /// <returns>Elapsed milliseconds.</returns>
    private double ElapsedMilliseconds(long started) =>
        (_timestamp() - started) * 1000.0 / Stopwatch.Frequency;
}
