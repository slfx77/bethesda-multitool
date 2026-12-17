using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that every weapon and armor piece of Starfield.esm is named by its own
///     FULL, never by one of its object templates' (the FULLs between OBTE and the STOP that closes it), as the
///     Records tree and every link show it.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/SF-OWN-NAMES/oracle</c>):
///     <c>sf_names.py</c>, a reader of its own, walks Starfield.esm and resolves each FULL through
///     <c>starfield_en.strings</c> in Starfield - Localization.ba2. Of 406 weapons 382 have a name and 102 end with a
///     template's FULL; of 1,017 armor pieces 846 have a name and 131 end with a template's. The digests are over the
///     sorted lines <c>type|0xFORMID|own name</c>.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldOwnNameRetailTests
{
    private const string WeaponDigest = "6caae77fcb2ab1b5cf92e9066c4ed8a00acb6cedaa3a504b1df7f24c71fcaf84";

    private const string ArmorDigest = "30ff43571109417b579641fadc00d66f6f520c0e7ecc8089aa9dac9dcf4e15f6";

    /// <summary>
    ///     Every weapon and armor piece carries the name the independent reader gives it, the six pinned ones shown
    ///     by that name too.
    /// </summary>
    /// <returns>A task that completes when the master was read.</returns>
    [Fact]
    public async Task EveryWeaponAndArmorPieceKeepsItsOwnName()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Starfield.esm"));

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Starfield, records.Game);

        Assert.Equal((406, 382, WeaponDigest), Census(records, "WEAP"));
        Assert.Equal((1_017, 846, ArmorDigest), Census(records, "ARMO"));
        (uint FormId, string Name)[] pins =
        [
            (0x00000FD6, "Razorback"), (0x00016758, "Cutter"), (0x00028A02, "Grendel"),
            (0x00003A77, "High School Backpack"), (0x00003E90, "Star Roamer"), (0x00026BEF, "Deimos")
        ];
        Assert.All(pins, pin => Assert.Equal(pin.Name, records.FormIdToDisplayName.GetValueOrDefault(pin.FormId)));
    }

    private static (int Records, int Named, string Digest) Census(RecordCollection records, string type)
    {
        var rows = records.GenericRecords.Where(record => record.RecordType == type)
            .OrderBy(record => record.FormId).ToList();
        var lines = rows.Select(record =>
            string.Create(CultureInfo.InvariantCulture, $"{type}|0x{record.FormId:X8}|{record.FullName}"));
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
        return (rows.Count, rows.Count(record => !string.IsNullOrEmpty(record.FullName)), digest);
    }
}
