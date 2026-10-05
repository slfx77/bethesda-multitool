using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>
///     The two hashed retail pairs from Fallout - Voices1.bsa (Shared docs/m5-lip-clock-binding.md:10-26) against the
///     documented clock (:89-92). Pairs are identified by member hashes, never by the archive's own hash.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class LipSpeechRetailTests
{
    /// <summary>The documented master value of fSpeechDelay (GMST 00056E31).</summary>
    private const float MasterSpeechDelay = 0.17f;

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public LipSpeechRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     Each pair decodes to the documented rows and start, its last speech row is the documented one, and the
    ///     schedule gives the documented A and endpoint. The Ogg container's final granule equals the frame count the
    ///     spec's ffmpeg decode reports. As a calibration only (the spec says endpoint correlation proves nothing on
    ///     its own), the last speech row ends within 50 ms of the audio, while the gross wrong readings miss by more
    ///     than 130 ms on both pairs.
    /// </summary>
    [Theory]
    [InlineData(@"sound\voice\falloutnv.esm\maleuniquemrnewvegas\radionewvegas_rnvnewsintro_0014dfb7_1",
        "96812756df0ae03c6cbdbbbd094ed97c7792011865b6ca95ee817e79f4ab5586",
        "2fa07ec6aab5d8c5995a32779f90b0dd1ba868a965531cccf3b5e36e15e8dfe6", 124, -5, 83, 336, 2.630667, 62855L)]
    [InlineData(@"sound\voice\falloutnv.esm\maleuniquecraigboone\vdialoguec_craigboonewantm_00096530_1",
        "ef5a3c87fbde19dd8f66f6ba5fac56f2e04ea502ec6843794bd16547a05acff8",
        "16b5776f527b3e71ed5498f782464ae543fbe9642b5fa5107dd0f2d41772828b", 192, -4, 172, 303, 5.597000, 135159L)]
    public void HashedPairReproducesTheDocumentedClock(string stem, string lipSha256, string oggSha256, int rows, int start,
        int lastSpeechRow, int audioDelayMilliseconds, double endpoint, long audioFrames)
    {
        var archive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Voices1.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Voices1.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Fallout - Voices1.bsa"));
        byte[] lip;
        byte[] ogg;
        using (var extractor = new BsaExtractor(archive))
        {
            lip = Extract(extractor, stem + ".lip");
            ogg = Extract(extractor, stem + ".ogg");
        }

        Assert.Equal(lipSha256, Convert.ToHexStringLower(SHA256.HashData(lip)));
        Assert.Equal(oggSha256, Convert.ToHexStringLower(SHA256.HashData(ogg)));
        var timeline = LipDecoder.Decode(lip, TestContext.Current.CancellationToken);
        Assert.Equal(rows, timeline.FrameCount);
        Assert.Equal(start, timeline.StartingFrame);
        Assert.Equal(lastSpeechRow, LastPhonemeActivityRow(timeline));

        var schedule = LipSpeechSchedule.Create(timeline, MasterSpeechDelay, TestContext.Current.CancellationToken);
        Assert.Equal(audioDelayMilliseconds, schedule.AudioDelayMilliseconds);
        var documented = schedule.GetRowEndpointSeconds(lastSpeechRow);
        Assert.InRange(documented, endpoint - 1e-6, endpoint + 1e-6);

        var (frames, sampleRate, channels) = VorbisFacts(ogg);
        Assert.Equal(audioFrames, frames);
        Assert.Equal(24000, sampleRate);
        Assert.Equal(1, channels);
        var audioSeconds = frames / (double)sampleRate;
        Assert.InRange(documented - audioSeconds, -0.05, 0.05);
        var staticZero = LipSpeechSchedule.Create(timeline, 0f, TestContext.Current.CancellationToken);
        var appliedTwice = LipSpeechSchedule.Create(timeline, 2 * MasterSpeechDelay, TestContext.Current.CancellationToken);
        Assert.NotInRange(staticZero.GetRowEndpointSeconds(lastSpeechRow) - audioSeconds, -0.13, 0.13);
        Assert.NotInRange(appliedTwice.GetRowEndpointSeconds(lastSpeechRow) - audioSeconds, -0.13, 0.13);
        // The frame-number reading treats row j as frame s + j, which is row j + s of the grid.
        Assert.NotInRange(schedule.GetRowEndpointSeconds(lastSpeechRow + start) - audioSeconds, -0.13, 0.13);
    }

    /// <summary>Extracts one member by its archive path.</summary>
    private static byte[] Extract(BsaExtractor extractor, string path)
    {
        var record = extractor.Archive.FindFile(path);
        Assert.NotNull(record);
        return extractor.ExtractFile(record);
    }

    /// <summary>The last row whose phonemes carry any activity above 0.001, as the spec's oracle counts it.</summary>
    private static int LastPhonemeActivityRow(LipTimeline timeline)
    {
        var last = -1;
        for (var row = 0; row < timeline.FrameCount; row++)
        {
            for (var channel = 0; channel < LipSpeechSchedule.PhonemeChannelCount; channel++)
            {
                if (Math.Abs(timeline.GetValue(row, channel)) > 0.001f)
                {
                    last = row;
                    break;
                }
            }
        }

        return last;
    }

    /// <summary>Walks the Ogg pages exactly; returns the final granule position and the Vorbis identification fields.</summary>
    private static (long Frames, int SampleRate, int Channels) VorbisFacts(byte[] ogg)
    {
        var position = 0;
        var frames = -1L;
        var sampleRate = 0;
        var channels = 0;
        while (position < ogg.Length)
        {
            Assert.True(ogg.AsSpan(position, 4).SequenceEqual("OggS"u8), $"Ogg page sync lost at byte {position}.");
            var granule = BinaryPrimitives.ReadInt64LittleEndian(ogg.AsSpan(position + 6));
            var segments = ogg[position + 26];
            var body = position + 27 + segments;
            var length = 0;
            for (var index = 0; index < segments; index++)
            {
                length += ogg[position + 27 + index];
            }

            if (position == 0)
            {
                var packet = ogg.AsSpan(body, length);
                Assert.True(packet[..7].SequenceEqual("\u0001vorbis"u8), "The first packet is not a Vorbis identification header.");
                channels = packet[11];
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(packet[12..]);
            }

            if (granule != -1)
            {
                frames = granule;
            }

            position = body + length;
        }

        Assert.Equal(ogg.Length, position);
        return (frames, sampleRate, channels);
    }
}
