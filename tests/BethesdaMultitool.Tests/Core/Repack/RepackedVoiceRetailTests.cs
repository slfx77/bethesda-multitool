using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Repack;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): a repacked New Vegas voice line states the length its XMA2 header gives, which is
///     the length of the PC release's line.
/// </summary>
/// <remarks>
///     Measured December 15, 2026 outside the app (TestOutput/takeover-20261207/evidence/row10-repack-voices1:
///     compare.py and odd2.py) over all 52,647 lines of the Xbox 360 Fallout - Voices1.bsa. 717 of them end in an XMA
///     packet without a frame, and only for those the Ogg file stated 4,672 samples too many.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RepackedVoiceRetailTests
{
    private const string Archive =
        @"Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data\Fallout - Voices1.bsa";

    [Theory]
    [InlineData(@"creatureferalghoul\genericferalghoul_attack_0007ae76_1.xma", 27_176)]
    [InlineData(@"creaturelowintsm\vdialoguej_greeting_0015e476_1.xma", 162_318)] // empty last packet
    [InlineData(@"creatureuniquetabitha\vfreeformb_bmtabithadishhu_000ebe06_2.xma", 63_033)] // the same, stereo
    [InlineData(@"robotprotectron\vfreeformf_vfreeformfreesi_0011f8b3_1.xma", 75_168)] // the same, 48,000 Hz
    [InlineData(@"creatureuniquelily\vnpcfollow_followershired_0015ed82_1.xma", 59_447)]
    public async Task AVoiceLineStatesItsOwnLength(string line, long samples)
    {
        var path = RealAssetPaths.SampleFile(Archive);
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("the Xbox 360 Fallout - Voices1.bsa"));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is not installed.");
        using var archive = ArchiveReader.Open(path);

        var xma = Assert.IsType<byte[]>(archive.ReadFile(@"sound\voice\falloutnv.esm\" + line));
        var result = await XmaOggConverter.ConvertAsync(xma, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Success, result.Notes);
        Assert.Equal(samples, LastPosition(result.OutputData));
    }

    /// <summary>The sample position in the last Ogg page, which a player takes for the length.</summary>
    private static long LastPosition(ReadOnlySpan<byte> ogg)
    {
        return BinaryPrimitives.ReadInt64LittleEndian(ogg[(ogg.LastIndexOf("OggS"u8) + 6)..]);
    }
}
