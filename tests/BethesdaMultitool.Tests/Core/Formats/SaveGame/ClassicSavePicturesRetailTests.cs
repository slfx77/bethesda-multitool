using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check of every classic save picture on the machine: Arena's four Steam saves, the
///     staged Daggerfall saves (the Steam build's and the October 1996 demo's six), the staged Battlespire save and the
///     staged Fallout 1 and 2 saves, against an independent reader.
/// </summary>
/// <remarks>
///     The expected pictures were drawn outside the app on December 17, 2026 by
///     <c>TestOutput/matrix-plan-20261116/CLASSIC-SAVE-PICTURES/oracle/pictures.py</c> (<c>pictures.txt</c> beside it),
///     written from the game programs' own reads (<c>read/notes.txt</c>), not from the C# readers: the SHA-256 is over
///     the picture's RGB rows. The pixel checks pin the entries where Fallout's screen palette differs from its sprite
///     palette: index 255 and the alarm show white in a sprite, and the program shows them black and red 4 of 63.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicSavePicturesRetailTests
{
    private const string Daggerfall = @"Builds\The Elder Scrolls II - Daggerfall (";
    private const string Fallout1Slot = @"Builds\Fallout (2023-6-13, Steam - Final)\DATA\SAVEGAME\SLOT01";
    private const string Fallout2Slot = @"Builds\Fallout 2 (2022-7-1, Steam - Final)\data\SAVEGAME\SLOT01";

    [Theory]
    [InlineData(Daggerfall + @"2026-8-31, Steam - Final)\DF\DAGGER\SAVE0", 80, 50,
        "54159d331efd103a075b3c651efbccc8ec058a7fa04624febefa2f3c8f40622a")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE0", 80, 50,
        "20d5e6dc2c3c3cd846b55d634a415242b1677bbcf69bf0329521d3a25027ce51")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE1", 80, 50,
        "8a5697c41fff1224c6070c90f141454a3381ea1a4dbf35e651eddb0693ac5c14")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE2", 80, 50,
        "c260cdfcc8e03c4209342a8bc497934d744cf4338b2e4f16810e7d75a2f2f351")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE3", 80, 50,
        "eeead6111a14a4de4226c89d3d7dc3c6ae3cb7620174fe5e9e7c13b6f9ba55ac")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE4", 80, 50,
        "011bc41a351d356fba76d0927fd85f4af474a7b7ff88dfbc7a0c8a4276fd3858")]
    [InlineData(Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE5", 80, 50,
        "0659c98767c90a3da4f02acc3285da26571149ecd73501914179bf75fc95f6d4")]
    [InlineData(@"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)\SAVE0", 80, 50,
        "77b1b1a6fe122f47103acaaae7c93c61761151748c466ec000c2d711399f69e5")]
    [InlineData(Fallout1Slot, 224, 133, "de658d480b90ef58b1072ffe4702f14e99bb33ac1d9fcc114af064148354d18a")]
    [InlineData(Fallout2Slot, 223, 132, "903900a3b165c003cbd9b8029722a5c8c6f4467ca27021d674f9fd8e89bf64bd")]
    public void EveryStagedSavesPictureIsTheOneTheIndependentReaderDraws(string slot, int width, int height,
        string sha256)
    {
        ArgumentNullException.ThrowIfNull(slot);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(slot);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(slot));

        var picture = ClassicSaveDetails.TryRead(folder!)?.Picture;

        Assert.NotNull(picture);
        Assert.Equal((width, height), (picture.Width, picture.Height));
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(picture.Rgb)));
    }

    [Theory]
    [InlineData("SAVEGAME.00", "3e118455f91fd650a6295e08c05f59ffd1ad7345b223a9a55c20918d639981fb")]
    [InlineData("SAVEGAME.01", "403faef027671cafd86c2a268ea6c8a8afcd0a77849b5f721a50ec34b0556cdd")]
    [InlineData("SAVEGAME.02", "acfa8b05cbb149d7145f94e864153daa7d0cae6ddb274432f3683fe58c2ef66a")]
    [InlineData("SAVEGAME.03", "7ed54c8d78e6dc7c3464bffbf8b9c785dda7eedb1eb4da49b769d9d9fef7dac5")]
    public void EveryArenaSavesScreenIsTheOneTheIndependentReaderDraws(string name, string sha256)
    {
        ArgumentNullException.ThrowIfNull(name);
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, "Arena's Steam install is not on this machine.");

        var picture = ClassicSaveDetails.TryRead(Path.Combine(root!, name))?.Picture;

        Assert.NotNull(picture);
        Assert.Equal((320, 200), (picture.Width, picture.Height));
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(picture.Rgb)));
    }

    [Theory]
    [InlineData(Fallout1Slot, 223, 0, 0, 0, 0)] // index 255: the loader's black
    [InlineData(Fallout1Slot, 223, 1, 0, 0, 0)] // index 0
    [InlineData(Fallout1Slot, 223, 19, 16, 0, 0)] // index 254: the alarm's first step, red 4 of 63
    [InlineData(Fallout1Slot, 0, 132, 52, 44, 32)] // index 252, shoreline, in the last row Fallout 1 shows
    [InlineData(Fallout2Slot, 77, 24, 69, 0, 0)] // index 243, fast fire's first color
    public void TheCycledAndSentinelEntriesShowAsTheProgramSetsThem(string slot, int x, int y, byte red, byte green,
        byte blue)
    {
        ArgumentNullException.ThrowIfNull(slot);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(slot);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(slot));

        var picture = ClassicSaveDetails.TryRead(folder!)?.Picture;

        Assert.NotNull(picture);
        var at = (y * picture.Width + x) * 3;
        Assert.Equal((red, green, blue), (picture.Rgb[at], picture.Rgb[at + 1], picture.Rgb[at + 2]));
    }

    [Fact]
    public void ASlotWithNoInstallBesideItHasNoPictureAndSaysWhy()
    {
        const string slot = Daggerfall + @"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE3\SAVE1";
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(slot);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(slot));
        Assert.True(File.Exists(Path.Combine(folder!, "IMAGE.RAW")));

        var details = ClassicSaveDetails.TryRead(folder!);

        Assert.NotNull(details);
        Assert.Null(details.Picture);
        Assert.Contains(details.Fields, static field => field is { Section: "Reader", Name: "Picture" });
    }
}
