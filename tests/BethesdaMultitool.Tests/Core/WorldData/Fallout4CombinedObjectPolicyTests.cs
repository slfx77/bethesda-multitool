using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The Fallout 4 combined-object bake (design FO4-PRECOMBINE R6, R6b, R8; tests 27 to 32 and 35 to 38). Every test
///     supplies a fake <see cref="ICombinedArtSource" /> (a set of model paths and a flag for the geometry files), so the
///     art gate is an input of each case. Every reference's OBND is (-60, -80, 0) to (60, 80, 0) with no rotation and
///     scale 1, so <see cref="RenderableReference.TryBuild" /> gives a sphere of radius exactly 100 about the
///     reference's position (|(60, 80, 0)| = 100, above the 64 floor), and every box below is exact in float. In the
///     Logger collection for <see cref="Log_EachLineOncePerArtSource" /> (the logger's level is process-wide).
/// </summary>
[Collection("Logger")]
public sealed class Fallout4CombinedObjectPolicyTests
{
    private const uint CellFormId = 0x0000E095;
    private const uint KeyA = 0x8000ABCD;
    private const uint KeyB = 0x4000BEEF;
    private const float CellSize = 4096f;
    private const string ReferenceModel = @"architecture\commercial\Building01.nif";

    private static readonly ObjectBounds Box = new() { X1 = -60, Y1 = -80, Z1 = 0, X2 = 60, Y2 = 80, Z2 = 0 };

    // ---- test 27 / 28 / 35: one cell, seven references ----

    private const uint StatRef = 0x0001B001;
    private const uint ScolRef = 0x0001B002;
    private const uint ActorRef = 0x0001B003;
    private const uint WeaponRef = 0x0001B004;
    private const uint CarryableLightRef = 0x0001B005;
    private const uint FixedLightRef = 0x0001B006;
    private const uint UnlistedStatRef = 0x0001B007;

