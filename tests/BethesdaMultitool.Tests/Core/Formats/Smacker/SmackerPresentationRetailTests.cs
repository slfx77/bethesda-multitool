using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) pins of the presentation each game gives its own movies, on the staged builds and
///     against the Smacker interlace verifier's census (TestOutput/smacker-interlace-re-20261015-verify/out).
///     <list type="bullet">
///         <item>
///             The retail Redguard build: a Disc 2 movie routes to Disc 1's extracted install, whose SYSTEM.INI says
///             <c>smk_interlace=1</c>, so every movie shows black-line interlaced; every odd display row of every frame of
///             A_ruins1 is palette index 0, and the line-doubled near miss differs on every one of its 41 frames (the
///             verifier: 0 of 41 exact for "always line-double").
///         </item>
///         <item>
///             Frame 20 of each of the eleven movies: the display index plane hashes to the buffer RG.EXE's own code left
///             (emulated by the verifier: out/frames/rg_*_f20.npy) under 0x1FE040 with its odd rows at index 0, the value
///             the player's clear leaves where the verifier's 0xEE prefill stood, and under 0x2FE040 as saved. SHA-256 of
///             the raw 640x480 bytes, computed by TestOutput/smacker-presentation-20261016/scratch/frame_buffers2.py; the
///             same buffers' even rows reproduce the ffmpeg MD5s <see cref="SmackerRetailCorpusTests" /> pins for frame 20
///             of A_ruins1 and A_ruins2 (scratch/frame_crosscheck.py).
///         </item>
///         <item>The Steam install's SYSTEM.INI (beside REDGUARD.bin) says 0: line-doubled.</item>
///         <item>
///             The Battlespire CD: its videos route to the batspire install beside them; chop2 (header 2) and the three
///             Y-doubled movies show line-doubled, JUMP and ANCHORS (header 0, 640x480) as stored.
///         </item>
///         <item>
///             The stored discs alone (the corpus's CHDs under ../Media, no install beside them): the Battlespire CD names
///             its game by the batspire install it holds, the Redguard Play disc by Intro.SMK and FindRedguard.exe, with
///             no install in reach, so RG.EXE's missing-key default.
///         </item>
///     </list>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SmackerPresentationRetailTests
{
    private const string SteamRedguard = @"Builds\The Elder Scrolls Adventures - Redguard (2026-8-31, Steam - Final)\Redguard";

    private const string BattlespireCdBuild = "An Elder Scrolls Legend - Battlespire (1997-11-13, PC - Final)";

    private const string BattlespireCdImage = "Elder Scrolls Legend, An - Battlespire (USA).chd";

    private const string RedguardRetailBuild = "The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)";

    private const string RedguardPlayDiscImage =
        @"Disc 2 (Play)\Elder Scrolls Adventures, The - Redguard (USA) (Disc 2) (Play Disc).chd";

    /// <summary>The Battlespire movies GAME.EXE shows line-doubled: chop2 (header 2) and the three of header 4.</summary>
    private static readonly string[] BattlespireDoubled = ["chop2.smk", "female.smk", "male.smk", "story.smk"];

    /// <summary>The Battlespire movies stored at 640x480 with no Y flag, shown as stored.</summary>
    private static readonly string[] BattlespireAsStored = ["ANCHORS.SMK", "JUMP.SMK"];

    /// <summary>
    ///     Per Redguard movie: SHA-256 of frame 20's 640x480 display plane with black lines (RG.EXE under 0x1FE040, odd
    ///     rows at index 0) and line-doubled (RG.EXE under 0x2FE040).
    /// </summary>
    public static TheoryData<string, string, string> FrameTwentyBuffers => new()
    {
        { "A_ruins1.smk", "faf6e92af239ee7902d1618038cfb995922029a447299fa20f907d377b78d60a",
            "f4094f653be9e22b7166a02c68a34aff2e7368607fe299ddd7a8588d0b3aae1d" },
        { "A_ruins2.smk", "551cad3d7ccbee055e038b70ce65c61feb998a1a0e73a081715ec47965663f14",
            "53d513b6e67c405c3ebaef0752ebbaea811efba053d700fdf34cb48a4994ac69" },
        { "B_ruins1.smk", "c691f64e1b88118608ff2619a8e52ae90bd16325a8b146f51b1e26769be24ce6",
            "4c2f66a706179f6548372ae9d54f32a12d5ec97ebaa8481d8a396ee4789d62d2" },
        { "B_ruins2.smk", "0eb8862d28900ac1026cfc656f9247222a26b3f0a0b03ccef41d2c6ad5e2d83f",
            "74713975d5733df0b3432b9aa753b8149d74eff34211277d94527f155a175024" },
        { "C_ruins1.smk", "cdb61cc71191597f5a89e8358b89b7699de387d1137b1dacf104875bcffd6607",
            "e06d14f7838d065f3b87210a0de3c724ff99769c433257a397bc159f7ce6691f" },
        { "C_ruins2.smk", "dc118fa52c3e68c6efb4e36e47d97524b9d611c99bc5012b8655fdfc6d332a75",
            "b9a0126503cf1aaeabd7cded22d624c3286b0ecea6734e7a62c1b9c1b2d1a59f" },
        { "Intro.smk", "2ffa54c91ad33cabada16cbdab19679482466742698081b373312064fd25ef9f",
            "8ca67e929f25ea2a9c1c081f79fbbb4fbc96ec50836b6454c4eda61ed919869e" },
        { "SCENE3.SMK", "dcf6a6b34b4741112555e520b4d9fb30f3d00f710488bace05492d2b9c6613c5",
            "b8fad941d0f54e173778940b069c4e361c0778dd4b3248d64bff2054306b21e2" },
        { "Scene10.smk", "056ecbd37d798eea05ed7e6e38f05252b1b583fdcedeccd954689b7c83c5ade0",
            "9f16fb671b5bed47cc496d94790d0249c00f401350ebb95134a891571f7349d9" },
        { "Scene7.smk", "d78b29833a1023f68d68bed76e619ea01d3679bf3c0374bb2ce51416e00eb09d",
            "253c4b446f6a46a68ce54d4b4b6bc1e60c64889e73005f727137634dbfee2012" },
        { "WIN.SMK", "4853904a90e4fb9fd9de49ffedf50eb0686983dad90fa25cce797a1562bb85f5",
            "a59bace45510fa82476d4e4264be4d200aa9b1c6e15329ba4f2218c2b6561132" }
    };

    /// <summary>
    ///     The retail build routes every Disc 2 movie to Disc 1's extracted install and reads 1 there, naming the file;
    ///     every movie (all eleven are header 2) shows black-line interlaced at 640x480.
    /// </summary>
    [Fact]
    public void RetailDiscTwoReadsDiscOnesSystemIni()
    {
        var disc = Disc2();
        var movies = 0;
        foreach (var path in Directory.EnumerateFiles(disc, "*.smk"))
        {
            var playback = SmackerPlaybackRouting.SelectForFile(path);

            Assert.Equal(SmackerPlayer.Redguard, playback.Player);
            Assert.EndsWith(Path.Combine("Disc 1 (Install)", "extracted", RedguardSystemIni.FileName),
                playback.SystemIniPath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, playback.SmkInterlace);
            var header = Header(path);
            Assert.Equal(SmackerFile.FlagYInterlaced, SmackerFile.ReadFlags(header) & SmackerFile.YFlagsMask);
            var presentation = SmackerPresentation.Resolve(playback, SmackerFile.ReadFlags(header));
            Assert.Equal(SmackerDisplayMode.BlackLineInterlaced, presentation.Mode);
            Assert.Equal(480, presentation.DisplayHeight(BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8))));
            movies++;
        }

        Assert.Equal(11, movies);
    }

    /// <summary>
    ///     Every frame of A_ruins1 as the retail install shows it: every odd display row is palette index 0, and the
    ///     line-doubled picture differs from it on every one of the 41 frames.
    /// </summary>
    [Fact]
    public void RetailFramesHaveEveryOddRowAtIndexZero()
    {
        var path = Path.Combine(Disc2(), "A_ruins1.smk");
        var file = SmackerFile.Parse(File.ReadAllBytes(path), "A_ruins1.smk");
        var presentation = SmackerPresentation.Resolve(SmackerPlaybackRouting.SelectForFile(path), file.Flags);
        var decoder = new SmackerVideoDecoder(file);
        var differFromDoubled = 0;

        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            decoder.DecodeNext();
            var stored = decoder.GetFrameIndices();
            var shown = SmackerPresentation.ExpandRows(stored, file.Width, file.Height, presentation.Mode);
            Assert.True(OddRowsAreIndexZero(shown, file.Width), $"frame {frame} writes an odd display row.");
            var doubled = SmackerPresentation.ExpandRows(stored, file.Width, file.Height, SmackerDisplayMode.LineDoubled);
            differFromDoubled += shown.AsSpan().SequenceEqual(doubled) ? 0 : 1;
        }

        Assert.Equal(41, file.FrameCount);
        Assert.Equal(41, differFromDoubled);
    }

    /// <summary>
    ///     Frame 20's display plane under each RG.EXE setting equals the buffer RG.EXE's own code left, for all eleven
    ///     movies; the two settings' planes differ, so neither pin is the other's by accident.
    /// </summary>
    /// <param name="fileName">The movie.</param>
    /// <param name="blackLines">SHA-256 of the 0x1FE040 buffer with its odd rows at index 0.</param>
    /// <param name="lineDoubled">SHA-256 of the 0x2FE040 buffer.</param>
    [Theory]
    [MemberData(nameof(FrameTwentyBuffers))]
    public void FrameTwentyMatchesTheGamesBuffer(string fileName, string blackLines, string lineDoubled)
    {
        var path = Path.Combine(Disc2(), fileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(fileName));
        var file = SmackerFile.Parse(File.ReadAllBytes(path), fileName);
        var decoder = new SmackerVideoDecoder(file);
        decoder.DecodeFrame(20);
        var stored = decoder.GetFrameIndices();

        var interlaced = SmackerPresentation.ExpandRows(stored, file.Width, file.Height, SmackerDisplayMode.BlackLineInterlaced);
        var doubled = SmackerPresentation.ExpandRows(stored, file.Width, file.Height, SmackerDisplayMode.LineDoubled);

        Assert.Equal(640 * 480, interlaced.Length);
        Assert.Equal(blackLines, Convert.ToHexStringLower(SHA256.HashData(interlaced)));
        Assert.Equal(lineDoubled, Convert.ToHexStringLower(SHA256.HashData(doubled)));
        Assert.NotEqual(blackLines, lineDoubled);
    }

    /// <summary>The Steam install's own SYSTEM.INI, beside the REDGUARD.bin that holds its movies, says 0: line-doubled.</summary>
    [Fact]
    public void SteamInstallReadsZero()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var install = RealAssetPaths.SampleDirectory(SteamRedguard) ?? RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(install is null, RealAssetPaths.SkipMessage("the Steam Redguard install"));

        var playback = SmackerPlaybackRouting.SelectForContainer(Path.Combine(install, "REDGUARD.bin"));

        Assert.Equal(SmackerPlayer.Redguard, playback.Player);
        Assert.Equal(Path.Combine(install, RedguardSystemIni.FileName), playback.SystemIniPath, ignoreCase: true);
        Assert.Equal(0, playback.SmkInterlace);
        Assert.Equal(SmackerDisplayMode.LineDoubled,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     The Battlespire CD's six movies route to the batspire install and show as GAME.EXE shows them: chop2 and the
    ///     three Y-doubled movies line-doubled at 640x480 (the verifier: rows doubled on 80 of 80 chop2 frames), JUMP and
    ///     ANCHORS as stored at their own 640x480. The adapter opened with the routed player describes the same size.
    /// </summary>
    [Fact]
    public async Task BattlespireMoviesShowAsGameExeShowsThem()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var videos = RealAssetPaths.Classics.BattlespireCdMovies();
        Assert.SkipWhen(videos is null, RealAssetPaths.SkipMessage("the Battlespire CD movies"));
        var token = TestContext.Current.CancellationToken;
        var doubled = new List<string>();
        var asStored = new List<string>();

        foreach (var path in Directory.EnumerateFiles(videos, "*.smk").Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(path);
            var playback = SmackerPlaybackRouting.SelectForFile(path);
            Assert.Equal(SmackerPlayer.Battlespire, playback.Player);
            var bytes = await File.ReadAllBytesAsync(path, token);
            var file = SmackerFile.Parse(bytes, name);
            var presentation = SmackerPresentation.Resolve(playback, file.Flags);
            (presentation.Mode == SmackerDisplayMode.LineDoubled ? doubled : asStored).Add(name);
            Assert.Equal(480, presentation.DisplayHeight(file.Height));

            await using var decoder = new SmackerDecodedMediaDecoder(bytes, name, "retail:" + name, playback,
                cancellationToken: token);
            Assert.Equal((640, 480), (decoder.Description.Tracks[0].Video!.StoredWidth,
                decoder.Description.Tracks[0].Video!.StoredHeight));
        }

        Assert.Equal(BattlespireDoubled, doubled, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(BattlespireAsStored, asStored, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The stored discs alone, through the CLI's route (the image as an entry's container) and the browser's (a
    ///     session over the image): every one of the Battlespire CD's six movies takes GAME.EXE's rule, which doubles
    ///     chop2's header 2, and every one of the Play disc's eleven takes RG.EXE with no SYSTEM.INI found, its missing-key
    ///     default, which doubles every movie and says so. Before the images' own entries were read both followed the
    ///     header, black lines on chop2 and on all eleven.
    /// </summary>
    [Fact]
    public void StoredDiscImagesNameTheirOwnGame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var battlespire = RealAssetPaths.DiscMedia(BattlespireCdBuild, BattlespireCdImage);
        var playDisc = RealAssetPaths.DiscMedia(RedguardRetailBuild, RedguardPlayDiscImage);
        Assert.SkipWhen(battlespire is null || playDisc is null,
            RealAssetPaths.SkipMessage("the stored Battlespire CD and Redguard Play disc images"));

        var cd = SmackerPlaybackRouting.SelectForContainer(battlespire);
        var play = SmackerPlaybackRouting.SelectForContainer(playDisc);

        Assert.Equal(SmackerPlayer.Battlespire, cd.Player);
        Assert.Contains("holds the Battlespire install in its folder", cd.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.LineDoubled, SmackerPresentation.Resolve(cd, SmackerFile.FlagYInterlaced).Mode);
        Assert.Equal((SmackerPlayer.Redguard, (string?)null), (play.Player, play.SystemIniPath));
        Assert.Equal("not found: RG.EXE missing-key default 0", play.SystemIniLabel);
        Assert.Equal(SmackerDisplayMode.LineDoubled, SmackerPresentation.Resolve(play, SmackerFile.FlagYInterlaced).Mode);
        Assert.Equal(6, BrowsedPlayers(battlespire, SmackerPlayer.Battlespire));
        Assert.Equal(11, BrowsedPlayers(playDisc, SmackerPlayer.Redguard));
    }

    /// <summary>
    ///     Opens an image as the browser opens it (a plain archive, no game declared), routes every movie in it and
    ///     requires each to take <paramref name="expected" />; the number of movies routed.
    /// </summary>
    private static int BrowsedPlayers(string image, SmackerPlayer expected)
    {
        using var session = AssetBrowseSession.OpenArchive(image);
        var movies = 0;
        var pending = new Stack<AssetNode>();
        pending.Push(session.Root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }

            if (node.Kind == AssetNodeKind.Video &&
                node.Name.EndsWith(".smk", StringComparison.OrdinalIgnoreCase))
            {
                var playback = SmackerPlaybackRouting.Select(session.Profile, session.SourcePath, node.VirtualPath,
                    session.FileSystem);
                Assert.True(playback.Player == expected, node.VirtualPath + ": " + playback.Describe());
                movies++;
            }
        }

        return movies;
    }

    /// <summary>The retail build's Disc 2 folder, or a skip.</summary>
    private static string Disc2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Classics.RedguardDiscTwoMovies();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("the Redguard Disc 2 movies"));
        return disc;
    }

    /// <summary>A movie's 104-byte header, read without the rest of the file.</summary>
    private static byte[] Header(string path)
    {
        using var stream = File.OpenRead(path);
        var header = new byte[SmackerFile.HeaderSize];
        stream.ReadExactly(header);
        return header;
    }

    /// <summary>Whether every odd row of a display plane is index 0.</summary>
    private static bool OddRowsAreIndexZero(byte[] shown, int width)
    {
        for (var row = 1; row * width < shown.Length; row += 2)
        {
            if (shown.AsSpan(row * width, width).ContainsAnyExcept((byte)0))
            {
                return false;
            }
        }

        return true;
    }
}
