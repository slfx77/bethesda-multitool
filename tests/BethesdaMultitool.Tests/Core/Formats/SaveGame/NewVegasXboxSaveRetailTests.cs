using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that the save reader reads the New Vegas Xbox 360 prototype saves of
///     <c>Sample/Saves</c> and the February 2011 build's own save (STFS packages holding Savegame.dat) as an
///     independent reader does: header, location table, global data counts, every changed form, the FormID array and
///     the visited worldspaces.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/NV-X360-SAVES/oracle</c>):
///     <c>nv_saves.py</c> reassembles Savegame.dat block by block from the STFS package (two hash blocks after every
///     170 data blocks), reads the little-endian header and location table, and walks global data table 1 to the
///     changed forms, the changed forms to table 2, table 2 to the FormID array and the visited worldspaces to the
///     next table. It reads 7 of the 14 saves end to end; the other 7 are refused there (a damaged file table, a
///     file not stored in consecutive blocks, or a walk that does not meet its table), and this test does not use
///     them. Of the February 2011 build's nine saves only Save 24 is a package at all (the other eight hold no save
///     magic anywhere); it is read in the final layout, with a 64-byte language word after the version and an empty
///     player name stored as its length and one bar. A row's digests: SHA-256 over every changed form in order (its
///     3-byte ref, flags as little-endian u32, type, version, data length as little-endian u32, data) and over the
///     FormID array's entries as little-endian u32. The player's name is neither read nor pinned; a save is found by
///     its number.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasXboxSaveRetailTests
{
    private const string February2011Saves =
        @"Builds\Fallout - New Vegas (2011-2-15, X360 - Prototype)\FalloutNV\Saves";

    /// <summary>Each save the independent reader reads end to end gives its header, tables and forms.</summary>
    /// <param name="number">The save's number (its file name starts "Save n - ").</param>
    /// <param name="plugin">The one plugin the save names (the master's name changed between prototypes).</param>
    /// <param name="level">The player's level.</param>
    /// <param name="cell">The cell the save was made in.</param>
    /// <param name="status">The karma title.</param>
    /// <param name="time">The play time as stored.</param>
    /// <param name="table">The location table: five offsets, then table 1, table 2 and changed form counts.</param>
    /// <param name="census">Changed forms per type.</param>
    /// <param name="forms">The changed forms' digest.</param>
    /// <param name="ids">The FormID array's length.</param>
    /// <param name="idDigest">The FormID array's digest.</param>
    /// <param name="worlds">The visited worldspaces.</param>
    [Theory]
    [InlineData(8, "Fallout3.esm", 16, "The Strip", "Strider of the Wastes", "001.30.41",
        "1194842 1214242 442603 453077 1194834 12 1 2527",
        "0 656, 1 960, 2 199, 7 120, 8 221, 9 98, 10 266, 31 2, 33 1, 34 3, 43 1",
        "e73b95492f8c910e72220de7e247efe8191fa9c91e11741d795c8e0817ee4f3d",
        4_846, "9c8cf780d6114810b8d06a14fe139a2492207fff7cd230e389f3b018341da92b",
        "0x000DA726 0x0010B96F")]
    [InlineData(13, "Fallout3.esm", 1, "Mojave Wasteland", "Drifter", "000.57.11",
        "1372422 1389870 442590 444489 1372414 12 1 1979",
        "0 345, 1 1132, 2 177, 7 86, 8 103, 9 133, 10 1, 32 1, 33 1",
        "8076796bc2370e73c6c02d882cc701b3e8ddeff7d23ea888e50049c3b48c2f56",
        4_359, "12f08501d15f49e6337e541ca7c8ed01a2a0ca673297de127c37ba924da16f87",
        "0x000DA726")]
    [InlineData(17, "Fallout3.esm", 2, "REPCON Basement", "Renegade", "006.03.13",
        "1719395 1756911 442595 447332 1719387 12 1 5175",
        "0 2388, 1 1467, 2 341, 7 446, 8 270, 9 135, 10 118, 11 2, 13 1, 31 2, 32 2, 33 1, 34 2",
        "60d4f69485b8626643c706b8aac1279465317ba4fd590e7f4b493e634ca68b56",
        9_376, "7e9224608963f38b70dde82b59dd8db772372bc6034a3a091644800b572428ee",
        "0x000DA726")]
    [InlineData(18, "Fallout3.esm", 4, "Vault 11 Lower Level", "Wanderer", "008.14.38",
        "1934353 1978265 442600 458709 1934345 12 1 6347",
        "0 3236, 1 1485, 2 421, 4 4, 7 548, 8 383, 9 135, 10 118, 11 3, 13 1, 31 4, 32 4, 33 1, 34 4",
        "c210f4e437c94bec364098c993c6150cc6b94a220b376ca5f6122ada7f5c7970",
        10_975, "b8887a0c7e68ca48ca0bfbb63b4f543510ca413251187ec6e64fd035d23246db",
        "0x000DA726")]
    [InlineData(19, "Fallout3.esm", 6, "The Tops Casino Main Floor", "Adventurer", "000.44.07",
        "1592572 1619104 442609 444519 1592564 12 1 3472",
        "0 1037, 1 1534, 2 221, 4 3, 7 321, 8 95, 9 137, 10 118, 11 2, 33 1, 34 3",
        "2298d98acd858a85eb6c4a6c936eeb98d19753fe58fa987be1f5c70683b23813",
        6_627, "1a14855f7d092bdd98902507153ed5735bbf61b3b4afb150e915fddd71e8cda6",
        "0x000DA726 0x0012D94D 0x0010BEEA 0x0010B96F")]
    [InlineData(20, "FalloutNV.esm", 1, "Mojave Wasteland", "Drifter", "000.09.40",
        "1224929 1241857 442597 444550 1224921 12 1 1983",
        "0 263, 1 1341, 2 185, 7 7, 8 43, 9 142, 10 1, 33 1",
        "39e77f22a96740c78ac8f419095f64a0b05d9451a2bb8f954096ddd59d8637c9",
        4_230, "6b002947cd87c2d59848c2f20ab97e12e36db70673466e2aebed6240a94c7c2e",
        "")]
    [InlineData(22, "FalloutNV.esm", 1, "Crimson Caravan Main Office", "Drifter", "000.21.22",
        "1290665 1311313 442608 444565 1290657 12 1 2530",
        "0 523, 1 1399, 2 233, 7 145, 8 85, 9 142, 10 1, 33 1, 43 1",
        "a5194b4042c30e2e6fbbf37c0062f11e6dd855bedb01c24e51ded66171fb5706",
        5_159, "91366560a1f94ed54872bb4d1f6f253d801c2f70a56a9610138313213a585605",
        "0x000DA726")]
    public void EverySaveTheOracleReadsWholeParsesAsItReadsIt(int number, string plugin, int level, string cell,
        string status, string time, string table, string census, string forms, int ids, string idDigest, string worlds)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory("Saves");
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("Sample/Saves"));
        var path = Assert.Single(Directory.GetFiles(folder!,
            string.Create(CultureInfo.InvariantCulture, $"Save {number} - *.fxs")));

        var save = SaveFileParser.Parse(File.ReadAllBytes(path));

        Assert.Null(save.Damage);
        var header = save.Header;
        Assert.Equal((48u, 512u, 288u, (uint)number, (uint)level, cell, status, time, (byte)21),
            (header.Version, header.ScreenshotWidth, header.ScreenshotHeight, header.SaveNumber, header.PlayerLevel,
                header.PlayerCell, header.PlayerStatus, header.SaveDuration, header.FormVersion));
        Assert.Equal(plugin, Assert.Single(header.Plugins));
        AssertTablesAndForms(save, table, census, forms, ids, idDigest, worlds);
    }

    /// <summary>
    ///     The February 2011 build's one whole save is in the final layout: a language word, form version 27 and five
    ///     plugins, the Dead Money and Honest Hearts masters under their working names among them.
    /// </summary>
    [Fact]
    public void TheFebruary2011BuildsSaveParsesAsTheOracleReadsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(February2011Saves);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("the February 2011 build's Saves folder"));
        var path = Assert.Single(Directory.GetFiles(folder!, "Save 24 *.fos"));

        var save = SaveFileParser.Parse(File.ReadAllBytes(path));

        Assert.Null(save.Damage);
        var header = save.Header;
        Assert.Equal((48u, "ENGLISH", 432u, 324u, 5u, 1u, "Sierra Madre Lobby", "Drifter", "000.05.47", (byte)27),
            (header.Version, header.Language, header.ScreenshotWidth, header.ScreenshotHeight, header.SaveNumber,
                header.PlayerLevel, header.PlayerCell, header.PlayerStatus, header.SaveDuration, header.FormVersion));
        Assert.Equal(["FalloutNV.esm", "HonestHearts.esm", "DeadMansHand.esm", "update.esp", "RZingler_NVDLC01.esp"],
            header.Plugins);
        AssertTablesAndForms(save, "1290482 1307650 420270 422561 1290474 12 1 2711",
            "0 77, 1 1807, 2 484, 7 1, 8 8, 9 328, 13 4, 32 1, 50 1",
            "3e46544730c0ca8cc6ceda5d72d9a10071e23ac124a75b698d851923746c014f", 4290,
            "38e18bcf262781f94d5f5c667489e0253b933bd54d448e3bb63af9fb76244c03", "");
    }

    private static void AssertTablesAndForms(SaveFile save, string table, string census, string forms, int ids,
        string idDigest, string worlds)
    {
        var located = save.LocationTable;
        uint[] values =
        [
            located.RefIdArrayCountOffset, located.UnknownTableOffset, located.GlobalDataTable1Offset,
            located.ChangedFormsOffset, located.GlobalDataTable2Offset, located.GlobalDataTable1Count,
            located.GlobalDataTable2Count, located.ChangedFormsCount
        ];
        Assert.Equal(table,
            string.Join(' ', values.Select(static value => value.ToString(CultureInfo.InvariantCulture))));
        Assert.Equal((12, 1), (save.GlobalData1.Count, save.GlobalData2.Count));

        Assert.Equal(census, string.Join(", ", save.ChangedForms.GroupBy(static form => form.ChangeType)
            .OrderBy(static group => group.Key)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} {group.Count()}"))));
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var head = new byte[13];
        foreach (var form in save.ChangedForms)
        {
            head[0] = (byte)(form.RefId.Raw >> 16);
            head[1] = (byte)(form.RefId.Raw >> 8);
            head[2] = (byte)form.RefId.Raw;
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(3), form.ChangeFlags);
            head[7] = form.ChangeType;
            head[8] = form.Version;
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(9), (uint)form.Data.Length);
            digest.AppendData(head);
            digest.AppendData(form.Data);
        }

        Assert.Equal(forms, Convert.ToHexStringLower(digest.GetHashAndReset()));
        var array = new byte[save.FormIdArray.Count * 4];
        for (var index = 0; index < save.FormIdArray.Count; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(index * 4), save.FormIdArray[index]);
        }

        Assert.Equal((ids, idDigest), (save.FormIdArray.Count, Convert.ToHexStringLower(SHA256.HashData(array))));
        Assert.Equal(worlds, string.Join(' ', save.VisitedWorldspaces.Select(static world =>
            "0x" + world.ToString("X8", CultureInfo.InvariantCulture))));
    }
}