    [Fact]
    public void Hide_ListedStaticsOnly()
    {
        var (cell, records) = ExemptionCell();
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);
        var counters = new CombinedArtCounters();
        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, itemBases, CompleteArt(cell), counters);
        Assert.NotNull(bake);

        var hidden = cell.PlacedObjects.Where(bake.Hides).Select(p => p.FormId).Order().ToArray();

        // R6: the STAT, the SCOL and the fixed LIGH. The ACHR (an actor), the WEAP-base reference and the carryable
        // LIGH (item bases) and the unlisted STAT keep their own 3D.
        Assert.Equal([StatRef, ScolRef, FixedLightRef], hidden);
        // Near miss: "hide every listed reference" hides three more.
        var listed = cell.PlacedObjects.Where(p => cell.CombinedReferenceFormIds!.Contains(p.FormId)).ToArray();
        Assert.Equal(6, listed.Length);
        Assert.Equal(3, listed.Length - hidden.Length);

        // The same through the bake: the three leave the list and the key's renderable joins it (the ACHR is in no list:
        // no actor catalog resolves it).
        var cache = Fallout4Cache(itemBases);
        cache.SetCombinedArt(CompleteArt(cell));
        var list = cache.GetPlacementList(cell);
        Assert.Equal([WeaponRef, CarryableLightRef, UnlistedStatRef],
            list.Where(r => !r.IsCombinedArt).Select(r => r.FormId).Order().ToArray());
        Assert.Single(list, r => r.IsCombinedArt);
    }

    [Fact]
    public void Hide_OffWhenTheSettingIsOff()
    {
        var (cell, records) = ExemptionCell();
        var art = CompleteArt(cell);
        var cache = Fallout4Cache(Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records));
        cache.UseCombinedObjects = false;
        cache.SetCombinedArt(art);

        var list = cache.GetPlacementList(cell);

        // Every REFR with a model draws (the ACHR needs an actor catalog, which a Fallout 4 load has none of), and
        // nothing is added. The bake never asked the policy: no probe, no counter.
        Assert.Equal([StatRef, ScolRef, WeaponRef, CarryableLightRef, FixedLightRef, UnlistedStatRef],
            list.Select(r => r.FormId).Order().ToArray());
        Assert.DoesNotContain(list, r => r.IsCombinedArt);
        Assert.Empty(art.Probes);
        AssertCounters(cache.CombinedArtCounters, 0, 0, 0, 0, 0);
        // Near miss: with the setting on the same cell hides three (test 27).
        Assert.Equal(6 - 3 + 1, BakeWithArt(cell, records, CompleteArt(cell)).Length);
    }

    [Fact]
    public void Gate_NoArtSourceKeepsEveryReference()
    {
        var (cell, records) = ExemptionCell();
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);
        var off = Fallout4Cache(itemBases);
        off.UseCombinedObjects = false;
        var perReference = off.GetPlacementList(cell);

        // No art source published (no reference pipeline).
        var noSource = Fallout4Cache(itemBases);
        Assert.Equal(perReference, noSource.GetPlacementList(cell));
        Assert.Equal(1, noSource.CombinedArtCounters.CellsWithoutArtSource);

        // An art source whose mounted mesh sources hold no '* - Geometry.csg': no key is even probed.
        var noGeometry = Fallout4Cache(itemBases);
        var withoutCsg = new FakeArtSource(false, PathsOf(cell));
        noGeometry.SetCombinedArt(withoutCsg);
        Assert.Equal(perReference, noGeometry.GetPlacementList(cell));
        Assert.Equal(1, noGeometry.CombinedArtCounters.CellsWithoutArtSource);
        Assert.Empty(withoutCsg.Probes);

        // Both lists are the per-reference list: the same entries, no precombined renderable. Near miss: revision 3's
        // rule (hide whatever the art source says) would leave the STAT, SCOL and fixed LIGH out of both and add
        // nothing, so the cell's buildings would be gone.
        Assert.Contains(perReference, r => r.FormId == StatRef);
        Assert.DoesNotContain(perReference, r => r.IsCombinedArt);

        // The complete source hides the three and adds the key's renderable.
        var complete = BakeWithArt(cell, records, CompleteArt(cell));
        Assert.Equal(perReference.Length - 3 + 1, complete.Length);
        Assert.DoesNotContain(complete, r => r.FormId is StatRef or ScolRef or FixedLightRef);
        Assert.Single(complete, r => r.IsCombinedArt);
    }

    // ---- FO4-HIDE-ABSENT tests 1 to 5: absent and unmounted merged models ----

    private const uint GateR1 = 0x0001E001;
    private const uint GateR2 = 0x0001E002;
    private const uint GateR3 = 0x0001E003;
    private const uint GateUnlistedKey = 0x80009999;

    private static readonly string KeyAPath = PrecombinedMeshPath.For(CellFormId, KeyA, PrecombinedMeshPath.BaseMaster);
    private static readonly string KeyBPath = PrecombinedMeshPath.For(CellFormId, KeyB, PrecombinedMeshPath.BaseMaster);

    /// <summary>
    ///     Test 1: KeyA's model is mounted and KeyB's exists nowhere. As in the engine (an absent _OC.NIF draws nothing,
    ///     X2 to X4) every listed reference hides: r1 under the drawn key, r2 under the absent key, r3 under a key the
    ///     list lacks; only KeyA's merged model is added. Near misses: the old R6b kept r2 (referencesKeptPerReference 1,
    ///     referencesHiddenWithoutArt 1); "hide only references whose own key is drawn" keeps r2 and r3.
    /// </summary>
    [Fact]
    public void Gate_AnAbsentKeyHidesItsReferences()
    {
        var cell = GateCell();
        var art = new FakeArtSource(true, KeyAPath);
        var counters = new CombinedArtCounters();

        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, null, art, counters);

        Assert.NotNull(bake);
        Assert.True(bake.Hides(cell.PlacedObjects[0])); // r1: its key is drawn
        Assert.True(bake.Hides(cell.PlacedObjects[1])); // r2: its key is listed and absent
        Assert.True(bake.Hides(cell.PlacedObjects[2])); // r3: its key is not in the list
        var renderables = new List<RenderableReference>();
        bake.AppendRenderables(CellSize, renderables);
        Assert.Equal(KeyAPath, Assert.Single(renderables).ModelPath);
        AssertCounters(counters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 0, keysWithoutModel: 1,
            referencesKeptPerReference: 0, referencesHiddenWithoutArt: 2);
        AssertGuardCounters(counters, keysInUnmountedSource: 0, cellsKeptForUnmountedArt: 0);
        // Guard 2 is asked only for the key that missed the mounted sources, once.
        Assert.Equal([KeyBPath], art.UnmountedProbes);
        Assert.Equal([KeyAPath, KeyBPath], art.Probes);
        Assert.Contains(GateR2, cell.CombinedReferenceFormIds!);
        Assert.DoesNotContain(GateUnlistedKey, cell.CombinedMeshKeys!);
    }

    /// <summary>
    ///     Test 2: KeyB's model is in a source BMT did not mount (guard 2): r2 keeps its own 3D, r1 and r3 hide as in
    ///     test 1. Near miss: the reviewed folder guard (G1) passes the folder test here (KeyA's model is mounted in the
    ///     same folder) and hides r2 with nothing drawn for it.
    /// </summary>
    [Fact]
    public void Gate_AnUnmountedKeyKeepsItsReferences()
    {
        var cell = GateCell();
        var art = new FakeArtSource(true, KeyAPath) { Unmounted = { KeyBPath } };
        var counters = new CombinedArtCounters();

        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, null, art, counters);

        Assert.NotNull(bake);
        Assert.True(bake.Hides(cell.PlacedObjects[0]));  // r1: its key is drawn
        Assert.False(bake.Hides(cell.PlacedObjects[1])); // r2: its key is in an unmounted source
        Assert.True(bake.Hides(cell.PlacedObjects[2]));  // r3: its key is not in the list
        var renderables = new List<RenderableReference>();
        bake.AppendRenderables(CellSize, renderables);
        Assert.Equal(KeyAPath, Assert.Single(renderables).ModelPath);
        AssertCounters(counters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 0, keysWithoutModel: 1,
            referencesKeptPerReference: 1, referencesHiddenWithoutArt: 1);
        AssertGuardCounters(counters, keysInUnmountedSource: 1, cellsKeptForUnmountedArt: 0);
        Assert.Equal([KeyBPath], art.UnmountedProbes);
    }

    /// <summary>
    ///     Test 3: neither model exists anywhere (the 18 cells of the FO4-HIDE-ABSENT recount). The cell still gets a
    ///     bake: its three references hide and nothing is drawn for them; the framing still sees their three centers.
    ///     With Merged models off the same cell draws all three and the policy is never asked. Near miss: the old R6b
    ///     returned null here and the list held the three references.
    /// </summary>
    [Fact]
    public void Gate_NoModelAnywhereHidesTheCell()
    {
        var cell = GateCell();
        var art = new FakeArtSource(true);
        var counters = new CombinedArtCounters();

        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, null, art, counters);

        Assert.NotNull(bake);
        Assert.Empty(bake.DrawnModelPaths);
        foreach (var placement in cell.PlacedObjects)
        {
            Assert.True(bake.Hides(placement));
        }

        var renderables = new List<RenderableReference>();
        bake.AppendRenderables(CellSize, renderables);
        Assert.Empty(renderables);
        AssertCounters(counters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 1, keysWithoutModel: 2,
            referencesKeptPerReference: 0, referencesHiddenWithoutArt: 3);
        AssertGuardCounters(counters, keysInUnmountedSource: 0, cellsKeptForUnmountedArt: 0);
        Assert.Equal([KeyAPath, KeyBPath], art.UnmountedProbes);

        // Through a cache with the art published: no reference and no merged model in the list; the framing keeps
        // the three hidden centers.
        var cache = Fallout4Cache(null);
        cache.SetCombinedArt(new FakeArtSource(true));
        var list = cache.GetPlacementList(cell);
        Assert.Empty(list);
        Assert.DoesNotContain(list, r => r.FormId is GateR1 or GateR2 or GateR3);
        Assert.DoesNotContain(list, r => r.IsCombinedArt);
        var centers = new List<Vector3>();
        cache.CollectFramingCenters(cell, centers);
        Assert.Equal([new Vector3(0, 0, 0), new Vector3(500, 0, 0), new Vector3(1000, 0, 0)], SortCenters(centers));

        // Merged models off on the same cell: three references, no probe, no counter.
        var off = Fallout4Cache(null);
        off.UseCombinedObjects = false;
        var offArt = new FakeArtSource(true);
        off.SetCombinedArt(offArt);
        var offList = off.GetPlacementList(cell);
        Assert.Equal([GateR1, GateR2, GateR3], offList.Select(r => r.FormId).Order().ToArray());
        Assert.Empty(offArt.Probes);
        Assert.Empty(offArt.UnmountedProbes);
        AssertCounters(off.CombinedArtCounters, 0, 0, 0, 0, 0);
        AssertGuardCounters(off.CombinedArtCounters, 0, 0);
    }

    /// <summary>
    ///     Test 4: (a) no key is drawn and KeyA's model is in an unmounted source, while another cell's model is mounted
    ///     in the same folder: the cell bakes per reference entirely (guard 2). Near miss: the folder guard (G1) passes
    ///     its folder test here and hides all three. (b) a cell DLCCoast.esm defines, whose only key exists nowhere:
    ///     its reference hides. Near miss: G1 keeps it (no model is mounted in PreCombined\DLCCoast.esm), which the
    ///     game does not.
    /// </summary>
    [Fact]
    public void Gate_UnmountedArtKeepsTheCell()
    {
        // (a)
        var cell = GateCell();
        var otherCellPath = PrecombinedMeshPath.For(0x0000E096, KeyA, PrecombinedMeshPath.BaseMaster);
        Assert.Equal(Path.GetDirectoryName(KeyAPath), Path.GetDirectoryName(otherCellPath));
        var counters = new CombinedArtCounters();

        Assert.Null(Fallout4CombinedObjectPolicy.BeginCell(cell, null, UnmountedArt(), counters));
        AssertCounters(counters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 0, keysWithoutModel: 2,
            referencesKeptPerReference: 0, referencesHiddenWithoutArt: 0);
        AssertGuardCounters(counters, keysInUnmountedSource: 1, cellsKeptForUnmountedArt: 1);
        // Review S2: the cell is kept whole, so its absent KeyB did not claim the Info line ("its listed references are
        // hidden"), while the unmounted KeyA claimed the Warn line. Near miss: claiming Info before the guard 2 return
        // leaves the Info flag taken here.
        Assert.False(counters.TryClaimUnmountedLog());
        Assert.True(counters.TryClaimUnresolvedKeyLog());

        var cache = Fallout4Cache(null);
        cache.SetCombinedArt(UnmountedArt());
        var list = cache.GetPlacementList(cell);
        Assert.Equal(PerReferenceList(cell), list);
        Assert.Equal(3, list.Length);
        Assert.DoesNotContain(list, r => r.IsCombinedArt);

        // (b)
        const uint dlcCellId = 0x01000801, dlcRef = 0x01000A01;
        var dlcCell = new CellRecord
        {
            FormId = dlcCellId,
            Flags = 0x01,
            PlacedObjects = [Refr(dlcRef, 10, 20, 30)],
            CombinedMeshKeys = [0],
            CombinedReferenceFormIds = [dlcRef],
            CombinedReferenceMeshKeys = [0],
            CombinedObjectDefiningPlugin = "DLCCoast.esm"
        };
        var dlcArt = new FakeArtSource(true);
        var dlcCounters = new CombinedArtCounters();

        var dlcBake = Fallout4CombinedObjectPolicy.BeginCell(dlcCell, null, dlcArt, dlcCounters);

        Assert.NotNull(dlcBake);
        Assert.True(dlcBake.Hides(dlcCell.PlacedObjects[0]));
        AssertCounters(dlcCounters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 1, keysWithoutModel: 1,
            referencesKeptPerReference: 0, referencesHiddenWithoutArt: 1);
        AssertGuardCounters(dlcCounters, keysInUnmountedSource: 0, cellsKeptForUnmountedArt: 0);
        Assert.StartsWith(@"PreCombined\DLCCoast.esm\", Assert.Single(dlcArt.Probes), StringComparison.Ordinal);

        FakeArtSource UnmountedArt()
        {
            return new FakeArtSource(true, otherCellPath) { Unmounted = { KeyAPath } };
        }
    }

    /// <summary>
    ///     Test 5: test 27's cell with its only key absent everywhere. The R6 exemptions still hold: the actor, the WEAP
    ///     reference and the carryable LIGH keep their own 3D, and the unlisted STAT draws; the STAT, SCOL and fixed LIGH
    ///     hide with nothing drawn for them. Near miss: "hide every listed reference" also hides WeaponRef and
    ///     CarryableLightRef.
    /// </summary>
    [Fact]
    public void Gate_AbsentCellKeepsActorsAndItems()
    {
        var (cell, records) = ExemptionCell();
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);
        var counters = new CombinedArtCounters();

        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, itemBases, new FakeArtSource(true), counters);

        Assert.NotNull(bake);
        var hidden = cell.PlacedObjects.Where(bake.Hides).Select(p => p.FormId).Order().ToArray();
        Assert.Equal([StatRef, ScolRef, FixedLightRef], hidden);
        AssertCounters(counters, cellsWithoutArtSource: 0, cellsWithoutDrawnKey: 1, keysWithoutModel: 1,
            referencesKeptPerReference: 0, referencesHiddenWithoutArt: 3);

        var cache = Fallout4Cache(itemBases);
        cache.SetCombinedArt(new FakeArtSource(true));
        var list = cache.GetPlacementList(cell);
        Assert.Equal([WeaponRef, CarryableLightRef, UnlistedStatRef],
            list.Where(r => !r.IsCombinedArt).Select(r => r.FormId).Order().ToArray());
        Assert.DoesNotContain(list, r => r.IsCombinedArt);
        AssertCounters(cache.CombinedArtCounters, 0, 1, 1, 0, 3);
    }

    /// <summary>
    ///     Contract (6), review S3: the two log lines through the logger's per-flow test writer, their levels and wording,
    ///     each once per art source, and the reset of both flags. Test 4 (a)'s cell (KeyA unmounted, KeyB absent, no key
    ///     drawn) writes the Warn line for KeyA and no Info line (guard 2 keeps the cell, review S2); a second bake of it
    ///     writes nothing. Test 1's cell (KeyA drawn, KeyB absent) then writes the Info line for KeyB; a second bake writes
    ///     nothing. After <see cref="CombinedArtCounters.Reset" /> both lines come once more. Near misses: swapped levels
    ///     (the [INF] and [WRN] prefixes change places); a flag Reset leaves set (no third or fourth line); one flag shared
    ///     by both lines (no Info line after the Warn); the Info line claimed before the guard 2 return (an [INF] line
    ///     after the first bake). In the Logger collection because the logger's level and prefixes are process-wide.
    /// </summary>
    [Fact]
    public void Log_EachLineOncePerArtSource()
    {
        var warn = $"[WRN] {KeyAPath} is in an unmounted source, or source checks could not prove it absent; " +
                   "Fallout 4 references of such merged models draw one by one " +
                   "(first of this source; see the counters)";
        var info = $"[INF] {KeyBPath} does not exist in the mounted mesh sources or the Data folder; as in the game, its " +
                   "listed references are hidden and nothing is drawn for it (first of this source; see the counters)";
        var otherCellPath = PrecombinedMeshPath.For(0x0000E096, KeyA, PrecombinedMeshPath.BaseMaster);
        var cell = GateCell();
        var counters = new CombinedArtCounters();
        Logger.Instance.Reset();
        using var output = new StringWriter();
        Logger.SetOutput(output);
        try
        {
            Assert.Null(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Unmounted(), counters));
            Assert.Equal([warn], Lines());
            Assert.Null(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Unmounted(), counters));
            Assert.Equal([warn], Lines());

            Assert.NotNull(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Drawn(), counters));
            Assert.Equal([warn, info], Lines());
            Assert.NotNull(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Drawn(), counters));
            Assert.Equal([warn, info], Lines());

            counters.Reset();
            Assert.NotNull(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Drawn(), counters));
            Assert.Null(Fallout4CombinedObjectPolicy.BeginCell(cell, null, Unmounted(), counters));
            Assert.Equal([warn, info, info, warn], Lines());

            // The flags themselves: taken now, free once after a reset.
            Assert.False(counters.TryClaimUnmountedLog());
            Assert.False(counters.TryClaimUnresolvedKeyLog());
            counters.Reset();
            Assert.True(counters.TryClaimUnmountedLog());
            Assert.False(counters.TryClaimUnmountedLog());
            Assert.True(counters.TryClaimUnresolvedKeyLog());
            Assert.False(counters.TryClaimUnresolvedKeyLog());
        }
        finally
        {
            Logger.Instance.Reset();
        }

        string[] Lines()
        {
            return output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }

        FakeArtSource Unmounted()
        {
            return new FakeArtSource(true, otherCellPath) { Unmounted = { KeyAPath } };
        }

        FakeArtSource Drawn()
        {
            return new FakeArtSource(true, KeyAPath);
        }
    }

    // ---- test 29 ----

    [Fact]
    public void ItemBases_ComeFromGenericRecords()
    {
        // A Fallout 4 load is schema-primary: its bases are GenericEsmRecord entries and its typed item lists are empty.
        var records = new RecordCollection
        {
            GenericRecords =
            [
                new GenericEsmRecord { FormId = 0x00010004, RecordType = "WEAP" },
                new GenericEsmRecord { FormId = 0x00010008, RecordType = "MISC" },
                new GenericEsmRecord { FormId = 0x00010001, RecordType = "STAT" },
                new GenericEsmRecord { FormId = 0x00010009, RecordType = "LVLN" }
            ],
            Lights =
            [
                new LightRecord { FormId = 0x00010005, Flags = 0x2 },
                new LightRecord { FormId = 0x00010006, Flags = 0x1 }
            ]
        };

        var bases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        Assert.Equal([0x00010004u, 0x00010005u, 0x00010008u], bases.Order().ToArray());
        // Near miss: an index over the typed lists alone is empty for this collection.
        Assert.Empty(records.Weapons);
        Assert.Empty(records.MiscItems);

        // Where a game populates the typed lists, they count too.
        var typed = new RecordCollection { Weapons = [new WeaponRecord { FormId = 0x00020001 }] };
        Assert.Equal([0x00020001u], Fallout4CombinedObjectPolicy.BuildItemBaseIndex(typed).ToArray());
    }

    // ---- test 30 ----

    [Fact]
    public void Renderables_OnePerMeshKeyAtAMeshOrigin()
    {
        const uint r1 = 0x0001A001, r2 = 0x0001A002, r3 = 0x0001A003;
        // Key 0 names r1, KeyA r2 and r3; KeyB names no reference.
        var cell = Cell([0, KeyA, KeyB], [(r1, 0), (r2, KeyA), (r3, KeyA)],
            Refr(r1, 100, 200, 50), Refr(r2, 1000, 0, 0), Refr(r3, 1400.5f, 300, 10));
        var counters = new CombinedArtCounters();
        var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, null, CompleteArt(cell), counters);
        Assert.NotNull(bake);
        foreach (var placement in cell.PlacedObjects)
        {
            Assert.True(bake.Hides(placement));
            var bounds = RenderableReference.TryBuild(placement, game: BethesdaGame.Fallout4)!.Value;
            Assert.Equal(new Vector3(placement.X, placement.Y, placement.Z), bounds.BoundsCenter);
            Assert.Equal(100f, bounds.BoundsRadius);
            bake.AddHiddenBounds(placement.FormId, bounds.BoundsCenter, bounds.BoundsRadius);
        }

        var renderables = new List<RenderableReference>();
        bake.AppendRenderables(CellSize, renderables);

        Assert.Equal(3, renderables.Count);
        // Key 0: r1's box [0, 200] x [100, 300] x [-50, 150].
        AssertRenderable(renderables[0], @"PreCombined\0000E095_00000000_OC.NIF", new Vector3(100, 200, 50),
            174.20508f);
        // KeyA: r2 and r3, box [900, 1500.5] x [-100, 400] x [-100, 110]: center (1200.25, 150, 5), rounded.
        AssertRenderable(renderables[1], @"PreCombined\0000E095_8000ABCD_OC.NIF", new Vector3(1200, 150, 5),
            405.56775f);
        // KeyB names no reference: the union over every hidden reference, [0, 1500.5] x [-100, 400] x [-100, 150].
        AssertRenderable(renderables[2], @"PreCombined\0000E095_4000BEEF_OC.NIF", new Vector3(750, 150, 25),
            801.6248f);
        // Near misses: an identity world matrix (revision 2) has translation zero; masking the key's flag bits names
        // 0000E095_0000ABCD, another file.
        Assert.All(renderables, r => Assert.NotEqual(Vector3.Zero, r.WorldMatrix.Translation));
        Assert.DoesNotContain(renderables, r => r.ModelPath.Contains("_0000ABCD_", StringComparison.Ordinal));
        AssertCounters(counters, 0, 0, 0, 0, 0);
    }

    // ---- test 31 ----

    [Fact]
    public void MeshPath_FollowsTheDefiningPlugin()
    {
        string[] dlcMasters = ["Fallout4.esm"];
        const uint dlcCellId = 0x01000801, dlcRef = 0x01000A01, commonwealthCellId = 0x0000FEC0;

        // The parse captures the defining plugin from the file's masters and its own name (R7, slice S1).
        var dlcCell = new CellRecord
        {
            FormId = dlcCellId,
            Flags = 0x01,
            PlacedObjects = [Refr(dlcRef, 10, 20, 30)],
            CombinedMeshKeys = [0],
            CombinedReferenceFormIds = [dlcRef],
            CombinedReferenceMeshKeys = [0],
            CombinedObjectDefiningPlugin = PrecombinedMeshPath.DefiningPlugin(dlcCellId, dlcMasters, "DLCCoast.esm")
        };
        var overrideCell = new CellRecord
        {
            FormId = commonwealthCellId,
            GridX = 3,
            GridY = 5,
            CombinedMeshKeys = [0],
            CombinedReferenceFormIds = [0x0001A001],
            CombinedReferenceMeshKeys = [0],
            CombinedObjectDefiningPlugin =
                PrecombinedMeshPath.DefiningPlugin(commonwealthCellId, dlcMasters, "DLCCoast.esm")
        };
        var rebased = Assert.Single(CreateMapper()
            .Namespaced(new RecordCollection { Cells = [dlcCell] }, "DLCCoast.esm").Cells);
        Assert.Equal(0x05000801u, rebased.FormId);

        Assert.Equal(@"PreCombined\DLCCoast.esm\00000801_00000000_OC.NIF", ProbedPath(dlcCell));
        Assert.Equal(@"PreCombined\0000FEC0_00000000_OC.NIF", ProbedPath(overrideCell));
        Assert.Equal(@"PreCombined\DLCCoast.esm\00000801_00000000_OC.NIF", ProbedPath(rebased));
        // Near misses: the unmasked FormID names 01000801 or 05000801; a name re-derived at bake time from the merged
        // collection (no DLC file name) names the root folder, another file.
        Assert.DoesNotContain("01000801", ProbedPath(dlcCell), StringComparison.Ordinal);
        Assert.DoesNotContain("05000801", ProbedPath(rebased), StringComparison.Ordinal);
        Assert.NotEqual(PrecombinedMeshPath.For(rebased.FormId, 0, null), ProbedPath(rebased));

        static string ProbedPath(CellRecord cell)
        {
            var art = new FakeArtSource(true, PathsOf(cell));
            var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, null, art, new CombinedArtCounters());
            Assert.NotNull(bake);
            var renderables = new List<RenderableReference>();
            bake.AppendRenderables(CellSize, renderables);
            var probed = Assert.Single(art.Probes);
            Assert.Equal(probed, Assert.Single(renderables).ModelPath);
            return probed;
        }
    }

    // ---- test 32 / 37 / 38: one cell, seven records ----

    private const uint ListedA = 0x0001C001;
    private const uint ListedB = 0x0001C002;
    private const uint ListedC = 0x0001C003;
    private const uint ListedWithoutModel = 0x0001C004;
    private const uint UnlistedOne = 0x0001C005;
    private const uint UnlistedTwo = 0x0001C006;
    private const uint UnlistedActor = 0x0001C007;

    [Fact]
    public void Bake_HidesAndAdds()
    {
        // The bake's inputs: Game Fallout4, no actor catalog, no grass indexes, a complete fake art source.
        var cell = BakeCell();
        var before = PerReferenceList(cell);
        var after = BakeWithArt(cell, null, CompleteArt(cell));

        // "Before" is the cache's own bake with the setting off: five entries. The model-less REFR and the ACHR are in
        // no list (TryBuild returns null without a model path; no catalog resolves the ACHR).
        Assert.Equal([ListedA, ListedB, ListedC, UnlistedOne, UnlistedTwo],
            before.Select(r => r.FormId).Order().ToArray());
        // "After": none of the listed FormIds, the two unlisted entries unchanged, and two precombined renderables.
        Assert.DoesNotContain(after, r => r.FormId is ListedA or ListedB or ListedC or ListedWithoutModel);
        foreach (var unlisted in before.Where(r => r.FormId is UnlistedOne or UnlistedTwo))
        {
            var kept = Assert.Single(after, r => r.FormId == unlisted.FormId);
            Assert.Equal(unlisted.MeshId, kept.MeshId);
            Assert.Equal(unlisted.WorldMatrix, kept.WorldMatrix);
            Assert.False(kept.IsCombinedArt);
        }

        var combined = after.Where(r => r.IsCombinedArt).OrderBy(r => r.ModelPath, StringComparer.Ordinal).ToArray();
        Assert.Equal(2, combined.Length);
        Assert.All(combined, r => Assert.Equal(0u, r.FormId));
        // KeyB (0x4000BEEF) sorts before KeyA (0x8000ABCD) by path. KeyB names C alone at (-2000.25, 500, 20).
        Assert.Equal(new Vector3(-2000, 500, 20), combined[0].WorldMatrix.Translation);
        Assert.Equal(new Vector3(1200, 150, 5), combined[1].WorldMatrix.Translation);
        Assert.Equal(5 - 3 + 2, after.Length);
        // Near misses: a count taken from the records (7 - 4 + 2 = 5) is not the list's length; Game Fallout76 leaves
        // the list at the five "before" entries though the cell carries the arrays.
        Assert.NotEqual(7 - 4 + 2, after.Length);
        var fallout76 = new WorldRenderCache { Game = BethesdaGame.Fallout76 };
        fallout76.SetCombinedArt(CompleteArt(cell));
        Assert.Equal(before, fallout76.GetPlacementList(cell));
    }

    [Fact]
    public void ArtSourceChange_RebakesXcriCells()
    {
        var xcriCell = BakeCell();
        var plainCell = new CellRecord
        {
            FormId = 0x0000E096,
            GridX = 8,
            GridY = -4,
            PlacedObjects = [Refr(0x0001D001, 37000, -16000, 0), Refr(0x0001D002, 38000, -16000, 0)]
        };
        var cache = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        var entrySize = Unsafe.SizeOf<RenderableReference>();

        // Both baked with no art source: per reference.
        var firstXcri = cache.GetPlacementList(xcriCell);
        var firstPlain = cache.GetPlacementList(plainCell);
        Assert.Equal(5, firstXcri.Length);
        Assert.Equal(1, cache.CombinedArtCounters.CellsWithoutArtSource);
        var candidates = new List<RenderableReference>();
        Assert.Equal(5, cache.QueryPlacementCandidates(xcriCell, 0f, 0f, 1e7f, null, 0f, candidates));
        var firstIndexBytes = ReferencePlacementSpatialIndex.Build(firstXcri).EstimatedBytes;
        // Two lists, their two (empty) light lists and the XCRI cell's spatial index.
        AssertStats(cache, 5, (5 + 2) * entrySize + firstIndexBytes);

        var art = CompleteArt(xcriCell);
        cache.SetCombinedArt(art);

        // The XCRI cell's list, light-list entry and index are gone; the counters start again.
        AssertStats(cache, 2, 2 * entrySize);
        Assert.Equal(0, cache.CombinedArtCounters.CellsWithoutArtSource);
        Assert.Same(firstPlain, cache.GetPlacementList(plainCell));
        var secondXcri = cache.GetPlacementList(xcriCell);
        // Near miss: without the removal the stale per-reference array would be served here.
        Assert.NotSame(firstXcri, secondXcri);
        Assert.DoesNotContain(secondXcri, r => r.FormId is ListedA or ListedB or ListedC);
        Assert.Equal(2, secondXcri.Count(r => r.IsCombinedArt));
        // The rebake installed the list with the centers of the three hidden references that have bounds.
        AssertStats(cache, 4, (4 + 2) * entrySize + 3 * Unsafe.SizeOf<Vector3>());
        candidates.Clear();
        Assert.Equal(4, cache.QueryPlacementCandidates(xcriCell, 0f, 0f, 1e7f, null, 0f, candidates));
        Assert.Equal(2, candidates.Count(r => r.IsCombinedArt));
        var secondIndexBytes = ReferencePlacementSpatialIndex.Build(secondXcri).EstimatedBytes;
        AssertStats(cache, 5, (4 + 2) * entrySize + 3 * Unsafe.SizeOf<Vector3>() + secondIndexBytes);

        // The same instance again does nothing.
        cache.SetCombinedArt(art);
        Assert.Same(secondXcri, cache.GetPlacementList(xcriCell));
        AssertStats(cache, 5, (4 + 2) * entrySize + 3 * Unsafe.SizeOf<Vector3>() + secondIndexBytes);

        // Back to no art source: the per-reference list again.
        cache.SetCombinedArt(null);
        var thirdXcri = cache.GetPlacementList(xcriCell);
        Assert.Equal(firstXcri, thirdXcri);
        Assert.Same(firstPlain, cache.GetPlacementList(plainCell));
        Assert.Equal(1, cache.CombinedArtCounters.CellsWithoutArtSource);
        AssertStats(cache, 4, (5 + 2) * entrySize);
    }

    /// <summary>
    ///     The Performance card's Merged models switch (design PERF-SECTION step P1) on ONE cache, in the order the 3D
    ///     view's reload runs it: the old art source cleared, the property set, a new art source published. Off after on
    ///     gives test 27's cell every REFR on its own with no merged model and no key probed; on after off hides the
    ///     three again under the one merged model; the framing centers are the six per-reference centers throughout.
    ///     Near miss: a cache that keeps a cell's list when only the property changed serves the merged list with the
    ///     switch off (or the per-reference list after it is back on).
    /// </summary>
    [Fact]
    public void MergedModelsSwitch_RebakesOneCacheBothWays()
    {
        var (cell, records) = ExemptionCell();
        var cache = Fallout4Cache(Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records));
        var expectedCenters = SortCenters(PerReferenceList(cell).Select(r => r.BoundsCenter));
        Assert.Equal(6, expectedCenters.Length);

        cache.SetCombinedArt(CompleteArt(cell));
        AssertMerged(cache.GetPlacementList(cell));
        Assert.Equal(expectedCenters, SortCenters(FramingCenters(cache, cell)));

        cache.SetCombinedArt(null);
        cache.UseCombinedObjects = false;
        var offArt = CompleteArt(cell);
        cache.SetCombinedArt(offArt);
        var off = cache.GetPlacementList(cell);
        Assert.Equal([StatRef, ScolRef, WeaponRef, CarryableLightRef, FixedLightRef, UnlistedStatRef],
            off.Select(r => r.FormId).Order().ToArray());
        Assert.DoesNotContain(off, r => r.IsCombinedArt);
        Assert.Empty(offArt.Probes);
        Assert.Equal(expectedCenters, SortCenters(off.Select(r => r.BoundsCenter)));
        Assert.Equal(expectedCenters, SortCenters(FramingCenters(cache, cell)));

        cache.SetCombinedArt(null);
        cache.UseCombinedObjects = true;
        cache.SetCombinedArt(CompleteArt(cell));
        AssertMerged(cache.GetPlacementList(cell));
        Assert.Equal(expectedCenters, SortCenters(FramingCenters(cache, cell)));

        static void AssertMerged(RenderableReference[] list)
        {
            Assert.Equal([WeaponRef, CarryableLightRef, UnlistedStatRef],
                list.Where(r => !r.IsCombinedArt).Select(r => r.FormId).Order().ToArray());
            Assert.Single(list, r => r.IsCombinedArt);
        }

        static List<Vector3> FramingCenters(WorldRenderCache source, CellRecord framed)
        {
            var centers = new List<Vector3>();
            source.CollectFramingCenters(framed, centers);
            return centers;
        }
    }

    [Fact]
    public void FramingCenters_DoNotDependOnTheBake()
    {
        var cell = BakeCell();
        var expected = SortCenters(PerReferenceList(cell).Select(r => r.BoundsCenter));
        Assert.Equal(5, expected.Length);

        var art = CompleteArt(cell);
        var cache = Fallout4Cache(null);
        cache.SetCombinedArt(art);
        var combinedList = cache.GetPlacementList(cell);
        var counters = cache.CombinedArtCounters;
        var snapshot = (counters.CellsWithoutArtSource, counters.CellsWithoutDrawnKey, counters.KeysWithoutModel,
            counters.ReferencesKeptPerReference, counters.ReferencesHiddenWithoutArt, art.Probes.Count,
            counters.KeysInUnmountedSource, counters.CellsKeptForUnmountedArt, art.UnmountedProbes.Count);
        Assert.Equal(2, art.Probes.Count);

        for (var call = 0; call < 2; call++)
        {
            var centers = new List<Vector3>();
            cache.CollectFramingCenters(cell, centers);
            Assert.Equal(expected, SortCenters(centers));
            // Row (R4R-02): the framing probes no key and counts nothing, guard 2 included (review S3). Near miss:
            // re-running BeginCell and Hides adds the cell's two keys to the probe count on each call.
            Assert.Equal(snapshot, (counters.CellsWithoutArtSource, counters.CellsWithoutDrawnKey,
                counters.KeysWithoutModel, counters.ReferencesKeptPerReference, counters.ReferencesHiddenWithoutArt,
                art.Probes.Count, counters.KeysInUnmountedSource, counters.CellsKeptForUnmountedArt,
                art.UnmountedProbes.Count));
        }

        // Near miss: the combined list's own centers are four, two of them mesh origins that are no reference's center.
        var ownCenters = SortCenters(combinedList.Select(r => r.BoundsCenter));
        Assert.Equal(4, ownCenters.Length);
        Assert.Contains(new Vector3(1200, 150, 5), ownCenters);
        Assert.DoesNotContain(new Vector3(1200, 150, 5), expected);
        Assert.DoesNotContain(new Vector3(-2000, 500, 20), expected);

        // A cell whose bake hid nothing (no XCRI) returns its list's centers.
        var plainCell = new CellRecord
        {
            FormId = 0x0000E096,
            PlacedObjects = [Refr(0x0001D001, 37000, -16000, 0), Refr(0x0001D002, 38000, -16000, 0)]
        };
        var plainCenters = new List<Vector3>();
        cache.CollectFramingCenters(plainCell, plainCenters);
        Assert.Equal(SortCenters(cache.GetPlacementList(plainCell).Select(r => r.BoundsCenter)),
            SortCenters(plainCenters));
        Assert.Equal(2, plainCenters.Count);
    }

    // ---- rider R1: the windowless capture's cache (WorldMapOverlayBuilder.BuildCaptureCache) ----

    /// <summary>
    ///     The capture cache carries the item-base set the 3D view's cache gets from BuildFromRecords for Fallout 4, and
    ///     none for another game (rider R-a). Near misses: never set (null for Fallout 4, so the WEAP and carryable LIGH
    ///     references would hide under the art in the capture but not in the view), or set for every game (non-null for
    ///     New Vegas).
    /// </summary>
    [Fact]
    public void CaptureCache_ItemBasesForFallout4Only()
    {
        var (_, world, records) = CaptureRecords(BethesdaGame.Fallout4);

        var fallout4 = WorldMapOverlayBuilder.BuildCaptureCache(records, world, null);

        Assert.NotNull(fallout4.CombinedObjectItemBases);
        Assert.Equal([0x00010004u, 0x00010005u], fallout4.CombinedObjectItemBases.Order().ToArray());

        var newVegas = WorldMapOverlayBuilder.BuildCaptureCache(
            records with { Game = BethesdaGame.FalloutNewVegas }, world, null);
        Assert.Null(newVegas.CombinedObjectItemBases);
    }

    /// <summary>
    ///     The capture publishes its art source before its first bake and clears it at disposal (rider R-d; the call order
    ///     inside WorldReferenceNativeCapture12 needs a device and is pinned by
    ///     WorldReferenceCaptureCombinedArtSourceContractTests). A cache built by BuildCaptureCache without an actor
    ///     catalog and given the source first bakes test 27's cell as the 3D view does: the STAT, SCOL and fixed LIGH
    ///     leave the list, the key's merged model joins it, the WEAP and carryable LIGH keep their own 3D (the item bases
    ///     reached the bake) and the ACHR is in no list (no catalog). Clearing the source gives the per-reference list
    ///     back. Near misses: a first bake before the source is published (the capture keeps the array its Initialize
    ///     reads) is the per-reference list with no merged model; a source never cleared keeps the merged model.
    /// </summary>
    [Fact]
    public void CaptureCache_ArtPublishedBeforeTheFirstBakeMergesAsTheViewDoes()
    {
        var (cell, world, records) = CaptureRecords(BethesdaGame.Fallout4);

        var capture = WorldMapOverlayBuilder.BuildCaptureCache(records, world, null);
        capture.SetCombinedArt(CompleteArt(cell));
        var merged = capture.GetPlacementList(cell);

        Assert.Equal([WeaponRef, CarryableLightRef, UnlistedStatRef],
            merged.Where(r => !r.IsCombinedArt).Select(r => r.FormId).Order().ToArray());
        Assert.Equal(PathsOf(cell)[0], Assert.Single(merged, r => r.IsCombinedArt).ModelPath);
        Assert.DoesNotContain(merged, r => r.FormId == ActorRef);
        AssertCounters(capture.CombinedArtCounters, 0, 0, 0, 0, 0);

        // Near miss: the first bake runs before the source is published. Every REFR draws on its own, no merged model,
        // and the cell counts as without an art source.
        var late = WorldMapOverlayBuilder.BuildCaptureCache(records, world, null);
        var perReference = late.GetPlacementList(cell);
        Assert.Equal([StatRef, ScolRef, WeaponRef, CarryableLightRef, FixedLightRef, UnlistedStatRef],
            perReference.Select(r => r.FormId).Order().ToArray());
        Assert.DoesNotContain(perReference, r => r.IsCombinedArt);
        Assert.Equal(1, late.CombinedArtCounters.CellsWithoutArtSource);

        // Disposal clears the source: the cell bakes per reference again.
        capture.SetCombinedArt(null);
        var cleared = capture.GetPlacementList(cell);
        Assert.Equal([StatRef, ScolRef, WeaponRef, CarryableLightRef, FixedLightRef, UnlistedStatRef],
            cleared.Select(r => r.FormId).Order().ToArray());
        Assert.DoesNotContain(cleared, r => r.IsCombinedArt);
        Assert.Equal(1, capture.CombinedArtCounters.CellsWithoutArtSource);
    }

    // ---- fixtures ----

    /// <summary>Test 27's cell and records under <paramref name="game" />, with a world that holds the cell.</summary>
    private static (CellRecord Cell, WorldspaceRecord World, RecordCollection Records) CaptureRecords(BethesdaGame game)
    {
        var (cell, records) = ExemptionCell();
        var world = new WorldspaceRecord { FormId = 0x0000003C, Cells = [cell] };
        return (cell, world, records with { Game = game, Worldspaces = [world] });
    }

    /// <summary>Test 27's cell: one key, six listed references of six kinds, one unlisted STAT.</summary>
    private static (CellRecord Cell, RecordCollection Records) ExemptionCell()
    {
        uint[] listed = [StatRef, ScolRef, ActorRef, WeaponRef, CarryableLightRef, FixedLightRef];
        var cell = Cell([KeyA], [.. listed.Select(r => (r, KeyA))],
            Refr(StatRef, 0, 0, 0, 0x00010001),
            Refr(ScolRef, 300, 0, 0, 0x00010002),
            Refr(ActorRef, 600, 0, 0, 0x00010003) with { RecordType = "ACHR" },
            Refr(WeaponRef, 900, 0, 0, 0x00010004),
            Refr(CarryableLightRef, 1200, 0, 0, 0x00010005),
            Refr(FixedLightRef, 1500, 0, 0, 0x00010006),
            Refr(UnlistedStatRef, 1800, 0, 0, 0x00010001));
        var records = new RecordCollection
        {
            Cells = [cell],
            GenericRecords =
            [
                new GenericEsmRecord { FormId = 0x00010001, RecordType = "STAT" },
                new GenericEsmRecord { FormId = 0x00010002, RecordType = "SCOL" },
                new GenericEsmRecord { FormId = 0x00010003, RecordType = "NPC_" },
                new GenericEsmRecord { FormId = 0x00010004, RecordType = "WEAP" }
            ],
            Lights =
            [
                new LightRecord { FormId = 0x00010005, Flags = 0x2 },
                new LightRecord { FormId = 0x00010006, Flags = 0x0 }
            ]
        };
        return (cell, records);
    }

    /// <summary>
    ///     Test 32's cell: KeyA names A at (1000, 0, 0) and B at (1400.5, 300, 10); KeyB names C at (-2000.25, 500, 20)
    ///     and a REFR without a model; two unlisted REFRs and one unlisted ACHR.
    /// </summary>
    private static CellRecord BakeCell()
    {
        return Cell([KeyA, KeyB],
            [(ListedA, KeyA), (ListedB, KeyA), (ListedC, KeyB), (ListedWithoutModel, KeyB)],
            Refr(ListedA, 1000, 0, 0),
            Refr(ListedB, 1400.5f, 300, 10),
            Refr(ListedC, -2000.25f, 500, 20),
            Refr(ListedWithoutModel, 0, 0, 0) with { ModelPath = null },
            Refr(UnlistedOne, 3000, 3000, 0),
            Refr(UnlistedTwo, -3000, 100, 5),
            Refr(UnlistedActor, 10, 10, 10) with { RecordType = "ACHR", ModelPath = @"actors\character\skeleton.nif" });
    }

    /// <summary>
    ///     The cell of tests 1 to 4 (a): keys KeyA and KeyB; r1 names KeyA at (0, 0, 0), r2 KeyB at (500, 0, 0), r3 a
    ///     key the list lacks at (1000, 0, 0).
    /// </summary>
    private static CellRecord GateCell()
    {
        return Cell([KeyA, KeyB], [(GateR1, KeyA), (GateR2, KeyB), (GateR3, GateUnlistedKey)],
            Refr(GateR1, 0, 0, 0), Refr(GateR2, 500, 0, 0), Refr(GateR3, 1000, 0, 0));
    }

    private static CellRecord Cell(uint[] keys, (uint Reference, uint Key)[] pairs, params PlacedReference[] placements)
    {
        return new CellRecord
        {
            FormId = CellFormId,
            GridX = 7,
            GridY = -4,
            WorldspaceFormId = 0x0000003C,
            PlacedObjects = [.. placements],
            CombinedMeshKeys = keys,
            CombinedReferenceFormIds = [.. pairs.Select(p => p.Reference)],
            CombinedReferenceMeshKeys = [.. pairs.Select(p => p.Key)],
            CombinedObjectDefiningPlugin = PrecombinedMeshPath.BaseMaster
        };
    }

    private static PlacedReference Refr(uint formId, float x, float y, float z, uint baseFormId = 0x00010001)
    {
        return new PlacedReference
        {
            FormId = formId,
            BaseFormId = baseFormId,
            RecordType = "REFR",
            ModelPath = ReferenceModel,
            Bounds = Box,
            X = x,
            Y = y,
            Z = z
        };
    }

    private static WorldRenderCache Fallout4Cache(IReadOnlySet<uint>? itemBases)
    {
        return new WorldRenderCache { Game = BethesdaGame.Fallout4, CombinedObjectItemBases = itemBases };
    }

    private static RenderableReference[] PerReferenceList(CellRecord cell)
    {
        var cache = Fallout4Cache(null);
        cache.UseCombinedObjects = false;
        return cache.GetPlacementList(cell);
    }

    private static RenderableReference[] BakeWithArt(CellRecord cell, RecordCollection? records, FakeArtSource art)
    {
        var cache = Fallout4Cache(records is null ? null : Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records));
        cache.SetCombinedArt(art);
        return cache.GetPlacementList(cell);
    }

    private static string[] PathsOf(CellRecord cell)
    {
        return [.. cell.CombinedMeshKeys!.Select(k => PrecombinedMeshPath.For(cell.FormId, k, cell.CombinedObjectDefiningPlugin))];
    }

    private static FakeArtSource CompleteArt(CellRecord cell)
    {
        return new FakeArtSource(true, PathsOf(cell));
    }

    private static Vector3[] SortCenters(IEnumerable<Vector3> centers)
    {
        return [.. centers.OrderBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z)];
    }

    private static void AssertRenderable(RenderableReference renderable, string path, Vector3 origin, float radius)
    {
        Assert.True(renderable.IsCombinedArt);
        Assert.Equal(path, renderable.ModelPath);
        Assert.Equal(0u, renderable.FormId);
        Assert.Equal(0u, renderable.BaseFormId);
        Assert.Equal(Matrix4x4.CreateTranslation(origin), renderable.WorldMatrix);
        Assert.Equal(origin, renderable.BoundsCenter);
        Assert.True(renderable.CombinedGeometryOrigin.HasValue);
        Assert.Equal(origin, renderable.CombinedGeometryOrigin.GetValueOrDefault());
        Assert.Equal(radius, renderable.BoundsRadius, 3);
        Assert.Equal(RenderableReference.ComputeMeshId(path + "#combined-art"), renderable.MeshId);
        Assert.Equal(PlacedObjectCategory.Static, renderable.Category);
        Assert.Null(renderable.AlternateTextures);
        Assert.False(renderable.IsInitiallyDisabled);
    }

    private static void AssertCounters(CombinedArtCounters counters, long cellsWithoutArtSource,
        long cellsWithoutDrawnKey, long keysWithoutModel, long referencesKeptPerReference,
        long referencesHiddenWithoutArt)
    {
        Assert.Equal(cellsWithoutArtSource, counters.CellsWithoutArtSource);
        Assert.Equal(cellsWithoutDrawnKey, counters.CellsWithoutDrawnKey);
        Assert.Equal(keysWithoutModel, counters.KeysWithoutModel);
        Assert.Equal(referencesKeptPerReference, counters.ReferencesKeptPerReference);
        Assert.Equal(referencesHiddenWithoutArt, counters.ReferencesHiddenWithoutArt);
    }

    private static void AssertGuardCounters(CombinedArtCounters counters, long keysInUnmountedSource,
        long cellsKeptForUnmountedArt)
    {
        Assert.Equal(keysInUnmountedSource, counters.KeysInUnmountedSource);
        Assert.Equal(cellsKeptForUnmountedArt, counters.CellsKeptForUnmountedArt);
    }

    private static void AssertStats(WorldRenderCache cache, long entries, long bytes)
    {
        var stats = cache.GetStats();
        Assert.Equal(entries, stats.EntryCount);
        Assert.Equal(bytes, stats.EstimatedBytes);
    }

    private static Tes4LoadOrderFormIdMapper CreateMapper()
    {
        // Six plugins with no primary, as Fallout4CombinedReferenceRebaseTests: DLCCoast.esm takes slot 5.
        string[] loadOrder =
        [
            "Fallout4.esm", "DLCRobot.esm", "DLCworkshop01.esm", "DLCworkshop02.esm", "DLCworkshop03.esm",
            "DLCCoast.esm"
        ];
        var mapper = Tes4LoadOrderFormIdMapper.TryCreate(loadOrder, mastersReader: path =>
            Path.GetFileName(path).Equals("Fallout4.esm", StringComparison.OrdinalIgnoreCase)
                ? []
                : ["Fallout4.esm"]);
        return mapper ?? throw new InvalidOperationException("Six plugins must give a mapper.");
    }

    /// <summary>
    ///     An art source with a fixed set of resolvable model paths and a set of paths in an unmounted source (guard 2)
    ///     that records every probe of each.
    /// </summary>
    private sealed class FakeArtSource(bool hasGeometryFiles, params string[] models) : ICombinedArtSource
    {
        private readonly HashSet<string> _models = new(models, StringComparer.OrdinalIgnoreCase);

        public List<string> Probes { get; } = [];

        public HashSet<string> Unmounted { get; init; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> UnmountedProbes { get; } = [];

        public bool HasGeometryFiles => hasGeometryFiles;

        public bool HasModel(string modelPath)
        {
            Probes.Add(modelPath);
            return _models.Contains(modelPath);
        }

        public bool IsInUnmountedSource(string modelPath)
        {
            UnmountedProbes.Add(modelPath);
            return Unmounted.Contains(modelPath);
        }
    }
}
