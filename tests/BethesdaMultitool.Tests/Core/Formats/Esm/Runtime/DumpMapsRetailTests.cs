using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Runtime;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the cells of the New Vegas memory dumps under Sample/MemoryDumps, their nav
///     meshes and their placed references, as the maps and the 3D view take them, against a reader outside the app
///     (cellfields.py, navcount.py and cells.py in TestOutput/matrix-plan-20261116/DUMP-MAPS/oracle, December 15,
///     2026).
/// </summary>
/// <remarks>
///     That reader uses no symbol file and no offset of ours. It finds every TESObjectCELL by the type name the game
///     keeps in memory. The place of the members behind the cell's extra data list comes from the cell's own noise
///     texture, a member with a class table of its own: 100 in 29 of the 32 dumps, 104 in the three of the last build
///     (Fallout_Release_Beta 42 to 44). Eighteen more dumps were taken before the game data was loaded and hold no
///     cells.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpMapsRetailTests
{
    /// <summary>
    ///     Every cell the game's editor id map names is read with the name, flags, water level, world, lighting
    ///     template and its inheritance flags, encounter zone, music, acoustic space and image space the game holds;
    ///     every cell leads to its nav meshes; and every placed object, person, creature and mine of a cell's
    ///     reference list is read with its base, place, turn, scale and cell. Each digest is over one line a record,
    ///     by form id.
    /// </summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="cells">The cells the map names.</param>
    /// <param name="interiors">Those with the interior flag.</param>
    /// <param name="cellDigest">The start of the SHA-256 over the cells' lines.</param>
    /// <param name="meshCells">The cells, named or not, that hold a nav mesh.</param>
    /// <param name="meshes">Their nav meshes.</param>
    /// <param name="meshDigest">The start of the SHA-256 over those cells' lines.</param>
    /// <param name="references">The references of the cells' lists.</param>
    /// <param name="mines">Those that are placed mines (PGRE).</param>
    /// <param name="referenceDigest">The start of the SHA-256 over the references' lines.</param>
    [Theory]
    [InlineData("Fallout_Debug.xex.dmp", 255, 255, "4ab0d90ae9dc5b87", 1, 1, "15fb306981c8da8b", 7567, 17,
        "e118093ef87fcc4a")]
    [InlineData("Fallout_Debug.xex1.dmp", 255, 255, "4ab0d90ae9dc5b87", 1, 1, "15fb306981c8da8b", 7567, 17,
        "edf917a97e4ce76c")]
    [InlineData("Fallout_Debug.xex2.dmp", 258, 258, "88a4477f869b0c82", 1, 1, "15fb306981c8da8b", 7625, 17,
        "073706e02e584b39")]
    [InlineData("Fallout_Release_Beta.xex.dmp", 242, 239, "c71c7c3eb035d45d", 23, 43, "9028d37ab1d1b05f", 11086, 17,
        "02f072d53576f13e")]
    [InlineData("Fallout_Release_Beta.xex1.dmp", 240, 239, "2d52ed2464971983", 12, 32, "ef692a394a324a32", 10015, 20,
        "36df1d160019682b")]
    [InlineData("Fallout_Release_Beta.xex18.dmp", 238, 236, "8bbfba5317207651", 24, 43, "03bd3a504a99b0a9", 8951, 17,
        "cc9d848216e8977a")]
    [InlineData("Fallout_Release_Beta.xex19.dmp", 242, 242, "1176c31adb95275d", 1, 1, "b35306ff07987c74", 6700, 17,
        "5d401af625a77807")]
    [InlineData("Fallout_Release_Beta.xex2.dmp", 239, 239, "aa702e58e9240624", 1, 1, "50ba0b7b2262e030", 7988, 17,
        "a8ff9a1de7db31c8")]
    [InlineData("Fallout_Release_Beta.xex20.dmp", 261, 260, "ca7615975ebcc824", 1, 2, "5b60a24c8eaa89b7", 7757, 17,
        "1e43c177e5703add")]
    [InlineData("Fallout_Release_Beta.xex21.dmp", 298, 291, "6956b6ce34646b80", 29, 45, "e012455375cf534b", 10774,
        17, "05a9e3a53cac8878")]
    [InlineData("Fallout_Release_Beta.xex22.dmp", 330, 330, "70589a841313fb77", 1, 4, "17cc472c2499ac6b", 11229, 18,
        "75857765280e0dfb")]
    [InlineData("Fallout_Release_Beta.xex23.dmp", 357, 357, "287adceadb358417", 0, 0, "e3b0c44298fc1c14", 9449, 17,
        "e06f1a9e40b7c61e")]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 365, 363, "edd15ad7799bb55e", 25, 45, "37547e80857da001", 11142,
        17, "d7d58600ce3221b7")]
    [InlineData("Fallout_Release_Beta.xex25.dmp", 373, 370, "6a9a946ec0da193c", 1, 1, "d2a8ca7e983f4287", 9876, 17,
        "8b4357ddc30b98ad")]
    [InlineData("Fallout_Release_Beta.xex26.dmp", 373, 370, "6a9a946ec0da193c", 1, 1, "d2a8ca7e983f4287", 9868, 17,
        "ace3451dc0ab57b8")]
    [InlineData("Fallout_Release_Beta.xex27.dmp", 379, 373, "7357e2ceb11d33ec", 34, 68, "46734bd70d42908a", 12638,
        21, "f4d50f8075ae47c1")]
    [InlineData("Fallout_Release_Beta.xex28.dmp", 376, 373, "42b0c854d3534c92", 1, 1, "d2a8ca7e983f4287", 10047, 21,
        "06e6e8fd086fa342")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", 375, 373, "12255dc44fae2675", 14, 27, "4728e10af1f7f2f1", 11657,
        21, "d7877b43a7afbe18")]
    [InlineData("Fallout_Release_Beta.xex3.dmp", 231, 229, "eb2ccd5605de09c5", 30, 53, "d323fabeafedaa78", 7374, 17,
        "e3b299bbf047cc91")]
    [InlineData("Fallout_Release_Beta.xex30.dmp", 375, 373, "12255dc44fae2675", 8, 14, "80747cac4c52827e", 11005, 21,
        "e3bf2fda0c56c4c6")]
    [InlineData("Fallout_Release_Beta.xex31.dmp", 375, 373, "bd953627943d5a83", 4, 5, "1370b0ef24894bb2", 10277, 21,
        "607227e12b6ae94f")]
    [InlineData("Fallout_Release_Beta.xex32.dmp", 375, 373, "f61ad2b546c15bc3", 14, 27, "4728e10af1f7f2f1", 11771,
        21, "0d0c592723a9add7")]
    [InlineData("Fallout_Release_Beta.xex39.dmp", 375, 373, "73b45de5a99939a1", 24, 43, "03bd3a504a99b0a9", 12784,
        21, "24a1cf115c8c815b")]
    [InlineData("Fallout_Release_Beta.xex4.dmp", 229, 228, "983b7e7cb7b22302", 27, 58, "06c7e1e95c1ebc74", 7196, 17,
        "ec5aee582d03406a")]
    [InlineData("Fallout_Release_Beta.xex42.dmp", 387, 384, "7623062da3cf00d2", 27, 47, "152bc9a9a9e746e8", 13389,
        17, "06d1c4d0b5722a84")]
    [InlineData("Fallout_Release_Beta.xex43.dmp", 387, 384, "c7005f0bf43d6a43", 35, 72, "d0d420890193deaf", 12739,
        17, "54a12e07c270190f")]
    [InlineData("Fallout_Release_Beta.xex44.dmp", 388, 385, "2172f09f4f9899c1", 25, 44, "da2b8f36adae9c5d", 13078,
        17, "2cd17626a8f2027a")]
    [InlineData("Fallout_Release_Beta.xex5.dmp", 236, 233, "9c68ff81c9702c98", 30, 53, "ae9e7deb89e8a23f", 9861, 17,
        "97d49fd51fa4667c")]
    [InlineData("Fallout_Release_Beta.xex6.dmp", 236, 234, "02e75b24556b5110", 25, 45, "0b7de86c766a3a89", 7858, 17,
        "f36a81127f376b11")]
    [InlineData("Fallout_Release_Beta.xex7.dmp", 236, 234, "02e75b24556b5110", 30, 53, "d323fabeafedaa78", 8324, 17,
        "603dfbec9d9e09a3")]
    [InlineData("Fallout_Release_MemDebug.xex.dmp", 379, 373, "7357e2ceb11d33ec", 32, 67, "80dabb184548e593", 12645,
        21, "710ee7bbaf470980")]
    [InlineData("Jacobstown.dmp", 375, 373, "12255dc44fae2675", 14, 27, "4728e10af1f7f2f1", 11659, 21,
        "7df2df017daa4110")]
    public void TheCellsOfADump_AreReadAsTheGameHoldsThem(string dump, int cells, int interiors, string cellDigest,
        int meshCells, int meshes, string meshDigest, int references, int mines, string referenceDigest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var length = new FileInfo(path!).Length;
        using var mapping = MemoryMappedFile.CreateFromFile(path!, FileMode.Open, null, 0,
            MemoryMappedFileAccess.Read);
        using var accessor = mapping.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        var info = MinidumpParser.Parse(path!);
        Assert.True(info.IsValid);
        var scan = EsmRecordScanner.ScanForRecordsMemoryMapped(accessor, length);
        EsmEditorIdExtractor.ExtractRuntimeEditorIds(accessor, length, info, scan);
        RuntimeBuildOffsets.ApplyDriftCorrection(scan);
        var named = scan.RuntimeEditorIds.Where(static entry => entry.FormType == 0x39).ToList();
        var reader = RuntimeStructReader.CreateWithAutoDetect(accessor, length, info, scan.RuntimeRefrFormEntries,
            cellEntries: named, allEntries: scan.RuntimeEditorIds);

        var read = named.Select(entry => Assert.IsType<CellRecord>(reader.ReadRuntimeCell(entry)))
            .OrderBy(static cell => cell.FormId).ToList();
        Assert.Equal((cells, interiors), (read.Count, read.Count(static cell => cell.IsInterior)));
        Assert.Equal(cellDigest, Digest(read.Select(Line)));

        var enumerator = reader.CreateRuntimeCellEnumerator(scan.PAllFormsVa,
            RuntimeBuildOffsets.ReadRemap(scan.RuntimeEditorIds));
        Assert.NotNull(enumerator);
        var walkable = enumerator!.Enumerate(scan.RuntimeEditorIds, []).Cells.OrderBy(static hit => hit.FormId)
            .Select(hit => (hit.FormId, Meshes: reader.DiscoverNavMeshesForCellVa(hit.CellVa, hit.FormId)))
            .Where(static cell => cell.Meshes.Count > 0).ToList();
        Assert.Equal((meshCells, meshes), (walkable.Count, walkable.Sum(static cell => cell.Meshes.Count)));
        Assert.Equal(meshDigest, Digest(walkable.Select(static cell =>
            Hex(cell.FormId) + ":" + string.Join(',', cell.Meshes.Select(static mesh => mesh.FormId)))));

        // Without the player's own reference, and without what the game made while it ran (no fixed form id).
        var placed = reader.ReadAllRuntimeRefrs(scan.RuntimeRefrFormEntries).Values
            .Where(static reference => reference.Header.FormId is not 0x14 and < 0xFF000000)
            .OrderBy(static reference => reference.Header.FormId).ToList();
        Assert.Equal((references, mines),
            (placed.Count, placed.Count(static reference => reference.Header.RecordType == "PGRE")));
        Assert.Equal(referenceDigest, Digest(placed.Select(Line)));
    }

    /// <summary>One cell, as the outside reader writes the line; an unset form is 0.</summary>
    private static string Line(CellRecord cell)
    {
        return string.Join('|', Hex(cell.FormId), cell.EditorId, cell.FullName, cell.Flags, Bits(cell.WaterHeight),
            cell.WorldspaceFormId ?? 0, cell.LightingTemplateFormId ?? 0, cell.LightingTemplateInheritanceFlags ?? 0,
            cell.EncounterZoneFormId ?? 0, cell.MusicTypeFormId ?? 0, cell.AcousticSpaceFormId ?? 0,
            cell.ImageSpaceFormId ?? 0);
    }

    /// <summary>One placed reference, as the outside reader writes the line.</summary>
    private static string Line(ExtractedRefrRecord reference)
    {
        var place = reference.Position;
        Assert.NotNull(place);
        return string.Join('|', Hex(reference.Header.FormId), reference.Header.RecordType, reference.BaseFormId,
            Bits(place!.X), Bits(place.Y), Bits(place.Z), Bits(place.RotX), Bits(place.RotY), Bits(place.RotZ),
            Bits(reference.Scale), reference.ParentCellFormId ?? 0);
    }

    private static string Hex(uint value)
    {
        return value.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static string Bits(float? value)
    {
        return value is { } set ? Hex(BitConverter.SingleToUInt32Bits(set)) : "";
    }

    private static string Digest(IEnumerable<string> lines)
    {
        var text = string.Concat(lines.Select(static line => line + "\n"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
