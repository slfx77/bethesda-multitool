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
    ///         every cell 1,539, and the plugin folder with the file index kept in the FormID 0. "Hide every listed
    ///         reference" would also hide the 2 references of keys without a NIF and the 11 unlisted-key references of the
    ///         6 cells that draw no key; "hide only references whose own key is drawn" would keep the 104 R6b 3(b) hides
    ///         too.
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
        Assert.Equal(211_081, census.HiddenUnderDrawnKey);
        Assert.Equal(115, census.UnlistedKeyPairs);
        Assert.Equal(94, census.UnlistedCellKeys.Count);
        Assert.Equal(104, census.HiddenWithoutArt);
        Assert.Equal(11, census.KeptUnlistedKey);
        Assert.Equal(2, census.KeptKeyWithoutModel);
        Assert.Equal(6, census.PairlessKeys.Count(pairless => census.UndrawnKeys.Contains(pairless)));
        // Near misses: "hide every listed reference" also hides 2 + 11; "own key drawn only" keeps the 104 too.
        Assert.Equal(13, census.Pairs - census.HiddenUnderDrawnKey - census.HiddenWithoutArt);
        Assert.Equal(117, census.Pairs - census.HiddenUnderDrawnKey);

        // The policy hides exactly the present, non-exempt references the pairs classify hidden (no DLC exemption count
        // is measured, so none is pinned).
        Assert.Equal(census.PlacementsExpectedHidden, census.PlacementsHidden);
        Assert.Equal(census.PlacementsHiddenWithoutArt, census.Counters.ReferencesHiddenWithoutArt);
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
