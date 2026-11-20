using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Procedural;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Resources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The sliced census gatherer (FO76-REFS-MOTION 3.1, C.5, C.6, C.10), driven with synthetic cells named by
///     strings and a frozen clock. Zero-budget slices advance one placement or empty cell.
/// </summary>
public sealed class ReferenceMemoryCensusGathererTests
{
    private const int World = 1;

    /// <summary>Single-placement cells advance once per zero-budget slice; infinity completes in one slice.</summary>
    [Fact]
    public void BudgetAlwaysRunsOneCellAndStopsWhenSpent()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "a.nif"));
        harness.AddCell("c1", Placement(2, "b.nif"));
        harness.AddCell("c2", Placement(3, "c.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(1, gatherer.SliceCellsVisited);
        Assert.Equal(1, gatherer.CellsDone);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(2, gatherer.CellsDone);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, gatherer.Advance(0, 0, World));
        Assert.Equal(3, gatherer.CellsDone);
        Assert.Equal(CensusPhase.Published, gatherer.Phase);
        Assert.Equal(3, gatherer.GatherFrames);
        Assert.Equal(0, gatherer.RetainedCellCount);

        var once = harness.Create();
        once.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, once.Advance(0, double.PositiveInfinity, World));
        Assert.Equal(3, once.SliceCellsVisited);
        Assert.Equal(3, once.PlacementsIncluded);
        Assert.Equal(3, once.Builder.PlacementCount);
        Assert.Equal(3, once.DistinctPaths);
    }

    /// <summary>The source-key memo lives one slice: a path in two slices costs two calls, in one slice one.</summary>
    [Fact]
    public void SourceKeyMemoIsClearedEverySlice()
    {
        var sameSlice = new Harness();
        sameSlice.AddCell("c0", Placement(1, "a.nif"), Placement(2, "a.nif"));
        var gatherer = sameSlice.Create();
        gatherer.Begin(Request(), sameSlice.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete,
            gatherer.Advance(0, double.PositiveInfinity, World));
        Assert.Equal(1, sameSlice.SourceKeyCalls);
        Assert.Equal(1, gatherer.Builder.SlotCount);
        Assert.Equal(2, gatherer.Builder.PlacementCount);

        var twoSlices = new Harness();
        twoSlices.AddCell("c0", Placement(1, "a.nif"));
        twoSlices.AddCell("c1", Placement(2, "a.nif"));
        var sliced = twoSlices.Create();
        sliced.Begin(Request(), twoSlices.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, sliced.Advance(0, 0, World));
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, sliced.Advance(0, 0, World));
        Assert.Equal(2, twoSlices.SourceKeyCalls);
        Assert.Equal(1, sliced.SliceSourceKeyCalls);
        Assert.Equal(1, sliced.DistinctPaths);
    }

    /// <summary>Resolved aliases share their builder slot while different appearances retain their own placements.</summary>
    [Fact]
    public void ResolvedAliasesReuseSlotsAndPreserveVariantPositionOrder()
    {
        var harness = new Harness { SourceKeyOf = path => path == "b.nif" ? "COMMON" : "common" };
        harness.AddCell("c0", Placement(1, "a.nif"), Placement(2, "b.nif") with { FlamesOff = true },
            Placement(3, "b.nif"), Placement(4, "a.nif"), Placement(5, "b.nif") with { FlamesOff = true });
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete,
            gatherer.Advance(0, double.PositiveInfinity, World));
        Assert.Equal(2, harness.SourceKeyCalls);
        Assert.Equal(2, gatherer.Builder.SlotCount);
        Assert.Equal("common", gatherer.Builder.KeyAt(0));
        var variant = new ReferenceMeshDemandIdentity12("COMMON", false, null, true, null);
        Assert.Equal(variant.ToCacheKey(), gatherer.Builder.KeyAt(1));
        Assert.Equal(new[] { new Vector2(1, 0), new Vector2(3, 0), new Vector2(4, 0) },
            gatherer.Builder.PositionsAt(0).ToArray());
        Assert.Equal(new[] { new Vector2(2, 0), new Vector2(5, 0) }, gatherer.Builder.PositionsAt(1).ToArray());
    }

    /// <summary>A generated spline is keyed by its own cache key, as admission does, with no source lookup.</summary>
    [Fact]
    public void GeneratedSplineUsesItsCacheKey()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "generated-spline", BendableSplineGeometry.BuildCacheKey(7)));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, gatherer.Advance(0, 0, World));
        Assert.Equal(0, harness.SourceKeyCalls);
        Assert.Equal(BendableSplineGeometry.BuildCacheKey(7), gatherer.Builder.KeyAt(0));
    }

    [Fact]
    public void FilteredPlacementsAreWalkedButNotIncluded()
    {
        var harness = new Harness { ExcludedFormId = 2 };
        harness.AddCell("c0", Placement(1, "a.nif"), Placement(2, "b.nif"), Placement(3, "c.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete,
            gatherer.Advance(0, double.PositiveInfinity, World));
        Assert.Equal(3, gatherer.SlicePlacementsWalked);
        Assert.Equal(2, gatherer.PlacementsIncluded);
        Assert.Equal(2, harness.SourceKeyCalls);
    }

    /// <summary>A slice of a census begun in another world cancels before the cell query runs.</summary>
    [Fact]
    public void WorldChangeCancelsBeforeAnyCellQuery()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "a.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Cancelled, gatherer.Advance(0, 0, World + 1));
        Assert.Equal(0, harness.QueryCalls);
        Assert.Equal(CensusPhase.Idle, gatherer.Phase);
        Assert.Equal(CensusCancelReason.World, gatherer.LastCancelReason);
    }

    /// <summary>
    ///     A source-key call that pumps into Cancel and a nested Advance: the nested slice does nothing, the cancel
    ///     waits for the outer slice to exit, and no placement read after it is ever a cleared default (a null path).
    /// </summary>
    [Fact]
    public void ReentrantCancelIsDeferredToTheEndOfTheSlice()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "a.nif"), Placement(2, "b.nif"), Placement(3, "c.nif"));
        harness.AddCell("c1", Placement(4, "d.nif"));
        var gatherer = harness.Create();
        var nested = ReferenceMemoryCensusAdvanceResult12.Complete;
        var phaseInside = CensusPhase.Idle;
        harness.OnSourceKey = () =>
        {
            harness.OnSourceKey = null;
            gatherer.Cancel(CensusCancelReason.Visibility);
            phaseInside = gatherer.Phase;
            nested = gatherer.Advance(0, double.PositiveInfinity, World);
        };
        gatherer.Begin(Request(), harness.CellNames);

        var outer = gatherer.Advance(0, double.PositiveInfinity, World);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, nested);
        Assert.Equal(CensusPhase.Gathering, phaseInside);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Cancelled, outer);
        Assert.Equal(CensusPhase.Idle, gatherer.Phase);
        Assert.Equal(CensusCancelReason.Visibility, gatherer.LastCancelReason);
        Assert.Equal(1, harness.QueryCalls);
        Assert.All(harness.FilteredPaths, static path => Assert.NotNull(path));
        Assert.All(harness.SourceKeyPaths, static path => Assert.NotNull(path));
        Assert.Equal(1, harness.SourceKeyCalls);
        Assert.Equal(0, gatherer.StagedEntryCount);
        Assert.Equal(0, gatherer.RetainedCellCount);
    }

    [Fact]
    public void CancelAndReleaseStorageLeaveNothingRetained()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "a.nif"));
        harness.AddCell("c1", Placement(2, "b.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(2, gatherer.RetainedCellCount);
        Assert.Equal(1, gatherer.StagedEntryCount);

        gatherer.Cancel(CensusCancelReason.Escaped);
        Assert.Equal(0, gatherer.RetainedCellCount);
        Assert.Equal(0, gatherer.StagedEntryCount);
        Assert.Equal(CensusCancelReason.Escaped, gatherer.LastCancelReason);

        gatherer.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        gatherer.ReleaseStorage();
        Assert.Equal(0, gatherer.RetainedCellCount);
        Assert.Equal(0, gatherer.StagedEntryCount);
        Assert.Equal(CensusPhase.Idle, gatherer.Phase);
    }

    /// <summary>Past the placement bound or the key bound the census overflows instead of dropping entries.</summary>
    [Fact]
    public void BoundsOverflowTheCensus()
    {
        var placements = new Harness();
        placements.AddCell("c0", Placement(1, "a.nif"), Placement(2, "a.nif"), Placement(3, "a.nif"));
        var byPlacements = placements.Create(maxPlacements: 2);
        byPlacements.Begin(Request(), placements.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Overflowed,
            byPlacements.Advance(0, double.PositiveInfinity, World));
        Assert.Equal(CensusPhase.Overflowed, byPlacements.Phase);

        // One path, three admission identities: plain, detached flames and a combined-geometry origin.
        var keys = new Harness();
        keys.AddCell(
            "c0",
            Placement(1, "a.nif"),
            Placement(2, "a.nif") with { FlamesOff = true },
            Placement(3, "a.nif") with { IsCombinedArt = true });
        var byKeys = keys.Create(maxKeys: 2);
        byKeys.Begin(Request(), keys.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Overflowed,
            byKeys.Advance(0, double.PositiveInfinity, World));
        Assert.True(byKeys.Builder.Overflowed);

        var paths = new Harness();
        paths.AddCell("c0", Placement(1, "a.nif"), Placement(2, "b.nif"), Placement(3, "c.nif"));
        var byPaths = paths.Create(maxKeys: 2);
        byPaths.Begin(Request(), paths.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Overflowed,
            byPaths.Advance(0, double.PositiveInfinity, World));
    }

    [Fact]
    public void CellWhoseIndexDidNotExistCountsAsABake()
    {
        var harness = new Harness();
        harness.AddCell("baked", Placement(1, "a.nif"));
        harness.AddCell("new", Placement(2, "b.nif"));
        harness.NewCells.Add("new");
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(0, gatherer.SliceCellBakes);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, gatherer.Advance(0, 0, World));
        Assert.Equal(1, gatherer.SliceCellBakes);
    }

    /// <summary>
    ///     Discriminator (c), C.10: a.nif is keyed K1 in the first slice and its asset changes before publication,
    ///     so admission computes K2. K2 is no member (its nearest distance is infinite), so before the fix the
    ///     covered victim search prefers it over an unprotected resident (both infinite, ordinal tie-break:
    ///     "meshes..." sorts before "unprotected"). After it, K2 is a changed identity, protected, and a refresh is
    ///     asked for once. FB-1: a second census that still stages K1 keeps K2 protected and the refresh queued; a
    ///     third, gathered after the change, holds K2 and clears it. On a later stand-in a newly requested K3 stays
    ///     protected too.
    /// </summary>
    [Fact]
    public void AssetChangedAfterAnEarlySliceIsProtectedAsAChangedIdentity()
    {
        var k1 = "meshes\\a.nif" + AssetCacheIdentity.Marker + new string('1', 64);
        var k2 = "meshes\\a.nif" + AssetCacheIdentity.Marker + new string('2', 64);
        var k3 = "meshes\\d.nif" + AssetCacheIdentity.Marker + new string('3', 64);
        var harness = new Harness { SourceKeyOf = path => path == "a.nif" ? k1 : "source:" + path };
        harness.AddCell("c1", Placement(1, "a.nif"));
        harness.AddCell("c2", Placement(2, "b.nif"));
        harness.AddCell("c3", Placement(3, "c.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, gatherer.Advance(0, 0, World));
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, gatherer.Advance(0, 0, World));
        var demand = new ReferenceMeshDemand12();
        demand.Publish(gatherer.Builder, static _ => false);
        demand.SetCoverage(true);
        Assert.True(demand.Contains(k1));

        demand.NoteRequest(k2); // admission, after the asset changed

        Assert.False(demand.Contains(k2));
        Assert.Equal(float.PositiveInfinity, demand.NearestDistanceSquared(k2));
        Assert.True(demand.IsChangedIdentity(k2));
        Assert.True(demand.TakeChangedIdentityDetected());
        Assert.False(demand.TakeChangedIdentityDetected());
        using var lru = new LruCache<string, bool>("changed-identity-test", ResourceCategory.CpuCache);
        lru.Set(k2, true);
        lru.Set("unprotected", true);
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.Equal("unprotected", policy.FindInactiveVictim(lru, demand, static _ => true));

        // FB-1: a second census that still stages K1 (its gather began before the change) keeps K2 protected,
        // not the victim, and the refresh queued. Clearing every changed identity at publication fails here.
        Republish(gatherer, harness, demand);
        Assert.True(demand.Contains(k1));
        Assert.True(demand.IsChangedIdentity(k2));
        Assert.True(demand.TakeChangedIdentityDetected());
        Assert.Equal("unprotected", policy.FindInactiveVictim(lru, demand, static _ => true));

        // A census gathered after the change stages K2: it is a member now, and the changed identity clears.
        harness.SourceKeyOf = path => path == "a.nif" ? k2 : "source:" + path;
        Republish(gatherer, harness, demand);
        Assert.True(demand.Contains(k2));
        Assert.False(demand.IsChangedIdentity(k2));
        Assert.Equal(0, demand.ChangedIdentityCount);
        Assert.False(demand.TakeChangedIdentityDetected());

        demand.SetCoverage(false);
        demand.NoteRequest(k3);
        Assert.True(demand.IsStandInProtected(k3));
        Assert.True(demand.IsStandInProtected(k2));
    }

    /// <summary>
    ///     FB-8: after the renderer's publish-time Clear the builder is already clear and keeps its lists (C2);
    ///     ReleaseStorage still drops them. Three placements of one key leave a list of capacity 4, which Clear
    ///     keeps (4 is not above 2 x 3); before the fix ReleaseStorage left those 4 in place.
    /// </summary>
    [Fact]
    public void ReleaseStorageDropsTheListsOfAnAlreadyClearBuilder()
    {
        var harness = new Harness();
        harness.AddCell("c0", Placement(1, "a.nif"), Placement(2, "a.nif"), Placement(3, "a.nif"));
        var gatherer = harness.Create();
        gatherer.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete,
            gatherer.Advance(0, double.PositiveInfinity, World));
        gatherer.Builder.Clear();
        Assert.Equal(4, gatherer.Builder.RetainedCapacity);

        gatherer.ReleaseStorage();

        Assert.Equal(0, gatherer.Builder.RetainedCapacity);
        Assert.Equal(0, gatherer.StagedEntryCount);
        Assert.Equal(CensusPhase.Idle, gatherer.Phase);
    }

    private static ReferenceMemoryCensusRequest12 Request() =>
        new(Vector2.Zero, 16 * 4_096f, 4 * 4_096f, default, World, 0);

    /// <summary>Gathers the harness's cells again in one slice and publishes them as a covering census.</summary>
    private static void Republish(ReferenceMemoryCensusGatherer12<string> gatherer, Harness harness,
        ReferenceMeshDemand12 demand)
    {
        gatherer.Begin(Request(), harness.CellNames);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete,
            gatherer.Advance(0, double.PositiveInfinity, World));
        demand.Publish(gatherer.Builder, static _ => false);
        demand.SetCoverage(true);
    }

    private static RenderableReference Placement(uint formId, string modelPath, string? splineKey = null) =>
        new(
            formId,
            Matrix4x4.CreateTranslation(formId, 0f, 0f),
            modelPath,
            new Vector3(formId, 0f, 0f),
            1f,
            formId,
            false,
            false,
            false,
            PlacedObjectCategory.Static,
            BendableSplineMesh: splineKey is null ? null : Spline(splineKey));

    private static BendableSplineRenderMesh Spline(string cacheKey) => new(
        cacheKey,
        Array.Empty<GpuMeshUploader.GpuVertex>(),
        Array.Empty<ushort>(),
        null,
        null,
        null,
        Vector3.Zero,
        1f,
        1,
        1,
        1f,
        false,
        0f,
        0f);

    /// <summary>Synthetic cells, a filter by form id and a counting source-key function with a re-entry hook.</summary>
    private sealed class Harness
    {
        private readonly Dictionary<string, RenderableReference[]> _cells = new(StringComparer.Ordinal);

        internal List<string> CellNames { get; } = [];
        internal HashSet<string> NewCells { get; } = new(StringComparer.Ordinal);
        internal List<string?> FilteredPaths { get; } = [];
        internal List<string?> SourceKeyPaths { get; } = [];
        internal uint ExcludedFormId { get; init; }
        internal int QueryCalls { get; private set; }
        internal int SourceKeyCalls { get; private set; }
        internal Action? OnSourceKey { get; set; }
        internal Func<string, string>? SourceKeyOf { get; set; }

        internal void AddCell(string name, params RenderableReference[] placements)
        {
            CellNames.Add(name);
            _cells.Add(name, placements);
        }

        internal ReferenceMemoryCensusGatherer12<string> Create(
            int maxPlacements = 1_000,
            int maxKeys = 1_000) =>
            new(Query, Filter, SourceKey, Identity, static () => 0L, maxPlacements, maxKeys);

        private bool Query(string cell, ReferenceMemoryCensusRequest12 _, List<RenderableReference> destination)
        {
            QueryCalls++;
            destination.AddRange(_cells[cell]);
            return !NewCells.Contains(cell);
        }

        private bool Filter(in RenderableReference reference, in ReferenceMemoryCensusRequest12 _)
        {
            FilteredPaths.Add(reference.ModelPath);
            return reference.FormId != ExcludedFormId;
        }

        private string SourceKey(string modelPath)
        {
            SourceKeyCalls++;
            SourceKeyPaths.Add(modelPath);
            OnSourceKey?.Invoke();
            return SourceKeyOf?.Invoke(modelPath) ?? "source:" + modelPath;
        }

        private static ReferenceMeshDemandIdentity12 Identity(string sourceKey,
            AlternateTextureSet? alternateTextures, bool flamesOff, Vector3? combinedOrigin) =>
            new(sourceKey, alternateTextures is not null, alternateTextures?.VariantKey, flamesOff, combinedOrigin);
    }
}
