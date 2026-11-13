using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Bucket-B pins of the Fallout 4 combined-object hide and the precombined renderables on Fallout4.esm (FO4-PRECOMBINE
///     design 4.2, B5 and B6). Every expected value is copied from a measurement file of the design folder
///     (TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE/design/m_keys.json, m_gate.json, m_persist.json,
///     m_cellstats.json, m_bounds.json), measured by standard-library Python models that share no code with BMT: they are
///     the first run of BMT's own parse, policy and bake on retail data, so a difference is a finding to return.
///     <para>
///         Fallout4.esm loads through <see cref="RealAssetEsmCache.LoadAloneAsync" /> (never disposed: the cache owns
///         it), so it is the only parse resident (about 3.3 GB by the cache's ten-times rule, Inferred). The art source is
///         a <see cref="CombinedArtSource" /> over Fallout4 - MeshesExtra.ba2 alone and the <c>* - Geometry.csg</c> of the
///         Data folder, so a DLC archive's root-folder copy (SA-13) is drawn by no pin; guard 2 sees the Data folder's
///         other archives (0000D886).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout4CombinedObjectRetailTests
{
    private const string DlcCoastArchive = "DLCCoast - Main.ba2";
    private const string Meshes = "Fallout4 - Meshes.ba2";
    private const string MeshesExtra = "Fallout4 - MeshesExtra.ba2";

    /// <summary>
    ///     B5 (H7, D4, D5, D15, D24; PF-02, C-07). Over every cell: the XCRI census (m_keys.json, m_gate.json); no item
    ///     or actor exemption among the listed references, and no LIGH or PROJ base; the art gate with the real sources
    ///     (m_gate.json "r6b_meshesextra_only_*"); the 177 references held by world persistent cells hidden in the
    ///     exterior cell BMT's redistribution placed them in (m_persist.json). Then the bake of 0000E095 and 00084A59 with
    ///     the same art source, "before" with <see cref="WorldRenderCache.UseCombinedObjects" /> false and "after" with
    ///     it true, compared entry by entry, never by a record count.
    ///     <para>
    ///         Near misses. The old R6b kept the 40 references of the 17 cells with no drawn key; G1 would hide 0000D886's
    ///         present reference, whose key is in DLCCoast - Main.ba2; own key drawn only keeps 294 (FO4-HIDE-ABSENT
    ///         design, g5_check scenario 4). "Hide only refs held by the listing cell's own groups" leaves the 177 world
    ///         persistent references drawn. A pin on the
    ///         record counts (2,004 - 1,875 + 138 = 267 for 0000E095, revision 3's figure) fails whenever the cell holds an
    ///         ACHR or a model-less REFR; this one holds 16 ACHR (m_cellstats.json).
    ///     </para>
    /// </summary>
    [Fact]
    public async Task Xcri_HideSet()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "Fallout4.esm");
        CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);
        // Not mounted: guard 2 finds 0000D886's key in it (FO4-HIDE-ABSENT).
        CombinedObjectRetailSupport.RequireFile(data, DlcCoastArchive);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        using var art = CombinedObjectRetailSupport.OpenArt(data, MeshesExtra);
        Assert.True(art.Source.HasGeometryFiles);
        var census = CombinedObjectRetailSupport.RunGate(records.Cells, art.Source, itemBases);

        // The census (m_keys.json, m_gate.json).
        Assert.Equal(4_600, census.XcriCells);
        Assert.Equal(4_600, census.DistinctXcriCells);
        Assert.Equal(313, census.InteriorCells);
        Assert.Equal(4_287, census.XcriCells - census.InteriorCells);
        Assert.Equal(120_319, census.Keys);
        Assert.Equal(959_238, census.Pairs);
        Assert.Equal(0, census.DuplicateKeysInACell);
        Assert.Equal(294, census.UnlistedKeyPairs);
        Assert.Equal(221, census.UnlistedCellKeys.Count);
        Assert.Equal(187, census.CellsWithAnUnlistedKey);
        Assert.Equal(41, census.UnlistedKeyPairsWithKeyZero);
        Assert.Equal(25, census.PairlessKeys.Count);
        Assert.Equal(0, census.ReferencesRepeatedInACell);
        Assert.Equal(0, census.ReferencesListedByTwoCells);
        var plugin = Assert.Single(census.DefiningPlugins);
        Assert.Equal("Fallout4.esm", plugin.Key, ignoreCase: true);
        Assert.Equal(4_600, plugin.Value);

        // The exemptions exempt 0 of the listed references; none is an actor or has a LIGH or PROJ base.
        Assert.Equal(0, census.ExemptPlacements);
        Assert.Equal(0, census.ListedActors);
        var signatures = CombinedObjectRetailSupport.BaseSignatures(records);
        Assert.DoesNotContain(census.PresentPlacements, p =>
            signatures.TryGetValue(p.BaseFormId, out var signature) && signature is "LIGH" or "PROJ");

        // The art gate (R6b) with Fallout4 - MeshesExtra.ba2 as the only mesh source (m_gate.json).
        Assert.Equal(120_294, census.DrawnKeys);
        Assert.Equal(17, census.CellsWithoutDrawnKey);
        // FO4-HIDE-ABSENT guard 2 (g5_check scenario 4): 0000D886's key 32B39DA3 is in DLCCoast - Main.ba2, which is
        // not mounted, so that cell bakes per reference; the other 16 cells' models exist nowhere and their references
        // hide.
        Assert.Equal(16L, census.Counters.CellsWithoutDrawnKey);
        Assert.Equal(1L, census.Counters.CellsKeptForUnmountedArt);
        Assert.Equal(1L, census.Counters.KeysInUnmountedSource);
        Assert.Equal(25L, census.Counters.KeysWithoutModel);
        Assert.Equal(0L, census.Counters.CellsWithoutArtSource);
        Assert.Equal(census.PairlessKeys.Order(), census.UndrawnKeys.Order());
        Assert.Equal(958_944, census.HiddenUnderDrawnKey);
        // 254 unlisted-key pairs of cells that draw a key and the 38 pairs (all key 0) of the 16 cells with no model.
        Assert.Equal(292, census.HiddenWithoutArt);
        Assert.Equal(2, census.KeptInKeptCell);
        Assert.Equal(0, census.KeptKeyInUnmountedSource);
        // Near misses: the old R6b kept the 40 pairs of the 17 cells (2 kept now: 0000D886's); "own key drawn only"
        // keeps 294.
        Assert.Equal(2, census.Pairs - census.HiddenUnderDrawnKey - census.HiddenWithoutArt);
        Assert.Equal(294, census.Pairs - census.HiddenUnderDrawnKey);

        // The placements the bake sees: one listed reference record is missing from Fallout4.esm (D4), every other one
        // is in its listing cell's list, and the policy hides exactly the present references the pairs classify hidden:
        // the 959,237 present less 0000D886's one present reference. Near misses: G1 hides 959,237; the old R6b
        // 959,198 (958,944 + 254).
        Assert.Single(census.AbsentReferences);
        Assert.Equal(959_237, census.PresentPlacements.Count);
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);
        Assert.Equal(959_236, census.PlacementsHidden);
        Assert.Equal(census.PlacementsHiddenWithoutArt, census.Counters.ReferencesHiddenWithoutArt);
        Assert.Equal(292L, census.Counters.ReferencesHiddenWithoutArt);
        Assert.Equal(0L, census.Counters.ReferencesKeptPerReference);

        // The 177 references held by world persistent cells (m_persist.json holders), each hidden in its exterior cell.
        Assert.Equal(
            new Dictionary<uint, int> { [0x00018AA2] = 167, [0x00000FEF] = 4, [0x000ADF78] = 6 },
            census.RedistributedByHolder);
        Assert.Equal(177, census.RedistributedHidden);

        // The bake of two cells (D15; m_cellstats.json, m_bounds.json "pairs").
        AssertBake(records, art.Source, itemBases, 0x0000E095, 1_875, 138, true);
        AssertBake(records, art.Source, itemBases, 0x00084A59, 3_621, 112, false);
    }

    /// <summary>
    ///     FO4-HIDE-ABSENT guard 2 on retail data (design section 7; g5_check scenario 5): Fallout4.esm with
    ///     Fallout4 - Meshes.ba2 as the only mesh source, which holds no precombined name, so no key is drawn. 120,295 of
    ///     the 120,319 keys are in an archive of the Data folder that is not mounted (MeshesExtra, and 0000D886's key in
    ///     DLCCoast - Main.ba2): their 4,584 cells bake per reference. The other 16 cells' models exist nowhere and their
    ///     38 references hide, as in the game. Near misses: no guard beyond the .csg (G0) hides 959,237 present
    ///     references; the folder guard (G1) hides 0, also the 38 the game hides. Cost: one more pass over the 4,600 cells
    ///     with name probes; no NIF is read.
    /// </summary>
    [Fact]
    public async Task Xcri_MeshesArchiveAloneKeepsCellsWithArtElsewhere()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "Fallout4.esm");
        CombinedObjectRetailSupport.RequireFile(data, Meshes);
        // Not mounted: guard 2 finds the keys' models in them.
        CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);
        CombinedObjectRetailSupport.RequireFile(data, DlcCoastArchive);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        using var art = CombinedObjectRetailSupport.OpenArt(data, Meshes);
        Assert.True(art.Source.HasGeometryFiles);
        var census = CombinedObjectRetailSupport.RunGate(records.Cells, art.Source, itemBases);

        Assert.Equal(4_600, census.XcriCells);
        Assert.Equal(959_238, census.Pairs);
        Assert.Equal(0, census.DrawnKeys);
        Assert.Equal(4_600, census.CellsWithoutDrawnKey);
        Assert.Equal(16L, census.Counters.CellsWithoutDrawnKey);
        Assert.Equal(4_584L, census.Counters.CellsKeptForUnmountedArt);
        Assert.Equal(120_319L, census.Counters.KeysWithoutModel);
        Assert.Equal(120_295L, census.Counters.KeysInUnmountedSource);
        Assert.Equal(0L, census.Counters.CellsWithoutArtSource);
        Assert.Equal(0, census.HiddenUnderDrawnKey);
        Assert.Equal(38, census.HiddenWithoutArt);
        Assert.Equal(959_200, census.KeptInKeptCell);
        Assert.Equal(0, census.KeptKeyInUnmountedSource);
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);
        Assert.Equal(38, census.PlacementsHidden);
        Assert.Equal(38L, census.Counters.ReferencesHiddenWithoutArt);
        Assert.Equal(0L, census.Counters.ReferencesKeptPerReference);
        // Near misses: G0 hides every present listed reference (959,237); G1 hides none.
        Assert.Equal(959_237, census.PresentPlacements.Count);
        Assert.NotEqual(census.PresentPlacements.Count, census.PlacementsHidden);
        Assert.NotEqual(0, census.PlacementsHidden);
    }

    /// <summary>
    ///     B6 (D16; m_bounds.json): for 0000E095 and 00084A59, every stored instance bound of every key's NIF lies inside
    ///     that key's baked sphere (3,235 of 3,235 and 7,226 of 7,226), and the median baked radius is 936.2 and 597.3
    ///     within 1% (m_bounds.json takes the median as element n / 2 of the sorted radii). Near miss: a sphere built
    ///     from the reference positions alone (the same box rule over points) contains 2,465 and 6,048.
    /// </summary>
    [Fact]
    public async Task Bake_BoundsContainTheArt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "Fallout4.esm");
        var extraPath = CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);
        using var art = CombinedObjectRetailSupport.OpenArt(data, MeshesExtra);
        using var archive = ArchiveReader.Open(extraPath);

        AssertBoundsContainTheArt(records, art.Source, itemBases, archive, 0x0000E095, 3_235, 2_465, 936.2);
        AssertBoundsContainTheArt(records, art.Source, itemBases, archive, 0x00084A59, 7_226, 6_048, 597.3);
    }

    private static void AssertBake(RecordCollection records, ICombinedArtSource art, IReadOnlySet<uint> itemBases,
        uint cellId, int listed, int keys, bool beforeHoldsEveryListed)
    {
        var cell = CombinedObjectRetailSupport.RequireXcriCell(records, cellId);
        var references = Assert.IsType<uint[]>(cell.CombinedReferenceFormIds);
        var meshKeys = Assert.IsType<uint[]>(cell.CombinedMeshKeys);
        Assert.Equal(listed, references.Length);
        Assert.Equal(keys, meshKeys.Length);
        var listedSet = references.ToHashSet();
        var actors = cell.PlacedObjects.Where(p => p.RecordType is "ACHR" or "ACRE").Select(p => p.FormId).ToHashSet();

        var (before, after, counters) = CombinedObjectRetailSupport.Bake(cell, art, itemBases);

        // No actor catalog: no entry of either list is an ACHR (R4-7); no grass indexes: no FormId 0 in "before".
        Assert.DoesNotContain(before, entry => actors.Contains(entry.FormId));
        Assert.DoesNotContain(after, entry => actors.Contains(entry.FormId));
        Assert.DoesNotContain(before, entry => entry.FormId == 0 || entry.IsCombinedArt);

        var listedBefore = before.Count(entry => listedSet.Contains(entry.FormId));
        if (beforeHoldsEveryListed)
        {
            // Every listed reference's base has a model (D15), so the per-reference bake builds each of them.
            Assert.Equal(listed, listedBefore);
        }

        // No listed REFR is in "after"; the art adds one renderable per key, each with FormId 0.
        Assert.DoesNotContain(after, entry => listedSet.Contains(entry.FormId));
        var combined = after.Where(entry => entry.IsCombinedArt).ToList();
        Assert.Equal(keys, combined.Count);
        Assert.All(combined, entry =>
        {
            Assert.Equal(0u, entry.FormId);
            Assert.Equal(0u, entry.BaseFormId);
            Assert.Equal(PlacedObjectCategory.Static, entry.Category);
            Assert.Null(entry.AlternateTextures);
        });
        Assert.Equal(
            meshKeys.Select(key =>
                PrecombinedMeshPath.For(cell.FormId, key, cell.CombinedObjectDefiningPlugin)).Order(StringComparer.Ordinal),
            combined.Select(entry => entry.ModelPath).Order(StringComparer.Ordinal));

        // Every other entry of "after" is an entry of "before" with the same FormId, MeshId and WorldMatrix, and every
        // unlisted entry of "before" is in "after".
        var beforeByFormId = before.ToDictionary(entry => entry.FormId);
        var kept = after.Where(entry => !entry.IsCombinedArt).ToList();
        Assert.All(kept, entry =>
        {
            Assert.True(beforeByFormId.TryGetValue(entry.FormId, out var original));
            Assert.Equal(original.MeshId, entry.MeshId);
            Assert.Equal(original.WorldMatrix, entry.WorldMatrix);
        });
        var keptFormIds = kept.Select(entry => entry.FormId).ToHashSet();
        Assert.All(before.Where(entry => !listedSet.Contains(entry.FormId)),
            entry => Assert.Contains(entry.FormId, keptFormIds));
        Assert.Equal(before.Length - listedBefore + keys, after.Length);

        Assert.Equal(0L, counters.CellsWithoutArtSource);
        Assert.Equal(0L, counters.CellsWithoutDrawnKey);
        Assert.Equal(0L, counters.KeysWithoutModel);
        Assert.Equal(0L, counters.ReferencesKeptPerReference);
        // Both cells draw every key, so guard 2 is never asked.
        Assert.Equal(0L, counters.KeysInUnmountedSource);
        Assert.Equal(0L, counters.CellsKeptForUnmountedArt);
    }

    private static void AssertBoundsContainTheArt(RecordCollection records, ICombinedArtSource art,
        IReadOnlySet<uint> itemBases, ArchiveHandle archive, uint cellId, int instances, int insidePositionsOnly,
        double medianRadius)
    {
        var cell = CombinedObjectRetailSupport.RequireXcriCell(records, cellId);
        var (_, after, _) = CombinedObjectRetailSupport.Bake(cell, art, itemBases);
        var combined = after.Where(entry => entry.IsCombinedArt)
            .ToDictionary(entry => entry.ModelPath, StringComparer.Ordinal);
        var placements = new Dictionary<uint, PlacedReference>();
        foreach (var placement in cell.PlacedObjects)
        {
            placements.TryAdd(placement.FormId, placement);
        }

        var radii = new List<double>();
        var scored = 0;
        var inside = 0;
        var insideNearMiss = 0;
        var schema = NifSchema.LoadEmbedded();
        var references = Assert.IsType<uint[]>(cell.CombinedReferenceFormIds);
        var referenceKeys = Assert.IsType<uint[]>(cell.CombinedReferenceMeshKeys);
        foreach (var key in Assert.IsType<uint[]>(cell.CombinedMeshKeys))
        {
            var path = PrecombinedMeshPath.For(cell.FormId, key, cell.CombinedObjectDefiningPlugin);
            var entry = combined[path];
            radii.Add(entry.BoundsRadius);

            // The near miss: the box rule over the positions of the references whose pair names this key.
            var points = new List<Vector3>();
            for (var i = 0; i < references.Length; i++)
            {
                if (referenceKeys[i] == key && placements.TryGetValue(references[i], out var reference))
                {
                    points.Add(new Vector3(reference.X, reference.Y, reference.Z));
                }
            }

            var (nearMissCenter, nearMissRadius) = CombinedObjectRetailSupport.BoxSphere(points);
            var bytes = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\" + path));
            var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
            var decoder = new NifBlockDecoder(schema, nif, bytes);
            for (var i = 0; i < nif.Blocks.Count; i++)
            {
                if (!string.Equals(nif.Blocks[i].TypeName, PackedCombinedGeometryExtra.BlockType,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                Assert.True(PackedCombinedGeometryExtra.TryRead(decoder.Decode(i, NifDecodeMode.Strict),
                    out var extra, out var refusal), refusal);
                foreach (var instance in extra.Objects.SelectMany(item => item.Instances))
                {
                    scored++;
                    var center = new Vector3(instance.Bound.X, instance.Bound.Y, instance.Bound.Z);
                    var reach = (double)Vector3.Distance(center, entry.BoundsCenter) + instance.Bound.W;
                    if (reach <= entry.BoundsRadius)
                    {
                        inside++;
                    }

                    if ((double)Vector3.Distance(center, nearMissCenter) + instance.Bound.W <= nearMissRadius)
                    {
                        insideNearMiss++;
                    }
                }
            }
        }

        Assert.Equal(instances, scored);
        Assert.Equal(instances, inside);
        Assert.Equal(insidePositionsOnly, insideNearMiss);
        radii.Sort();
        Assert.InRange(radii[radii.Count / 2], medianRadius * 0.99, medianRadius * 1.01);
    }
}

/// <summary>
///     What the two combined-object retail classes share (FO4-PRECOMBINE B5, B6, B7): the Data folder, the art source
///     over named archives, the per-cell bake, and the census that drives <see cref="Fallout4CombinedObjectPolicy" /> per
///     cell as the bake does.
/// </summary>
internal static class CombinedObjectRetailSupport
{
    /// <summary>The directory of <see cref="RealAssetPaths.Masters.Fallout4" />, or a skip.</summary>
    internal static string RequireDataDirectory()
    {
        var master = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(master is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var directory = Path.GetDirectoryName(master);
        Assert.SkipUnless(directory is not null && Directory.Exists(directory),
            RealAssetPaths.SkipMessage("The Fallout 4 Data folder"));
        return directory;
    }

    /// <summary>A file of the Data folder, or a skip.</summary>
    internal static string RequireFile(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(fileName));
        return path;
    }

    /// <summary>
    ///     An art source over the named archives of the Data folder, in the order given, and the geometry set of the Data
    ///     folder (R3), as the mesh cache builds it.
    /// </summary>
    internal static RetailArtSource OpenArt(string dataDirectory, params string[] archiveNames)
    {
        var paths = archiveNames.Select(name => RequireFile(dataDirectory, name)).ToArray();
        var meshes = MeshArchiveSet.Open(paths[0], paths[1..]);
        var geometry = new Lazy<CombinedSharedGeometrySet?>(() =>
            CombinedSharedGeometrySet.ForDirectories([dataDirectory]));
        return new RetailArtSource(meshes, geometry);
    }

    /// <summary>The one cell with XCRI of a FormID.</summary>
    internal static CellRecord RequireXcriCell(RecordCollection records, uint formId)
    {
        return Assert.Single(records.Cells, cell => cell.FormId == formId && cell.CombinedMeshKeys is not null);
    }

    /// <summary>
    ///     The cell's bake with <see cref="WorldRenderCache.UseCombinedObjects" /> false ("before") and true ("after"), each
    ///     by its own Fallout 4 cache with the art source published and no actor catalog or grass index, as a Fallout 4
    ///     load has none of the first.
    /// </summary>
    internal static (RenderableReference[] Before, RenderableReference[] After, CombinedArtCounters Counters) Bake(
        CellRecord cell, ICombinedArtSource art, IReadOnlySet<uint> itemBases)
    {
        var off = new WorldRenderCache
        {
            Game = BethesdaGame.Fallout4, CombinedObjectItemBases = itemBases, UseCombinedObjects = false
        };
        off.SetCombinedArt(art);
        var on = new WorldRenderCache { Game = BethesdaGame.Fallout4, CombinedObjectItemBases = itemBases };
        on.SetCombinedArt(art);
        return (off.GetPlacementList(cell), on.GetPlacementList(cell), on.CombinedArtCounters);
    }

    /// <summary>Base FormID to signature, from the generic records and the typed lights.</summary>
    internal static Dictionary<uint, string> BaseSignatures(RecordCollection records)
    {
        var signatures = new Dictionary<uint, string>();
        foreach (var record in records.GenericRecords)
        {
            signatures.TryAdd(record.FormId, record.RecordType);
        }

        foreach (var light in records.Lights)
        {
            signatures[light.FormId] = "LIGH";
        }

        return signatures;
    }

    /// <summary>m_bounds.py's box_sphere over points: the rounded box center and half the box diagonal plus 1.</summary>
    internal static (Vector3 Center, double Radius) BoxSphere(IReadOnlyList<Vector3> points)
    {
        Assert.NotEmpty(points);
        var min = points[0];
        var max = points[0];
        foreach (var point in points)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var center = new Vector3(
            (float)Math.Round(((double)min.X + max.X) * 0.5, MidpointRounding.ToEven),
            (float)Math.Round(((double)min.Y + max.Y) * 0.5, MidpointRounding.ToEven),
            (float)Math.Round(((double)min.Z + max.Z) * 0.5, MidpointRounding.ToEven));
        var dx = (double)max.X - min.X;
        var dy = (double)max.Y - min.Y;
        var dz = (double)max.Z - min.Z;
        return (center, 0.5 * Math.Sqrt(dx * dx + dy * dy + dz * dz) + 1.0);
    }

    /// <summary>
    ///     Drives the policy over every cell with XCRI as the bake does (<see cref="Fallout4CombinedObjectPolicy.BeginCell" />
    ///     once per cell, <see cref="CombinedCellBake.Hides" /> for each present listed reference) and classifies every
    ///     XCRI pair by R6b from the drawn keys the policy chose (<see cref="CombinedCellBake.DrawnModelPaths" />): under a
    ///     drawn key hidden; in a cell the policy kept (no bake) kept; under a listed key whose model is in an unmounted
    ///     source (<see cref="ICombinedArtSource.IsInUnmountedSource" />, guard 2) kept; otherwise hidden without art.
    /// </summary>
    internal static CombinedGateCensus RunGate(IEnumerable<CellRecord> cells, ICombinedArtSource art,
        IReadOnlySet<uint>? itemBases)
    {
        var census = new CombinedGateCensus();
        var listedAnywhere = new HashSet<uint>();
        var distinctCells = new HashSet<uint>();
        foreach (var cell in cells)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            if (cell.CombinedMeshKeys is not { } keys || cell.CombinedReferenceFormIds is not { } references ||
                cell.CombinedReferenceMeshKeys is not { } referenceKeys)
            {
                continue;
            }

            census.XcriCells++;
            distinctCells.Add(cell.FormId);
            if (cell.IsInterior)
            {
                census.InteriorCells++;
            }

            var plugin = cell.CombinedObjectDefiningPlugin ?? "(null)";
            census.DefiningPlugins[plugin] = census.DefiningPlugins.GetValueOrDefault(plugin) + 1;
            census.Keys += keys.Length;
            census.Pairs += references.Length;
            var listedKeys = keys.ToHashSet();
            census.DuplicateKeysInACell += keys.Length - listedKeys.Count;
            var listedReferences = new HashSet<uint>();
            foreach (var reference in references)
            {
                if (!listedReferences.Add(reference))
                {
                    census.ReferencesRepeatedInACell++;
                }
                else if (!listedAnywhere.Add(reference))
                {
                    census.ReferencesListedByTwoCells++;
                }
            }

            var pairKeys = referenceKeys.ToHashSet();
            foreach (var key in listedKeys.Where(key => !pairKeys.Contains(key)))
            {
                census.PairlessKeys.Add((cell.FormId, key));
            }

            var bake = Fallout4CombinedObjectPolicy.BeginCell(cell, itemBases, art, census.Counters);
            var drawnPaths = bake?.DrawnModelPaths.ToHashSet(StringComparer.Ordinal) ?? [];
            var drawnKeys = listedKeys
                .Where(key => drawnPaths.Contains(PrecombinedMeshPath.For(cell.FormId, key,
                    cell.CombinedObjectDefiningPlugin)))
                .ToHashSet();
            census.DrawnKeys += drawnKeys.Count;
            foreach (var key in listedKeys.Where(key => !drawnKeys.Contains(key)))
            {
                census.UndrawnKeys.Add((cell.FormId, key));
            }

            if (drawnKeys.Count == 0)
            {
                census.CellsWithoutDrawnKey++;
            }

            // Guard 2 as the census sees it (FO4-HIDE-ABSENT rule row 10): a listed key the bake does not draw whose
            // model is in a source of the Data folder that is not mounted. Asked only of a cell the policy baked.
            var unmountedKeys = new HashSet<uint>();
            if (bake is not null)
            {
                foreach (var key in listedKeys.Where(key => !drawnKeys.Contains(key)))
                {
                    if (art.IsInUnmountedSource(PrecombinedMeshPath.For(cell.FormId, key,
                            cell.CombinedObjectDefiningPlugin)))
                    {
                        unmountedKeys.Add(key);
                    }
                }
            }

            var hasUnlisted = false;
            var classes = new Dictionary<uint, PairClass>();
            for (var i = 0; i < references.Length; i++)
            {
                var key = referenceKeys[i];
                if (!listedKeys.Contains(key))
                {
                    hasUnlisted = true;
                    census.UnlistedKeyPairs++;
                    census.UnlistedCellKeys.Add((cell.FormId, key));
                    if (key == 0)
                    {
                        census.UnlistedKeyPairsWithKeyZero++;
                    }
                }

                PairClass pairClass;
                if (drawnKeys.Contains(key))
                {
                    pairClass = PairClass.HiddenUnderDrawnKey;
                    census.HiddenUnderDrawnKey++;
                }
                else if (bake is null)
                {
                    // The policy kept the whole cell per reference (guard 1, or guard 2 with no drawn key).
                    pairClass = PairClass.Kept;
                    census.KeptInKeptCell++;
                }
                else if (unmountedKeys.Contains(key))
                {
                    pairClass = PairClass.Kept;
                    census.KeptKeyInUnmountedSource++;
                }
                else
                {
                    // An unlisted key (SA-16) or a listed key whose model exists nowhere BMT can see (SA-15).
                    pairClass = PairClass.HiddenWithoutArt;
                    census.HiddenWithoutArt++;
                }

                classes[references[i]] = pairClass;
            }

            if (hasUnlisted)
            {
                census.CellsWithAnUnlistedKey++;
            }

            var present = new Dictionary<uint, PlacedReference>();
            foreach (var placement in cell.PlacedObjects)
            {
                if (listedReferences.Contains(placement.FormId))
                {
                    present.TryAdd(placement.FormId, placement);
                }
            }

            foreach (var reference in listedReferences)
            {
                if (!present.TryGetValue(reference, out var placement))
                {
                    census.AbsentReferences.Add((cell.FormId, reference));
                    continue;
                }

                census.PresentPlacements.Add(placement);
                if (placement.RecordType is "ACHR" or "ACRE")
                {
                    census.ListedActors++;
                }

                var exempt = !Fallout4CombinedObjectPolicy.IsHiddenByCombinedArt(placement, listedReferences, itemBases);
                if (exempt)
                {
                    census.ExemptPlacements++;
                }

                // R6 first (the engine's test), then R6b's class of the reference's pair.
                var expected = bake is not null && !exempt && classes[reference] != PairClass.Kept;
                if (expected)
                {
                    census.PlacementsExpectedHidden++;
                    if (classes[reference] == PairClass.HiddenWithoutArt)
                    {
                        census.PlacementsHiddenWithoutArt++;
                    }
                }

                var hidden = bake?.Hides(placement) == true;
                if (hidden)
                {
                    census.PlacementsHidden++;
                    census.PlacementsHiddenByCell[cell.FormId] =
                        census.PlacementsHiddenByCell.GetValueOrDefault(cell.FormId) + 1;
                }

                if (placement.OriginCellFormId is { } holder)
                {
                    census.RedistributedByHolder[holder] = census.RedistributedByHolder.GetValueOrDefault(holder) + 1;
                    if (hidden)
                    {
                        census.RedistributedHidden++;
                    }
                }
            }
        }

        census.DistinctXcriCells = distinctCells.Count;
        return census;
    }

    private enum PairClass
    {
        HiddenUnderDrawnKey,
        HiddenWithoutArt,
        Kept
    }
}

