using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Bucket-B pins of the combined-object parse, mesh names and art gate on DLCCoast.esm read ALONE (FO4-PRECOMBINE
///     design 4.2, B7; D13, D14, D26). Every expected value is copied from m_dlcxcri.json, m_dlcnames.json and
///     m_gate_dlc.json in the design folder (TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE/design/), measured by
///     standard-library Python models that share no code with BMT; a difference is a finding to return.
///     <para>
///         DLCCoast.esm loads through <see cref="RealAssetEsmCache.LoadAloneAsync" /> (never disposed: the cache owns it;
///         about 0.75 GB by the cache's ten-times rule, Inferred), so Fallout4.esm is never resident with it. Read alone,
///         its FormIDs stay file-local (index 01 for its own forms, 00 for Fallout4.esm's), as the plugin stores them. The
///         merged path a Fallout 4 Load Order takes (<c>LoadOrder.BuildMergedRecordsFrom</c> with
///         <c>Tes4LoadOrderFormIdMapper</c> and <c>MergeWith</c>) is covered by the synthetic test 34; a retail merge of
///         Fallout4.esm and a DLC would need both masters resident and is not run.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout4CombinedObjectDlcRetailTests
{
    private const string DlcArchive = "DLCCoast - Main.ba2";
    private const string MeshesExtra = "Fallout4 - MeshesExtra.ba2";
    private const string NukaArchive = "DLCNukaWorld - Main.ba2";
    private const string PrecombinedFolder = @"meshes\precombined\";
    private const string PluginFolder = @"meshes\precombined\dlccoast.esm\";

    /// <summary>
    ///     B7 (D13, D14, D26). The XCRI census of DLCCoast.esm, all parsed in the dword layout at form version 131 (a
    ///     refused XCRI leaves the cell without arrays, so the count proves none refused); the listed references in their
    ///     listing cell's placement list after BMT's persistent redistribution (188,193 children plus 1,120 world
    ///     persistent references) and the 21,885 Fallout4.esm references the plugin does not hold; rule R7 naming every
    ///     <c>_oc.nif</c> of DLCCoast - Main.ba2; and the art gate over DLCCoast - Main.ba2 and Fallout4 - MeshesExtra.ba2.
    ///     <para>
    ///         Near misses, each computed here: the plugin folder for every cell names 27,444 entries, the root folder for
    ///         every cell 1,539, and the plugin folder with the file index kept in the FormID 0. The rule hides the 2
    ///         references of keys without a NIF and the 11 unlisted-key references of the 6 cells that draw no key; the
    ///         old R6b kept those 13; own key drawn only keeps the 104 too (FO4-HIDE-ABSENT, g5_check scenario 6).
    ///     </para>
    /// </summary>
    [Fact]
    public async Task DlcCoast_XcriAndNames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "DLCCoast.esm");
        var dlcArchivePath = CombinedObjectRetailSupport.RequireFile(data, DlcArchive);
        var extraPath = CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        using var art = CombinedObjectRetailSupport.OpenArt(data, DlcArchive, MeshesExtra);
        Assert.True(art.Source.HasGeometryFiles);
        var census = CombinedObjectRetailSupport.RunGate(records.Cells, art.Source, itemBases);

        // The census (m_dlcxcri.json).
        Assert.Equal(1_499, census.XcriCells);
        Assert.Equal(1_499, census.DistinctXcriCells);
        Assert.Equal(28, census.InteriorCells);
        Assert.Equal(32_162, census.Keys);
        Assert.Equal(211_198, census.Pairs);
        Assert.Equal(0, census.ReferencesRepeatedInACell);
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["DLCCoast.esm"] = 1_219,
                ["Fallout4.esm"] = 280
            },
            census.DefiningPlugins);

        // The listed references in the placement lists (m_dlcxcri.json): 188,193 children of the listing cell plus the
        // 1,120 held by the plugin's world persistent cells 01004EA5 (1,003) and 01001942 (117); the 21,885 absent ones
        // are Fallout4.esm's own references (file index 00).
        Assert.Equal(189_313, census.PresentPlacements.Count);
        Assert.Equal(1_120, census.PresentPlacements.Count(p => p.OriginCellFormId is not null));
        Assert.Equal(
            new Dictionary<uint, int> { [0x01004EA5] = 1_003, [0x01001942] = 117 },
            census.RedistributedByHolder);
        Assert.Equal(21_885, census.AbsentReferences.Count);
        Assert.All(census.AbsentReferences, absent => Assert.Equal(0u, absent.Reference >> 24));

        // Rule R7 against the archive's own names (m_dlcnames.json, m_gate_dlc.json).
        var dlcNames = ReadPrecombinedNames(dlcArchivePath);
        Assert.Equal(28_983, dlcNames.Count);
        var produced = new HashSet<string>(StringComparer.Ordinal);
        var pluginFolderForEveryCell = 0;
        var rootFolderForEveryCell = 0;
        var fileIndexKept = 0;
        foreach (var cell in records.Cells)
        {
            if (cell.CombinedMeshKeys is not { } keys)
            {
                continue;
            }

            foreach (var key in keys)
            {
                produced.Add(MeshName(PrecombinedMeshPath.For(cell.FormId, key, cell.CombinedObjectDefiningPlugin)));
                var id = (cell.FormId & 0x00FFFFFF).ToString("x8", CultureInfo.InvariantCulture);
                var file = id + "_" + key.ToString("x8", CultureInfo.InvariantCulture) + "_oc.nif";
                pluginFolderForEveryCell += dlcNames.Contains(PluginFolder + file) ? 1 : 0;
                rootFolderForEveryCell += dlcNames.Contains(PrecombinedFolder + file) ? 1 : 0;
                var unmasked = cell.FormId.ToString("x8", CultureInfo.InvariantCulture) + "_" +
                               key.ToString("x8", CultureInfo.InvariantCulture) + "_oc.nif";
                fileIndexKept += dlcNames.Contains(PluginFolder + unmasked) ? 1 : 0;
            }
        }

        Assert.DoesNotContain(dlcNames, name => !produced.Contains(name));
        Assert.Equal(27_444, dlcNames.Count(name => name.StartsWith(PluginFolder, StringComparison.Ordinal)));
        Assert.Equal(1_539,
            dlcNames.Count(name => name.IndexOf('\\', PrecombinedFolder.Length) < 0));
        Assert.Equal(27_444, pluginFolderForEveryCell);
        Assert.Equal(1_539, rootFolderForEveryCell);
        Assert.Equal(0, fileIndexKept);

        // Where each key's NIF lies (m_gate_dlc.json): 28,983 in the DLC archive, 3,171 only in the base archive, 8 nowhere.
        var baseNames = ReadPrecombinedNames(extraPath);
        var inDlc = produced.Count(dlcNames.Contains);
        var baseOnly = produced.Count(name => !dlcNames.Contains(name) && baseNames.Contains(name));
        Assert.Equal(28_983, inDlc);
        Assert.Equal(3_171, baseOnly);
        Assert.Equal(8, produced.Count - inDlc - baseOnly);

        // The art gate (R6b, D26; m_gate_dlc.json "DLCCoast.esm").
        Assert.Equal(32_154, census.DrawnKeys);
        Assert.Equal(6, census.CellsWithoutDrawnKey);
        Assert.Equal(6L, census.Counters.CellsWithoutDrawnKey);
        Assert.Equal(8L, census.Counters.KeysWithoutModel);
        // Guard 2 (FO4-HIDE-ABSENT, g5_check scenario 6): none of the 8 keys is in an unmounted archive.
        Assert.Equal(0L, census.Counters.KeysInUnmountedSource);
        Assert.Equal(0L, census.Counters.CellsKeptForUnmountedArt);
        Assert.Equal(211_081, census.HiddenUnderDrawnKey);
        Assert.Equal(115, census.UnlistedKeyPairs);
        Assert.Equal(94, census.UnlistedCellKeys.Count);
        // 104 unlisted-key pairs of cells that draw a key, the 11 unlisted-key pairs of the 4 Fallout4.esm cells and
        // the 2 pairs of the listed absent keys (010201D9, 010201DB).
        Assert.Equal(117, census.HiddenWithoutArt);
        Assert.Equal(0, census.KeptInKeptCell);
        Assert.Equal(0, census.KeptKeyInUnmountedSource);
        Assert.Equal(6, census.PairlessKeys.Count(pairless => census.UndrawnKeys.Contains(pairless)));
        // Near misses: the old R6b kept 13 (2 + 11); "own key drawn only" keeps the 104 too.
        Assert.Equal(0, census.Pairs - census.HiddenUnderDrawnKey - census.HiddenWithoutArt);
        Assert.Equal(117, census.Pairs - census.HiddenUnderDrawnKey);

        // The policy hides exactly the present, non-exempt references the pairs classify hidden (no DLC exemption count
        // is measured, so none is pinned).
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);
        Assert.Equal(census.PlacementsHiddenWithoutArt, census.Counters.ReferencesHiddenWithoutArt);
    }

    /// <summary>
    ///     FO4-HIDE-ABSENT guard 2 (design section 7; g5_check scenario 7): DLCCoast.esm read alone with DLCCoast -
    ///     Main.ba2 as the only mesh source. The 3,171 keys whose NIF is only in the base archive (the count
    ///     <see cref="DlcCoast_XcriAndNames" /> pins) are in an archive of the Data folder that is not mounted: their 148
    ///     cells, none of which draws a key, bake per reference. The 6 cells whose models exist nowhere hide their
    ///     references as in scenario 6. Near miss: the folder guard (G1) hides 17,551 of the kept pairs' references.
    /// </summary>
    [Fact]
    public async Task DlcCoast_MainArchiveAloneKeepsBaseOnlyKeys()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "DLCCoast.esm");
        CombinedObjectRetailSupport.RequireFile(data, DlcArchive);
        // Not mounted: guard 2 finds the base-only keys in it.
        CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        using var art = CombinedObjectRetailSupport.OpenArt(data, DlcArchive);
        Assert.True(art.Source.HasGeometryFiles);
        var census = CombinedObjectRetailSupport.RunGate(records.Cells, art.Source, itemBases);

        Assert.Equal(1_499, census.XcriCells);
        Assert.Equal(211_198, census.Pairs);
        Assert.Equal(154, census.CellsWithoutDrawnKey);
        Assert.Equal(6L, census.Counters.CellsWithoutDrawnKey);
        Assert.Equal(148L, census.Counters.CellsKeptForUnmountedArt);
        Assert.Equal(3_179L, census.Counters.KeysWithoutModel);
        Assert.Equal(3_171L, census.Counters.KeysInUnmountedSource);
        Assert.Equal(0L, census.Counters.CellsWithoutArtSource);
        Assert.Equal(193_530, census.HiddenUnderDrawnKey);
        Assert.Equal(115, census.HiddenWithoutArt);
        Assert.Equal(17_553, census.KeptInKeptCell);
        Assert.Equal(0, census.KeptKeyInUnmountedSource);
        Assert.Equal(0L, census.Counters.ReferencesKeptPerReference);
        Assert.Equal(0, census.Pairs - census.HiddenUnderDrawnKey - census.HiddenWithoutArt - census.KeptInKeptCell);
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);
        Assert.Equal(census.PlacementsHiddenWithoutArt, census.Counters.ReferencesHiddenWithoutArt);
    }

    /// <summary>
    ///     FO4-HIDE-ABSENT on DLCNukaWorld.esm read alone with DLCNukaWorld - Main.ba2 and Fallout4 - MeshesExtra.ba2
    ///     (design section 7; g5_check scenario 8; recount.json "D_DLCNukaWorld.esm" and "A_refs"). Nine cells have no
    ///     merged model anywhere; their 2,435 pairs hide. Of those, 2,429 name no globally present reference (the two
    ///     OLD mine-cart interiors list 1,214 each, 01002FB9 one). Six records exist globally, but only five belong to
    ///     their listing cell: 01007DCD belongs to 0100303E and is also listed by 0100307C. Thus 2,430 pairs have no
    ///     placement in the listing cell. Near miss: the old R6b keeps all 2,435 pairs instead of hiding the five
    ///     cell-local placements.
    /// </summary>
    [Fact]
    public async Task DlcNukaWorld_AbsentCellsHide()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = CombinedObjectRetailSupport.RequireDataDirectory();
        var esm = CombinedObjectRetailSupport.RequireFile(data, "DLCNukaWorld.esm");
        CombinedObjectRetailSupport.RequireFile(data, NukaArchive);
        CombinedObjectRetailSupport.RequireFile(data, MeshesExtra);

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var itemBases = Fallout4CombinedObjectPolicy.BuildItemBaseIndex(records);

        using var art = CombinedObjectRetailSupport.OpenArt(data, NukaArchive, MeshesExtra);
        Assert.True(art.Source.HasGeometryFiles);
        var census = CombinedObjectRetailSupport.RunGate(records.Cells, art.Source, itemBases);

        Assert.Equal(1_172, census.XcriCells);
        Assert.Equal(25_585, census.Keys);
        Assert.Equal(183_838, census.Pairs);
        Assert.Equal(527L, census.Counters.KeysWithoutModel);
        Assert.Equal(0L, census.Counters.KeysInUnmountedSource);
        Assert.Equal(9, census.CellsWithoutDrawnKey);
        Assert.Equal(9L, census.Counters.CellsWithoutDrawnKey);
        Assert.Equal(0L, census.Counters.CellsKeptForUnmountedArt);
        Assert.Equal(0L, census.Counters.CellsWithoutArtSource);
        Assert.Equal(181_348, census.HiddenUnderDrawnKey);
        // 2,435 pairs of the nine cells and 55 unlisted-key pairs of cells that draw a key.
        Assert.Equal(2_490, census.HiddenWithoutArt);
        Assert.Equal(0, census.Pairs - census.HiddenUnderDrawnKey - census.HiddenWithoutArt);
        Assert.Equal(0, census.KeptInKeptCell);
        Assert.Equal(0, census.KeptKeyInUnmountedSource);
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);

        // The nine cells (recount (a)), with the FormIDs this load gives them (file index 01, file-local).
        uint[] nine =
        [
            0x01052898, 0x01052910, 0x01002FB9, 0x0100307C, 0x01002D75, 0x01002BAC, 0x01002C2E, 0x01002C6F,
            0x01002CF2
        ];
        var nineSet = nine.ToHashSet();
        var ninePairs = nine.Sum(id =>
            Assert.IsType<uint[]>(CombinedObjectRetailSupport.RequireXcriCell(records, id).CombinedReferenceFormIds)
                .Length);
        Assert.Equal(2_435, ninePairs);

        // The independent raw-record recount tested global existence, not ownership by the XCRI listing cell.
        var nineReferences = nine.SelectMany(id =>
            Assert.IsType<uint[]>(CombinedObjectRetailSupport.RequireXcriCell(records, id).CombinedReferenceFormIds))
            .ToArray();
        var nineReferenceSet = nineReferences.ToHashSet();
        var globallyPresent = records.Cells.SelectMany(cell => cell.PlacedObjects)
            .Where(placement => nineReferenceSet.Contains(placement.FormId))
            .Select(placement => placement.FormId)
            .ToHashSet();
        Assert.Equal(new uint[] { 0x01007D0B, 0x01007D0C, 0x01007D0D, 0x01007D0E, 0x01007D0F, 0x01007DCD },
            globallyPresent.Order().ToArray());
        Assert.Equal(2_429, nineReferences.Count(reference => !globallyPresent.Contains(reference)));

        // Raw REFR 01007DCD at offset 18,693,505 is in GRUP 0100303E (4,15), matching its DATA X/Y.
        // Both cells list it in XCRI, but that does not create a second placement in 0100307C (3,18).
        var owningCell = CombinedObjectRetailSupport.RequireXcriCell(records, 0x0100303E);
        var listingCell = CombinedObjectRetailSupport.RequireXcriCell(records, 0x0100307C);
        Assert.Single(owningCell.PlacedObjects, placement => placement.FormId == 0x01007DCD);
        Assert.Contains(0x01007DCDu, Assert.IsType<uint[]>(owningCell.CombinedReferenceFormIds));
        Assert.Contains(0x01007DCDu, Assert.IsType<uint[]>(listingCell.CombinedReferenceFormIds));
        Assert.DoesNotContain(listingCell.PlacedObjects, placement => placement.FormId == 0x01007DCD);
        Assert.Contains((0x0100307Cu, 0x01007DCDu), census.AbsentReferences);
        Assert.Equal(2_430, census.AbsentReferences.Count(absent => nineSet.Contains(absent.Cell)));
        Assert.Equal(5, nine.Sum(id => census.PlacementsHiddenByCell.GetValueOrDefault(id)));
        Assert.Equal(ninePairs, 2_430 + nine.Sum(id => census.PlacementsHiddenByCell.GetValueOrDefault(id)));
    }

    private static HashSet<string> ReadPrecombinedNames(string archivePath)
    {
        using var archive = ArchiveReader.Open(archivePath);
        return archive.EnumerateFilePaths()
            .Select(path => path.Replace('/', '\\').ToLowerInvariant())
            .Where(path => path.StartsWith(PrecombinedFolder, StringComparison.Ordinal) &&
                           path.EndsWith("_oc.nif", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string MeshName(string precombinedPath)
    {
        return (@"meshes\" + precombinedPath).ToLowerInvariant();
    }
}
