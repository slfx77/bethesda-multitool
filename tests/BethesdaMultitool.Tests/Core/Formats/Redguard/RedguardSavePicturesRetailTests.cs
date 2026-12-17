using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check of the two pictures in both saves of the staged Steam build
///     (<c>SAVEGAME.001</c> and <c>SAVEGAME.002</c>): the <c>THMB</c> thumbnail and the <c>SCRN</c> screen, drawn in
///     the palette <c>WORLD.INI</c> names for the save's world, against an independent reader.
/// </summary>
/// <remarks>
///     The expected pictures were drawn outside the app on December 17, 2026 by
///     <c>TestOutput/matrix-plan-20261116/RG-SAVE-PICTURE/oracle/rg_save_pictures.py</c> (its output beside it):
///     its own section walk, its own <c>WORLD.INI</c> and <c>.COL</c> reads, not the C# readers. The SHA-256 is over
///     the picture's RGB rows. Both saves are world 0 (<c>3DART\sunset.COL</c>) and hold the same pictures. The
///     control: the same thumbnail in world 1's palette (<c>3DART\island.COL</c>) is another picture (b89e482a...), so
///     the palette choice is what the hash pins.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSavePicturesRetailTests
{
    private const string Saves =
        @"Builds\The Elder Scrolls Adventures - Redguard (2026-8-31, Steam - Final)\Redguard\SAVEGAME\";

    private const string ThumbnailSha256 = "040b32b57125438eaa526b2bbe0ee9ac761d093ff604b38d6ffbb0054ca32546";
    private const string ScreenSha256 = "cec9abb7243f43cf9375a4a44def7005f7281f2f537b6648b8dedcc0fd34e7a3";

    [Theory]
    [InlineData("SAVEGAME.001")]
    [InlineData("SAVEGAME.002")]
    public void BothPicturesAreTheOnesTheIndependentReaderDraws(string slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Saves + slot);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Saves + slot));

        var details = ClassicSaveDetails.TryRead(folder!);

        Assert.NotNull(details);
        Assert.DoesNotContain(details.Fields, field => field.Section == "Reader");
        Assert.Equal((256, 192, ThumbnailSha256), Describe(details.Picture));
        Assert.Equal((640, 480, ScreenSha256), Describe(details.Screen));
    }

    [Fact]
    public void TheThumbnailInAnotherWorldsPaletteIsAnotherPicture()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Saves + "SAVEGAME.001");
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Saves + "SAVEGAME.001"));

        var save = RedguardSaveGame.Parse(File.ReadAllBytes(Path.Combine(folder!, RedguardSaveGame.FileName)),
            RedguardSaveGame.FileName);
        Assert.NotNull(save.Thumbnail);
        var island = Path.Combine(folder!, "..", "..", "3DART", "island.COL");
        var other = SaveScreenshot.FromIndices(RedguardSaveGame.ThumbnailWidth, RedguardSaveGame.ThumbnailHeight,
            save.Thumbnail, RedguardSaveGame.ThumbnailWidth, Palette.LoadDaggerfallCol(File.ReadAllBytes(island)));

        Assert.Equal(0, save.World);
        Assert.NotEqual(ThumbnailSha256, Describe(other).Sha256);
    }

    private static (int Width, int Height, string Sha256) Describe(SaveScreenshot? picture)
    {
        Assert.NotNull(picture);
        return (picture.Width, picture.Height, Convert.ToHexStringLower(SHA256.HashData(picture.Rgb)));
    }
}