/// <summary>A <see cref="CombinedArtSource" /> with the archive set and the geometry set it reads, disposed together.</summary>
internal sealed class RetailArtSource : IDisposable
{
    private readonly Lazy<CombinedSharedGeometrySet?> _geometry;
    private readonly MeshArchiveSet _meshes;

    internal RetailArtSource(MeshArchiveSet meshes, Lazy<CombinedSharedGeometrySet?> geometry)
    {
        _meshes = meshes;
        _geometry = geometry;
        Source = new CombinedArtSource(meshes, geometry);
    }

    internal CombinedArtSource Source { get; }

    public void Dispose()
    {
        if (_geometry.IsValueCreated)
        {
            _geometry.Value?.Dispose();
        }

        _meshes.Dispose();
    }
}

/// <summary>The totals of <see cref="CombinedObjectRetailSupport.RunGate" />.</summary>
internal sealed class CombinedGateCensus
{
    internal CombinedArtCounters Counters { get; } = new();
    internal int XcriCells { get; set; }
    internal int DistinctXcriCells { get; set; }
    internal int InteriorCells { get; set; }
    internal Dictionary<string, int> DefiningPlugins { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal int Keys { get; set; }
    internal int Pairs { get; set; }
    internal int DuplicateKeysInACell { get; set; }
    internal int ReferencesRepeatedInACell { get; set; }
    internal int ReferencesListedByTwoCells { get; set; }
    internal List<(uint Cell, uint Key)> PairlessKeys { get; } = [];
    internal List<(uint Cell, uint Key)> UndrawnKeys { get; } = [];
    internal int DrawnKeys { get; set; }
    internal int CellsWithoutDrawnKey { get; set; }
    internal int HiddenUnderDrawnKey { get; set; }
    internal int HiddenWithoutArt { get; set; }
    internal int KeptInKeptCell { get; set; }
    internal int KeptKeyInUnmountedSource { get; set; }
    internal int UnlistedKeyPairs { get; set; }
    internal int UnlistedKeyPairsWithKeyZero { get; set; }
    internal HashSet<(uint Cell, uint Key)> UnlistedCellKeys { get; } = [];
    internal int CellsWithAnUnlistedKey { get; set; }
    internal List<(uint Cell, uint Reference)> AbsentReferences { get; } = [];
    internal List<PlacedReference> PresentPlacements { get; } = [];
    internal int ListedActors { get; set; }
    internal int ExemptPlacements { get; set; }
    internal int PlacementsExpectedHidden { get; set; }
    internal int PlacementsHiddenWithoutArt { get; set; }
    internal int PlacementsHidden { get; set; }
    internal Dictionary<uint, int> PlacementsHiddenByCell { get; } = [];
    internal Dictionary<uint, int> RedistributedByHolder { get; } = [];
    internal int RedistributedHidden { get; set; }
}
