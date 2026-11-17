using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the sequences and rates each game's decoder emits for its retail files,
///     through <c>sprite render</c>'s own decode (<see cref="SpriteRenderPipeline.Decode" />). The FRM rates are
///     checked against the header bytes read independently of the FRM reader; the Daggerfall and Battlespire run
///     lengths against the reader's own records and images (the frame count the design's census read at a TEXTURE
///     record header's +20 is an inferred layout, so nothing here asserts it).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class SpriteAnimationRetailTests
{
    /// <summary>TEXTURE.176's seven records' periods at descriptor +0x16, as the reviewer measured them.</summary>
    private static readonly int[] Texture176Periods = [142, 142, 157, 142, 157, 514, 228];

    /// <summary>FIRE10.BSI, the first animated BSI.BSA entry: one image of 12 frames (reviewer-measured).</summary>
    private static readonly int[] Fire10Frames = [12];

    private static readonly int[] Fire10Periods = [71];

    /// <summary>
    ///     HANPWRAB.FRM stores 10 frames per second and 8 frames per direction; HANPWRBD.FRM stores 0 (the engine's
    ///     default) and 22 (both measured by the design's census of critter.dat). Both play 100 ms a frame: the stored
    ///     10, and the game's default 10 for a stored 0 (re-pinned by SPRITE-RATES, which read the default and the
    ///     whole-millisecond delay from the programs; the stored words did not change), and every playable sequence is
    ///     one direction run of the stored length.
    /// </summary>
    /// <param name="entry">The FRM's path in critter.dat.</param>
    /// <param name="storedFramesPerSecond">The measured fps word.</param>
    /// <param name="framesPerDirection">The measured frames-per-direction word.</param>
    [Theory]
    [InlineData(@"art\critters\HANPWRAB.FRM", 10, 8)]
    [InlineData(@"art\critters\HANPWRBD.FRM", 0, 22)]
    public void AFallout2CritterWaitsItsStoredRateOrTheGamesDefault(string entry, int storedFramesPerSecond,
        int framesPerDirection)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Fallout2();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout 2"));
        var critter = Path.Combine(root, "critter.dat");
        Assert.SkipWhen(!File.Exists(critter), RealAssetPaths.SkipMessage(critter));

        byte[]? bytes;
        using (var archive = ArchiveReader.Open(critter))
        {
            bytes = archive.ReadFile(entry);
        }

        Assert.NotNull(bytes);
        Assert.Equal(storedFramesPerSecond, BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4)));
        Assert.Equal(framesPerDirection, BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(8)));

        var animation = SpriteRenderPipeline.Decode(critter, entry).Animation;

        Assert.NotNull(animation);
        var expectedSource = storedFramesPerSecond == 0
            ? SpriteRateSource.EngineDefault
            : SpriteRateSource.Stored;
        Assert.Equal(new SpriteFrameRate(10, 100, expectedSource, 0, 1_000_000), animation.Rate);
        Assert.Equal(SpriteFramePlacement.BottomCenter, animation.Placement);
        var playable = animation.Sequences.Where(static sequence => sequence.Frames.Count > 1).ToArray();
        Assert.NotEmpty(playable);
        Assert.All(playable, sequence =>
        {
            Assert.Equal(SpriteSequenceKind.Direction, sequence.Key.Kind);
            Assert.Equal(framesPerDirection, sequence.Frames.Count);
        });
    }

    /// <summary>
    ///     TEXTURE.176 plays one sequence per record of two or more frames, each as long as the reader's record, with
    ///     the stored offsets; each plays its record's stored period (the seven measured values, read here by the
    ///     tree's reader) in units of FALL.EXE's game timer, P x 46,871 x 10^7 / 45,937,500 ticks a frame (re-pinned
    ///     by SPRITE-RATES: the timer was read, so the rates changed; the seven periods did not).
    /// </summary>
    [Fact]
    public void ADaggerfallTextureSetPlaysOneSequencePerAnimatedRecord()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var path = Path.Combine(arena2, "TEXTURE.176");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(path));

        var records = DaggerfallTextureFile.Parse(File.ReadAllBytes(path), "TEXTURE.176").Records
            .Where(static record => record.Frames.Count > 1)
            .ToArray();
        var animation = SpriteRenderPipeline.Decode(path, null).Animation;

        Assert.Equal(Texture176Periods, records.Select(static record => record.Header.FramePeriod));
        Assert.NotNull(animation);
        Assert.Equal(SpriteFramePlacement.StoredOffsets, animation.Placement);
        var playable = animation.Sequences.Where(static sequence => sequence.Frames.Count > 1).ToArray();
        Assert.Equal(records.Length, playable.Length);
        foreach (var record in records)
        {
            var sequence = Assert.Single(playable, candidate =>
                candidate.Key == new SpriteSequenceKey(SpriteSequenceKind.Record, record.Index, 0, null));
            Assert.Equal(record.Frames.Count, sequence.Frames.Count);
            Assert.Equal(
                SpriteFrameRate.Ticks(record.Header.FramePeriod * 46_871L * 10_000_000 / 45_937_500,
                    SpriteRateSource.GameTimerPeriod, record.Header.FramePeriod),
                sequence.Rate);
        }
    }

    /// <summary>An Arena creature walk (CFA) and a flat animation (DFA) each play as one run of every frame.</summary>
    /// <param name="fileName">The entry, loose beside GLOBAL.BSA when there is one (loose shadows the archive).</param>
    [Theory]
    [InlineData("01BARWLK.CFA")]
    [InlineData("BRAZIER.DFA")]
    public void AnArenaAnimationIsOneWholeRun(string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        var loose = Path.Combine(root, fileName);
        var decoded = File.Exists(loose)
            ? SpriteRenderPipeline.Decode(loose, null)
            : SpriteRenderPipeline.Decode(Path.Combine(root, "GLOBAL.BSA"), fileName);

        var animation = decoded.Animation;

        Assert.NotNull(animation);
        var sequence = Assert.Single(animation.Sequences);
        Assert.Equal(SpriteSequenceKind.Whole, sequence.Key.Kind);
        Assert.Equal(Enumerable.Range(0, decoded.Frames.Count), sequence.Frames);
        Assert.Equal(SpriteAnimation.OursUnread, animation.Rate);
        Assert.Equal(SpriteFramePlacement.StoredOffsets, animation.Placement);
    }

    /// <summary>
    ///     The first BSI.BSA entry holding an image of two or more frames (FIRE10.BSI, 12 frames, period 71, by the
    ///     reviewer's count) plays one sequence per such image, each as long as the reader's image and 71 ms a frame,
    ///     its stored period read by the tree's reader.
    /// </summary>
    [Fact]
    public void ABattlespireBsiPlaysOneSequencePerAnimatedImage()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var archivePath = Path.Combine(gameData, "BSI.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage(archivePath));

        string? entryPath = null;
        int[]? animatedImageFrames = null;
        int[]? animatedImagePeriods = null;
        using (var archive = ArchiveReader.Open(archivePath))
        {
            foreach (var entry in archive.ListFiles())
            {
                if (!BsiFile.IsBsiFileName(entry.Name))
                {
                    continue;
                }

                BsiFile file;
                try
                {
                    file = BsiFile.Parse(archive.Extract(entry), entry.Name);
                }
                catch (Exception failure) when (failure is InvalidDataException or NotSupportedException)
                {
                    continue;
                }

                var counts = file.Images.Select(static image => image.Frames.Count).ToArray();
                if (counts.Any(static count => count > 1))
                {
                    entryPath = entry.FullPath;
                    animatedImageFrames = [.. counts.Where(static count => count > 1)];
                    animatedImagePeriods =
                    [
                        .. file.Images.Where(static image => image.Frames.Count > 1)
                            .Select(static image => image.FramePeriod)
                    ];
                    break;
                }
            }
        }

        Assert.NotNull(entryPath);
        Assert.NotNull(animatedImageFrames);
        Assert.NotNull(animatedImagePeriods);
        Assert.EndsWith("FIRE10.BSI", entryPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Fire10Frames, animatedImageFrames);
        Assert.Equal(Fire10Periods, animatedImagePeriods);
        var animation = SpriteRenderPipeline.Decode(archivePath, entryPath).Animation;

        Assert.NotNull(animation);
        var playable = animation.Sequences.Where(static sequence => sequence.Frames.Count > 1).ToArray();
        Assert.All(playable, static sequence => Assert.Equal(SpriteSequenceKind.Image, sequence.Key.Kind));
        Assert.Equal(animatedImageFrames, playable.Select(static sequence => sequence.Frames.Count));
        Assert.Equal(
            animatedImagePeriods.Select(static period => (SpriteFrameRate?)SpriteAnimation.BattlespireRate(period)),
            playable.Select(static sequence => sequence.Rate));
    }
}
