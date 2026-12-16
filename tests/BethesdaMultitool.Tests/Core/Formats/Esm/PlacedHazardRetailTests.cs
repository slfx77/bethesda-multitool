using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     Every mine, projectile and hazard the installed masters place, as the app lists them by cell. The figures come
///     from a separate reader of the plugins that shares no code with the app.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public class PlacedHazardRetailTests
{
    [Theory]
    [InlineData("Fallout 3", "PGRE 350",
        "2cc9812beedbfa30313fcde75b9873c709a70a11ae4a35d22483a45f60653e9e")]
    [InlineData("New Vegas", "PGRE 174",
        "84c9fcb4b51b833d61d4ac6ec7dc35533dd334a54d52273ee14ddd79808b7d81")]
    [InlineData("Skyrim", "PGRE 42, PHZD 335",
        "d5e203bbd2ec951dfce9f0917b609c87791a0a2310dec82c534c368842ca3773")]
    [InlineData("Fallout 4", "PGRE 395, PHZD 981, PMIS 1",
        "8f20257cd6e10b53adc323d0c6ce60ccbf87f14a204558f263b7fe76080df964")]
    [InlineData("Fallout 76", "PGRE 118, PHZD 1769, PMIS 1",
        "94656f4708916aeebbfaff0f512d8c82747c0bb125a7b3be07ec04518d37291c")]
    [InlineData("Starfield", "PGRE 1268, PHZD 375",
        "db6e42f50de196d4d85a71508d137cd43108fcecda60718244369a3a83c6ac2c")]
    public async Task EveryMineAndHazard_StandsInItsCellWithItsBaseAndPlace(string game, string kinds, string hash)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Master(game);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(game));
        var records = (await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken)).Records;
        var cells = records.Cells.Concat(records.Worldspaces.SelectMany(w => w.Cells))
            .DistinctBy(c => c.FormId).ToList();

        var placed = cells.SelectMany(c => c.PlacedHazards, (cell, hazard) => (Cell: cell.FormId, Hazard: hazard))
            .OrderBy(p => p.Hazard.FormId).ToList();

        Assert.Equal(kinds, string.Join(", ", placed.GroupBy(p => p.Hazard.RecordType).OrderBy(g => g.Key)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count()}"))));
        Assert.Equal(hash, Hash(placed));
        Assert.DoesNotContain(cells, c => c.PlacedObjects.Exists(p => PlacedRecordTypes.IsHazard(p.RecordType)));
    }

    private static string? Master(string game)
    {
        return game switch
        {
            "Fallout 3" => RealAssetPaths.Masters.Fallout3(),
            "New Vegas" => RealAssetPaths.Masters.FalloutNv(),
            "Skyrim" => RealAssetPaths.Masters.Skyrim(),
            "Fallout 4" => RealAssetPaths.Masters.Fallout4(),
            "Fallout 76" => RealAssetPaths.Masters.SeventySix(),
            "Starfield" => RealAssetPaths.Masters.Starfield(),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, null)
        };
    }

    /// <summary>One line each: the cell, the type, its own id, its base and its 24 stored bytes of place.</summary>
    private static string Hash(IEnumerable<(uint Cell, PlacedReference Hazard)> placed)
    {
        var text = string.Join('\n', placed.Select(static p => Line(p.Cell, p.Hazard)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    }

    private static string Line(uint cell, PlacedReference hazard)
    {
        float[] place = [hazard.X, hazard.Y, hazard.Z, hazard.RotX, hazard.RotY, hazard.RotZ];
        var stored = Convert.ToHexString([.. place.SelectMany(BitConverter.GetBytes)]);
        return string.Create(CultureInfo.InvariantCulture,
            $"{cell:X8} {hazard.RecordType} {hazard.FormId:X8} {hazard.BaseFormId:X8} {stored}");
    }
}
