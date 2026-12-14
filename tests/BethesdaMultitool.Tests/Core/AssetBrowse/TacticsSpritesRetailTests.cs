using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Fallout Tactics' character, creature, vehicle and item sprites
///     (<c>.spr</c>) reach Explore &gt; Assets as pictures, on the Steam install and on the original CD set. Each is
///     opened as Explore opens it: the Steam install's folder, and the CD set's build folder, whose Disc 1
///     InstallShield cabinet is mounted with the companion discs' core folders and archives
///     (<see cref="TacticsDiscFileSystem" />). Every sprite either mount lists is offered as a picture, from the
///     archive the mount names, and parses, and one sample per archive draws the frames an independent reader counted
///     (<see cref="AssetImageDecoding.TryDecode" />, the decode behind the tile and the preview pane).
/// </summary>
/// <remarks>
///     Measured December 14, 2026 outside the app (TestOutput/matrix-plan-20261116: TAC-STEAM-ACTORS-TEST's
///     steam_spr_oracle.py, TAC-CD-ACTORS-TEST's spr_identity.py, spr_mount_oracle.py and spr_frames_oracle.py). The
///     Steam install's core folder holds twenty sprite archives (<c>spr-*.bos</c>) with 918 sprites, no path in two
///     archives and no loose sprite. The CD set's twenty are byte-identical to them (four in Disc 1's cabinet, read
///     from the copies the CLI extracted). Python's zipfile read the CD set in the mount's order, modelled from
///     <see cref="TacticsDiscFileSystem" />: Disc 3's core folders, then Disc 2's, then the archives by name, the first
///     copy of a name winning; its mount lists the same 918 paths. Both hold 4,611 animations and 7,043 sequences, the
///     census <c>TacticsSpriteRetailTests</c> pins. The frame reader was written from the layout in
///     docs/formats/reference/fallout-tactics.md, not from the C# reader: a (frame, direction) draws when its stored
///     rectangle has a positive width and height and at least one of its four layer slots is present. Every compressed
///     image block of the samples was walked to the end of its inflated body, and every animation of every sample draws
///     at least one frame. The sample of each archive is its smallest sprite (ties by path), except in
///     spr-sprites_0.bos, whose smallest, <c>projectile invisi.spr</c>, has one animation of eight empty rectangles
///     with no layer present: it is the control, and environmental armour.spr is that archive's sample.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsSpritesRetailTests
{
    private const string Steam = "Steam";
    private const string CdSet = "CD set";
    private const string CdBuild = "Fallout Tactics - Brotherhood of Steel (2001-3-7, PC - Final)";
    private const string Items = @"sprites\items\mission specific\";
    private const string EmptySprite = @"sprites\impactfx\projectile invisi.spr";

    /// <summary>
    ///     One sprite per archive: its archive, path, size and MD5, the frames it draws, their summed area in pixels
    ///     and the animations with a frame, as the frame reader counted them. The same on both installs.
    /// </summary>
    private static readonly (string Archive, string Path, int Size, string Md5, int Frames, long Area, int Animations)[]
        Samples =
        [
            ("spr-character_0.bos", @"sprites\characters\metalfemale.spr", 17_499_275,
                "4e60487dfb8670f8b872e8a3bab28474", 8_725, 24_587_132, 100),
            ("spr-critter_0.bos", @"sprites\critters\mutantdog.spr", 3_240_346,
                "0829816270df11b7972b9ee7dd0c1988", 1_605, 4_004_850, 15),
            ("spr-extra_0.bos", @"sprites\extra sprites\vault0head.spr", 9_895,
                "06fdfb58352a26a25179f6ed252c3b02", 6, 4_539, 3),
            ("spr-mechanical_0.bos", @"sprites\robots\humanoid.spr", 31_768_631,
                "6001905fa478411b4fdc12fa196d6759", 7_986, 42_007_317, 95),
            ("spr-character_AB.bos", @"sprites\characters\raiderfemale.spr", 18_748_443,
                "f9ae87038185a45f2f51e19faf08e272", 8_604, 25_029_991, 100),
            ("spr-character_ABD.bos", @"sprites\characters\raidermale.spr", 20_297_276,
                "8fce45af7389740965057e754ef22368", 8_916, 27_388_452, 104),
            ("spr-character_B.bos", @"sprites\characters\beastlord.spr", 14_508_745,
                "94d254310168febba25cd21c3d090a7b", 4_360, 18_964_540, 42),
            ("spr-missspec_A.bos", Items + @"mission03\terminator arm.spr", 17_941,
                "9fdf51dcbf767fe5daf6164265f59d05", 6, 7_965, 3),
            ("spr-missspec_B.bos", Items + @"mission05\fusion battery.spr", 19_290,
                "947893861a38e0afa23939133d6b6b29", 6, 7_352, 3),
            ("spr-missspec_C.bos", Items + @"mission10\auxiliarylight.spr", 6_955,
                "d4a94d48d1b7fe3112c0482b7dba1707", 2, 2_430, 1),
            ("spr-sprites_0.bos", @"sprites\armour\environmental armour.spr", 22_133,
                "7100e8e6ce2f20e70220b392dee73f11", 6, 10_933, 3),
            ("spr-character_ABCDE.bos", @"sprites\characters\treadmillman.spr", 182_952,
                "bb800f38c92245b3eefac2fe87235d0e", 58, 384_275, 4),
            ("spr-character_D.bos", @"sprites\characters\reaverfemale.spr", 17_813_164,
                "c2d5a10aae15a1c4342ef203b469bad8", 8_564, 26_876_878, 100),
            ("spr-character_E.bos", @"sprites\characters\vaultfemale.spr", 7_702_330,
                "9d3eeeb6187fa4ccec660c5cfed43d3a", 3_956, 9_501_449, 37),
            ("spr-critter_ABCDE.bos", @"sprites\critters\deathclawegg.spr", 226_554,
                "0ec2a6a6181afaa95461a9f4dc0cd414", 176, 386_466, 2),
            ("spr-mechanical_DE.bos", @"sprites\robots\smallhover.spr", 2_607_279,
                "0be242e930f4fb543df4feba36ac22b1", 1_635, 4_808_816, 14),
            ("spr-missspec_ABCDE.bos", Items + @"random encounters\titanic life belt.spr", 5_027,
                "425739f868b3483985bf3b1902dc8fc5", 1, 798, 1),
            ("spr-missspec_D.bos", Items + @"mission16\largeboundingbox.spr", 6_135,
                "36eed2f8834c8b7f391d1e086ae21c55", 1, 1_800, 1),
            ("spr-missspec_E.bos", Items + @"mission23\dead general.spr", 14_479,
                "dd8cc1e533941a9ffc2d87d58c4d422e", 1, 15_228, 1),
            ("spr-missspec_F.bos", Items + @"mission25\robotwalllightss.spr", 5_530,
                "3830511defd3fa97d89b8e2a1f9b97b8", 2, 1_120, 1)
        ];

    /// <summary>The sprites of each archive: the same on both installs.</summary>
    private static readonly SortedDictionary<string, int> SpritesPerArchive = new(StringComparer.Ordinal)
    {
        ["spr-character_0.bos"] = 12,
        ["spr-character_AB.bos"] = 4,
        ["spr-character_ABCDE.bos"] = 12,
        ["spr-character_ABD.bos"] = 1,
        ["spr-character_B.bos"] = 1,
        ["spr-character_D.bos"] = 2,
        ["spr-character_E.bos"] = 2,
        ["spr-critter_0.bos"] = 3,
        ["spr-critter_ABCDE.bos"] = 12,
        ["spr-extra_0.bos"] = 2,
        ["spr-mechanical_0.bos"] = 1,
        ["spr-mechanical_DE.bos"] = 7,
        ["spr-missspec_A.bos"] = 3,
        ["spr-missspec_ABCDE.bos"] = 29,
        ["spr-missspec_B.bos"] = 6,
        ["spr-missspec_C.bos"] = 13,
        ["spr-missspec_D.bos"] = 14,
        ["spr-missspec_E.bos"] = 13,
        ["spr-missspec_F.bos"] = 30,
        ["spr-sprites_0.bos"] = 751
    };

    /// <summary>
    ///     Every sprite the install's mount lists is offered as a picture, from the archive the mount's order names,
    ///     and parses: 918 sprites in twenty archives, 4,611 animations and 7,043 sequences.
    /// </summary>
    /// <param name="install">The install: <c>Steam</c> or <c>CD set</c>.</param>
    /// <returns>A task that completes when every sprite was checked.</returns>
    [Theory]
    [InlineData(Steam)]
    [InlineData(CdSet)]
    public async Task EverySpriteIsOfferedAsAPictureFromItsArchiveAndParses(string install)
    {
        var token = TestContext.Current.CancellationToken;
        var (opened, root, sourceOf) = Open(install, token);
        await using var _ = opened;
        var session = opened.Session;

        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var (animations, sequences) = (0, 0);
        var problems = new List<string>();
        foreach (var node in Files(session.Root))
        {
            token.ThrowIfCancellationRequested();
            if (!Path.GetExtension(node.Name).Equals(".spr", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!AssetThumbnailSource.IsPicture(node))
            {
                problems.Add($"{node.VirtualPath}: {node.Kind}, not offered as a picture");
                continue;
            }

            var archive = ArchiveName(node.Source);
            counts[archive] = counts.GetValueOrDefault(archive) + 1;
            if (SourceName(root, node.Source) != sourceOf(archive))
            {
                problems.Add($"{node.VirtualPath}: from {SourceName(root, node.Source)}, not {sourceOf(archive)}");
            }

            if (session.FileSystem.TryReadAllBytes(node.VirtualPath) is not { } bytes)
            {
                problems.Add($"{node.VirtualPath}: does not read");
                continue;
            }

            if (!TacticsSpriteFile.TryParse(bytes, node.VirtualPath, out var sprite, out var error))
            {
                problems.Add($"{node.VirtualPath}: {error}");
                continue;
            }

            animations += sprite.Animations.Count;
            sequences += sprite.Sequences.Count;
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal(SpritesPerArchive, counts);
        Assert.Equal((918, 4_611, 7_043), (counts.Values.Sum(), animations, sequences));
    }

    /// <summary>
    ///     Each archive's sample, the CD set's cabinet archives included, is the stored sprite Python's zipfile read
    ///     and draws, through the decode behind the tile and the preview pane, the frames the independent reader
    ///     counted: their number, their summed area and the animations they come from. The empty sprite draws nothing.
    /// </summary>
    /// <param name="install">The install: <c>Steam</c> or <c>CD set</c>.</param>
    /// <returns>A task that completes when every sample was checked.</returns>
    [Theory]
    [InlineData(Steam)]
    [InlineData(CdSet)]
    public async Task EachArchivesSampleDrawsTheFramesReadOutsideTheApp(string install)
    {
        var token = TestContext.Current.CancellationToken;
        var (opened, root, sourceOf) = Open(install, token);
        await using var _ = opened;
        var session = opened.Session;
        var nodes = Files(session.Root).ToDictionary(node => node.VirtualPath, StringComparer.OrdinalIgnoreCase);

        var mismatches = new List<string>();
        foreach (var (archive, path, size, md5, frames, area, animationCount) in Samples)
        {
            token.ThrowIfCancellationRequested();
            Assert.True(nodes.TryGetValue(path, out var node), $"{path} is not listed");
            Assert.Equal(sourceOf(archive), SourceName(root, node.Source));
            var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
            Assert.Equal((size, md5), (bytes.Length, Md5(bytes)));

            var decode = AssetImageDecoding.TryDecode(session, node, cancellationToken: token);
            var drawn = decode?.Frames ?? [];
            var measured = (drawn.Count, drawn.Sum(frame => (long)frame.Width * frame.Height),
                drawn.Select(frame => AnimationIndex(frame.Label)).Distinct().Count());
            if (measured != (frames, area, animationCount))
            {
                mismatches.Add($"{path}: drew {measured}, the reader counted {(frames, area, animationCount)}");
            }
        }

        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));

        var empty = nodes[EmptySprite];
        Assert.Equal(sourceOf("spr-sprites_0.bos"), SourceName(root, empty.Source));
        Assert.Null(AssetImageDecoding.TryDecode(session, empty, cancellationToken: token));
    }

    /// <summary>
    ///     The install opened as Explore opens it, with the content sniff; the folder its sources are named below; and
    ///     where the mount reads each sprite archive from, below that folder.
    /// </summary>
    private static (BethesdaBrowseSource Source, string Root, Func<string, string> SourceOf) Open(
        string install, CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        string root;
        Func<string, string> sourceOf;
        if (install == Steam)
        {
            var core = RealAssetPaths.Classics.FalloutTactics();
            Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
            root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(core)))!;
            sourceOf = static archive => @"core\" + archive;
        }
        else
        {
            var folder = RealAssetPaths.SampleDirectory(Path.Combine("Builds", CdBuild));
            Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(CdBuild));
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            sourceOf = CdSource;
        }

        var plan = ExploreSourcePlanner.Create(root, token);
        var opened = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        Assert.Equal(BethesdaGame.FalloutTactics, opened.Session.Profile?.Game);
        if (install == CdSet)
        {
            Assert.Equal(Path.Combine(root, "Disc 1"), opened.Session.SourcePath);
            Assert.IsType<LayeredGameFileSystem>(opened.Session.FileSystem);
        }

        return (opened, root, sourceOf);
    }

    /// <summary>
    ///     Where the CD set's mount reads a sprite archive from: Disc 1's cabinet, Disc 2's cd2 folder, Disc 3's
    ///     Install folder or Disc 3's cd3 folder. Disc 2 also holds the three ABCDE archives; Disc 3's copies,
    ///     identical, win.
    /// </summary>
    private static string CdSource(string archive) => archive switch
    {
        "spr-character_0.bos" or "spr-critter_0.bos" or "spr-extra_0.bos" or "spr-mechanical_0.bos" =>
            @"Disc 1\data1.hdr|core/" + archive,
        "spr-character_AB.bos" or "spr-character_ABD.bos" or "spr-character_B.bos" or "spr-missspec_A.bos" or
            "spr-missspec_B.bos" or "spr-missspec_C.bos" => @"Disc 2\cd2\core\" + archive,
        "spr-sprites_0.bos" => @"Disc 3\Install\core\" + archive,
        _ => @"Disc 3\cd3\core\" + archive
    };

    /// <summary>
    ///     The animation index a sprite frame's label starts with: <c>a{index}_{name}_d{direction}_f{frame}</c>.
    /// </summary>
    private static int AnimationIndex(string label)
    {
        Assert.StartsWith("a", label, StringComparison.Ordinal);
        return int.Parse(label.AsSpan(1, label.IndexOf('_', StringComparison.Ordinal) - 1), NumberStyles.None,
            CultureInfo.InvariantCulture);
    }

    /// <summary>The file name of a node's source archive, after its last folder or cabinet separator.</summary>
    private static string ArchiveName(string source) => source[(source.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>A node's source below the install's folder: a core folder, or an archive's path.</summary>
    private static string SourceName(string root, string source) =>
        source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? source[(root.Length + 1)..]
            : source;

    // MD5 here is a FILE IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
