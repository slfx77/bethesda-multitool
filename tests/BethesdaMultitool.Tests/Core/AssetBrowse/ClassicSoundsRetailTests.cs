using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the classic sound banks, the music on Redguard's CD image and Arena's
///     songs as Explore &gt; Assets plays them. Every count and digest was measured outside the app by the package's
///     Python readers (TestOutput/matrix-plan-20261116/CLASSIC-SOUNDS/oracle: census.py, demos.py and songs.py). A
///     bank's digest is SHA-256 over each sound in stored order: rate, depth and length as little-endian u32, then the
///     samples, so a sound played at another rate, at another depth or under another sound's number fails.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicSoundsRetailTests
{
    private const string Daggerfall = @"Builds\The Elder Scrolls II - Daggerfall (";
    private const string RetailDaggerfall = "2cad556f4b19313e0eb39fd67053982061a398e6d45aed834fc1671e5b383872";
    private const string EarlyDaggerfall = "77f8de094849deabe4a3490f51186dbaa31d6281b39abb184ae40bf92843fc01";
    private const string Spire = "0cebb74ae1707fe3f53ac0da907ad1d8fce2672e17283c34c3e3aa16c0708830";
    private const string Effects = "985a689e996649a83a49d370693a52a6642a8e0def36b9e1a2f71729e946e4e8";

    /// <summary>The tracks of REDGUARD.bin: number, sectors and the SHA-256 of their samples.</summary>
    private static readonly (int Number, int Sectors, string Sha256)[] RedguardTracks =
    [
        (2, 25_879, "128656c840db3d07609997a5ec57434ce6947d125e046901f136e9d7433f2681"),
        (3, 4_986, "6240e7ab360c2c21b11a56adc8f727d2b97e68ab32cda94c7956cb24f76e44fb"),
        (4, 9_730, "d9c60c760d3fd8c3117284cdbef28a337281f16075cf92ac80aa0a16a29b2f68"),
        (5, 13_351, "89346f74c73d50525a520608898dcb81f08efbe255ad35faddad4f3dc4ce8dc1"),
        (6, 16_412, "d92f8b313142b0ed7bbf2a06f6bacb5e58c9b07b84c43be14bb7b31bd70bfb54"),
        (7, 4_164, "b2c2d8de1b337a175fc3e01ccd5e06d8e89b0037e1805b38cdf7c73a015ac418")
    ];

    /// <summary>
    ///     Daggerfall's bank: 459 numbered records, one of them empty and not offered, on Steam, on the 1997 CD and in
    ///     the two 1996 demos; the 1995 demos' bank of 103 in Arena's container.
    /// </summary>
    [Theory]
    [InlineData("", 459, 458, RetailDaggerfall)]
    [InlineData(@"1997-6-26, PC - Final)\DAGGER\ARENA2", 459, 458, RetailDaggerfall)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\ARENA2", 459, 458, RetailDaggerfall)]
    [InlineData(@"1996-11-27, PC - Demo)\DAGLITE\ARENA2", 459, 458, RetailDaggerfall)]
    [InlineData(@"1995-10, PC - Demo)\ARENA2", 103, 103, EarlyDaggerfall)]
    [InlineData(@"1995-11-9, PC - Demo)\Game\ARENA2", 103, 103, EarlyDaggerfall)]
    public void DaggerfallBank_PlaysEverySound(string build, int records, int sounds, string digest)
    {
        ArgumentNullException.ThrowIfNull(build);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = build.Length == 0
            ? RealAssetPaths.Classics.Daggerfall()
            : RealAssetPaths.SampleDirectory(Daggerfall + build);

        CheckBank(Require(folder, "DAGGER.SND"), records, sounds, digest);
    }

    /// <summary>
    ///     The 1.0 CD keeps the bank inside PACKED.DAT; its layer in the install's tree offers the same sounds.
    /// </summary>
    [Fact]
    public async Task DaggerfallCd_OffersTheBankInsidePackedDat()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var folder = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD"));

        var plan = ExploreSourcePlanner.Create(Path.GetDirectoryName(folder)!, token);
        await using var source = BethesdaBrowseSource.Open(plan, true, token);
        var sounds = Leaves(source.Session.Root).Where(static node => node.IsDaggerfallSound).ToList();

        // 179 of the bank's sounds stand behind a mesh of the same number; one of the other 280 is the empty record.
        Assert.Equal(279, sounds.Count);
        Assert.All(sounds, static node => Assert.True(AssetAudioSource.CanPlay(node)));
        var first = AssetAudioSource.TryLoad(source.Session, sounds[0], token);
        Assert.Equal((11_025, 8, 1), (first!.Value.SampleRate, first.Value.BitsPerSample, first.Value.Channels));
    }

    /// <summary>
    ///     Battlespire's bank: 370 numbered RIFF WAVEs at 8,114, 11,025 and 32,000 Hz, the same on Steam and the CD.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BattlespireBank_PlaysEverySound(bool disc)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bank = disc
            ? Require(RealAssetPaths.Classics.BattlespireCd(), Path.Combine("GameData", "spire.snd"))
            : Require(RealAssetPaths.Classics.Battlespire(), "SPIRE.SND");

        CheckBank(bank, 370, 370, Spire);
    }

    /// <summary>
    ///     Redguard's bank: 118 effects of three formats, the same file on Steam, the 1998 disc and the demo.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(@"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 1 (Install)\extracted")]
    [InlineData(@"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files")]
    public void RedguardBank_PlaysEverySound(string build)
    {
        ArgumentNullException.ThrowIfNull(build);
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build.Length == 0 ? RealAssetPaths.Classics.Redguard() : RealAssetPaths.SampleDirectory(build);

        CheckBank(Require(root is null ? null : Path.Combine(root, "sound"), "MAIN.SFX"), 118, 118, Effects);
    }

    /// <summary>
    ///     Steam's REDGUARD.bin, opened by its sheet or by itself, lists the Play disc's 14 files and its six music
    ///     tracks, each with the samples from its INDEX 01 on.
    /// </summary>
    [Theory]
    [InlineData("REDGUARD.ins")]
    [InlineData("REDGUARD.bin")]
    public void RedguardDiscImage_HoldsTheSixMusicTracks(string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var disc = ArchiveReader.Open(Require(RealAssetPaths.Classics.Redguard(), name));
        var entries = disc.ListFiles();

        Assert.Equal("CD image (CUE/BIN)", disc.FormatName);
        Assert.Equal((14, 6), (entries.Count(static entry => entry.FolderPath != "audio"),
            entries.Count(static entry => entry.FolderPath == "audio")));
        foreach (var (number, sectors, sha256) in RedguardTracks)
        {
            var wave = disc.ReadFile($"audio/track{number:D2}.wav")!;
            Assert.Equal((number, 44 + (sectors * 2352)), (number, wave.Length));
            Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(wave.AsSpan(44))));
        }
    }

    /// <summary>
    ///     Steam's Battlespire.ins opens the disc's 121 files; its music lies beside the image as seven Ogg Vorbis
    ///     files, which the install's own tree lists and plays.
    /// </summary>
    [Fact]
    public async Task BattlespireSteam_ListsItsMusic()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var data = RealAssetPaths.Classics.Battlespire();
        var root = data is null ? null : Path.GetDirectoryName(data);
        using (var disc = ArchiveReader.Open(Require(root, "Battlespire.ins")))
        {
            Assert.Equal(121, disc.ListFiles().Count);
        }

        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(root!, token),
            cancellationToken: token);
        var music = Leaves(source.Session.Root)
            .Where(static node => node.Name.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.Equal(["Track02.ogg", "Track03.ogg", "Track04.ogg", "Track05.ogg", "Track06.ogg", "Track07.ogg",
            "Track08.ogg"], music.Select(static node => node.Name).Order(StringComparer.Ordinal));
        Assert.All(music, static node => Assert.True(AssetAudioSource.CanPlay(node)));
    }

    /// <summary>
    ///     A bank clicked in an install opens by itself, with the install still its game and record source.
    /// </summary>
    [Fact]
    public void SoundBanks_OpenByThemselves()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        foreach (var path in (string[])
                 [
                     Require(RealAssetPaths.Classics.Daggerfall(), "DAGGER.SND"),
                     Require(RealAssetPaths.Classics.Battlespire(), "SPIRE.SND"),
                     Path.Combine(RealAssetPaths.Classics.Redguard()!, "sound", "MAIN.SFX")
                 ])
        {
            var plan = ExploreSourcePlanner.Create(path, token);
            Assert.Equal((ExploreAssetSourceKind.Archive, path), (plan.AssetKind, plan.AssetPath));
        }
    }

    /// <summary>
    ///     Every song of Arena (33 in GLOBAL.BSA) and of the 1995 Daggerfall demos (10 and 8 loose files) renders to a
    ///     sound of its own length; the longest runs as long as songs.py says, and its last notes ring out for at most
    ///     the renderer's ten seconds. What the synthesizer is sent is compared with the verified driver schedule in
    ///     StandardMidiWriterArenaRetailTests.
    /// </summary>
    [Theory]
    [InlineData("", 33, 194.758)]
    [InlineData(@"1995-10, PC - Demo)\ARENA2", 10, 250.783)]
    [InlineData(@"1995-11-9, PC - Demo)\Game\ARENA2", 8, 222.291)]
    public void Songs_Render(string build, int songs, double longestSeconds)
    {
        ArgumentNullException.ThrowIfNull(build);
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var folder = build.Length == 0
            ? RealAssetPaths.Classics.Arena()
            : RealAssetPaths.SampleDirectory(Daggerfall + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("Arena or a 1995 Daggerfall demo"));
        using var session = build.Length == 0
            ? AssetBrowseSession.OpenArchive(Path.Combine(folder, "GLOBAL.BSA"), cancellationToken: token)
            : AssetBrowseSession.OpenFolder(folder);
        var nodes = Leaves(session.Root).Where(static node => AssetAudioSource.IsXmi(node.Name)).ToList();

        Assert.Equal(songs, nodes.Count);
        // The bank the program ships, from the repository: a test run has no copy beside its own program.
        var bank = RealAssetPaths.Music.GeneralUserGsBank();
        Assert.NotNull(bank);
        var renderer = new MeltySynthGmRenderer(GeneralMidiBank.LoadPinned(bank));
        var (longest, silent) = (0d, new List<string>());
        foreach (var node in nodes)
        {
            Assert.True(AssetAudioSource.CanPlay(node));
            Assert.Null(AssetAudioSource.TryLoad(session, node, token));
            var song = Assert.NotNull(AssetAudioSource.RenderXmidi(session, node, () => renderer, token));
            Assert.Equal((44_100, 16, 2), (song.SampleRate, song.BitsPerSample, song.Channels));
            longest = Math.Max(longest, song.Seconds);
            if (song.Riff.AsSpan(PlayableAudio.WavHeaderBytes).IndexOfAnyExcept((byte)0) < 0)
            {
                silent.Add(node.Name);
            }
        }

        Assert.Empty(silent);
        Assert.InRange(longest, longestSeconds, longestSeconds + 10);
    }

    /// <summary>
    ///     Opens a bank and plays every sound it offers, in stored order, against the independent digest.
    /// </summary>
    private static void CheckBank(string path, int records, int sounds, string expected)
    {
        var token = TestContext.Current.CancellationToken;
        List<string> order;
        using (var archive = ArchiveReader.Open(path))
        {
            order = [.. archive.ListFiles().Select(static entry => entry.Name)];
        }

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var leaves = Leaves(session.Root).ToDictionary(static node => node.Name, StringComparer.Ordinal);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> head = stackalloc byte[12];
        var played = 0;

        Assert.Equal((records, records), (order.Count, leaves.Count));
        foreach (var node in order.Select(name => leaves[name]).Where(AssetAudioSource.CanPlay))
        {
            var audio = AssetAudioSource.TryLoad(session, node, token)!.Value;
            // A stored WAV goes to the player as it is, so the format comes from the header the player reads.
            var rate = BinaryPrimitives.ReadInt32LittleEndian(audio.Riff.AsSpan(24));
            var depth = BinaryPrimitives.ReadInt16LittleEndian(audio.Riff.AsSpan(34));
            var length = BinaryPrimitives.ReadInt32LittleEndian(audio.Riff.AsSpan(40));
            BinaryPrimitives.WriteInt32LittleEndian(head, rate);
            BinaryPrimitives.WriteInt32LittleEndian(head[4..], depth);
            BinaryPrimitives.WriteInt32LittleEndian(head[8..], length);
            digest.AppendData(head);
            digest.AppendData(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes, length));
            played++;
        }

        Assert.Equal((sounds, expected), (played, Convert.ToHexStringLower(digest.GetHashAndReset())));
    }

    private static string Require(string? folder, string name)
    {
        var path = folder is null ? null : Path.Combine(folder, name);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
        return path;
    }

    private static List<AssetNode> Leaves(AssetNode root)
    {
        var found = new List<AssetNode>();
        var pending = new Stack<AssetNode>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Children.Count == 0 && node.Kind != AssetNodeKind.Folder)
            {
                found.Add(node);
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return found;
    }
}
