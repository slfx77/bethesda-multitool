using System.CommandLine;
using System.IO.Compression;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Checks the portable half of <c>render classic-world</c>: option admission, entry selection, install resolution
///     (a directory, or a file resolved as Explore resolves it, such as a synthetic disc image that is the install or
///     one Explore opens as a plain archive), the explicit pose through the shared camera plan, the stated budgets and
///     the portable refusal. Nothing here needs native hardware or a game install.
/// </summary>
public sealed class ClassicWorldNativeCaptureCommandTests
{
    /// <summary>What separates the names in a help text.</summary>
    private static readonly char[] HelpSeparators = [' ', ',', '(', ')', ';', ':', '.'];

    /// <summary>The faded copy's layer set alone, as the Travels scenes name it (a literal, never the constant).</summary>
    private static readonly string[] FadedSetOnly = ["travels.fog.faded"];

    /// <summary>The plain copy's layer set alone, as the Travels scenes name it (a literal, never the constant).</summary>
    private static readonly string[] PlainSetOnly = ["travels.fog.plain"];

    [Theory]
    [InlineData(null, 1920, 1080)]
    [InlineData("800x600", 800, 600)]
    [InlineData(" 4096X4096 ", 4096, 4096)]
    [InlineData("16x16", 16, 16)]
    public void SizeDefaultsTo1920By1080AndParsesExplicitSizes(string? size, int width, int height)
    {
        var options = Options(size: size);
        Assert.Equal(width, options.Width);
        Assert.Equal(height, options.Height);
    }

    /// <summary>
    ///     The display settings default to the viewer's (nothing turned off, textures as declared); --hide-layer identities
    ///     are trimmed and kept once in first order, and a blank one is refused.
    /// </summary>
    [Fact]
    public void LayerSetsToHideAreCanonicalized()
    {
        Assert.Empty(ClassicWorldNativeCaptureOptions.ParseLayerSets(null));
        Assert.Empty(ClassicWorldNativeCaptureOptions.ParseLayerSets([]));
        string[] given = [" scene.ceilings", "scene.markers", "scene.ceilings "];
        string[] expected = ["scene.ceilings", "scene.markers"];
        Assert.Equal(expected, ClassicWorldNativeCaptureOptions.ParseLayerSets(given));
        string[] blank = ["scene.ceilings", " "];
        Assert.Throws<ArgumentException>(() => ClassicWorldNativeCaptureOptions.ParseLayerSets(blank));
        var defaults = Options();
        Assert.False(defaults.PointSampledTextures);
        Assert.Empty(defaults.HiddenLayerSets);
        Assert.False(defaults.FillsView);
    }

    [Theory]
    [InlineData("0x10")]
    [InlineData("15x16")]
    [InlineData("16x4097")]
    [InlineData("abc")]
    [InlineData("100")]
    [InlineData("1920x1080x1")]
    [InlineData("-5x5")]
    [InlineData("x")]
    public void InvalidSizesAreRejected(string size)
    {
        Assert.ThrowsAny<ArgumentException>(() => Options(size: size));
    }

    [Theory]
    [InlineData("arena", BethesdaGame.Arena)]
    [InlineData("DAGGERFALL", BethesdaGame.Daggerfall)]
    [InlineData("Battlespire", BethesdaGame.Battlespire)]
    [InlineData(" redguard ", BethesdaGame.Redguard)]
    [InlineData("shadowkey", BethesdaGame.Shadowkey)]
    [InlineData("fallout1", BethesdaGame.Fallout1)]
    [InlineData("FALLOUT2", BethesdaGame.Fallout2)]
    [InlineData("Stormhold", BethesdaGame.Stormhold)]
    [InlineData("oblivionpsp", BethesdaGame.OblivionPsp)]
    [InlineData("falloutbrotherhoodofsteel", BethesdaGame.FalloutBrotherhoodOfSteel)]
    [InlineData("vanburen", BethesdaGame.VanBuren)]
    public void ProfileNamesRegisteredGamesCaseInsensitively(string name, BethesdaGame game)
    {
        Assert.Equal(game, Options(profile: name).Profile);
        Assert.Null(Options().Profile);
        Assert.Null(Options(profile: " ").Profile);
    }

    [Theory]
    [InlineData("morrowind")]
    [InlineData("skyrim")]
    [InlineData("unknown")]
    [InlineData("nonsense")]
    [InlineData("12")]
    [InlineData("-1")]
    [InlineData("Arena, Daggerfall")]
    [InlineData("fallout")]
    public void UnknownOrAdapterlessProfilesAreRejectedNamingTheThreeDimensionalGames(string name)
    {
        var failure = Assert.Throws<ArgumentException>(() => Options(profile: name));
        Assert.Contains("Daggerfall", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Shadowkey", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EntryAndOutputAreRequiredUnlessListing()
    {
        Assert.Throws<ArgumentException>(() => Options(entry: null));
        Assert.Throws<ArgumentException>(() => Options(entry: "  "));
        Assert.Throws<ArgumentException>(() => Options(output: null));
        var listing = Options(entry: null, output: null, list: true);
        Assert.True(listing.List);
        Assert.Null(listing.Entry);
        Assert.Null(listing.OutputPath);
        Assert.Null(listing.ReceiptPath);
        listing.EnsureDestinationsAbsent();
        Assert.Equal("Start", Options(entry: " Start ", output: null, list: true).Entry);
    }

    [Theory]
    [InlineData("capture.json")]
    [InlineData("capture")]
    [InlineData("capture.png.txt")]
    public void OutputMustBeANewPngPath(string path)
    {
        Assert.Throws<ArgumentException>(() => Options(output: path));
    }

    [Fact]
    public void CanonicalPathsAndTheReceiptPathArePreserved()
    {
        var directory = TempRoot();
        var options = Options(root: Path.Combine(directory, ".", "ARENA"),
            output: Path.Combine(directory, ".", "start.png"));
        Assert.Equal(Path.Combine(directory, "ARENA"), options.DataRoot);
        Assert.Equal(Path.Combine(directory, "start.png"), options.OutputPath);
        Assert.Equal(options.OutputPath + ".capture.json", options.ReceiptPath);
        options.EnsureDestinationsAbsent();
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void PoseParsesFiveTokensOrOneCommaSeparatedValue()
    {
        var expected = new ClassicWorldCapturePose(1, -2.5, 3, 45, -10);
        string[] five = ["1", "-2.5", "3", "45", "-10"];
        Assert.Equal(expected, ClassicWorldNativeCaptureOptions.ParsePose(five));
        string[] one = ["1,-2.5,3,45,-10"];
        Assert.Equal(expected, ClassicWorldNativeCaptureOptions.ParsePose(one));
        string[] mixed = ["1, -2.5", "3", "45;-10"];
        Assert.Equal(expected, ClassicWorldNativeCaptureOptions.ParsePose(mixed));
        Assert.Null(ClassicWorldNativeCaptureOptions.ParsePose(null));
        Assert.Null(ClassicWorldNativeCaptureOptions.ParsePose(Array.Empty<string>()));
        Assert.Equal(expected, Options(pose: five).Pose);
        Assert.Null(Options().Pose);
    }

    [Theory]
    [InlineData("1 2 3 4")]
    [InlineData("1 2 3 4 5 6")]
    [InlineData("x 2 3 4 5")]
    [InlineData("NaN 2 3 4 5")]
    [InlineData("1 2 3 4 95")]
    [InlineData("1 2 3 4 -89.5")]
    [InlineData("1e40 2 3 4 5")]
    public void InvalidPosesAreRejected(string tokens)
    {
        string[] single = [tokens];
        Assert.ThrowsAny<ArgumentException>(() => ClassicWorldNativeCaptureOptions.ParsePose(single));
        Assert.ThrowsAny<ArgumentException>(() => Options(pose: single));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ExistingPngOrReceiptIsRefusedWithoutChangingIt(bool receipt, bool directory)
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var options = Options(root: root, output: Path.Combine(root, "capture.png"));
            var existing = receipt ? options.ReceiptPath! : options.OutputPath!;
            if (directory) Directory.CreateDirectory(existing);
            else File.WriteAllText(existing, "existing output sentinel");
            Assert.Throws<IOException>(options.EnsureDestinationsAbsent);
            if (directory) Assert.True(Directory.Exists(existing));
            else Assert.Equal("existing output sentinel", File.ReadAllText(existing));
            var absent = receipt ? options.OutputPath! : options.ReceiptPath!;
            Assert.False(File.Exists(absent));
            Assert.False(Directory.Exists(absent));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CommandParsesTheDocumentedSurface()
    {
        var command = ClassicWorldNativeCaptureCommand.Create();
        Assert.Equal("classic-world", command.Name);
        var parsed = command.Parse("root -e start -o out.png --profile arena --size 800x600 --pose 1 2 3 4 5");
        Assert.Empty(parsed.Errors);
        var pose = Assert.IsType<Option<string[]>>(command.Options.Single(option => option.Name == "--pose"));
        var size = Assert.IsType<Option<string>>(command.Options.Single(option => option.Name == "--size"));
        var profile = Assert.IsType<Option<string?>>(command.Options.Single(option => option.Name == "--profile"));
        Assert.Equal("1 2 3 4 5", string.Join(' ', parsed.GetValue(pose)!));
        Assert.Equal("800x600", parsed.GetValue(size));
        Assert.Equal("arena", parsed.GetValue(profile));

        var listing = command.Parse("root --list");
        Assert.Empty(listing.Errors);
        Assert.Equal(ClassicWorldNativeCaptureOptions.DefaultSize, listing.GetValue(size));
        var absent = listing.GetValue(pose);
        Assert.True(absent is null || absent.Length == 0, "an unset --pose is null or empty");

        var negative = command.Parse("root -e start -o out.png --pose -5,3,2,90,0");
        Assert.Empty(negative.Errors);
        Assert.Equal("-5,3,2,90,0", Assert.Single(negative.GetValue(pose)!));
        var spaced = command.Parse("root -e start -o out.png --pose -5 3 2 -90 0 --size 1920x1080");
        Assert.Empty(spaced.Errors);
        Assert.Equal("-5 3 2 -90 0", string.Join(' ', spaced.GetValue(pose)!));
    }

    [Fact]
    public void RenderCommandRegistersTheClassicWorldSubcommandBesideNpc()
    {
        var render = RenderCommand.Create();
        Assert.Contains(render.Subcommands, command => command.Name == "classic-world");
        Assert.Contains(render.Subcommands, command => command.Name == "npc");
    }

    [Fact]
    public async Task PortableExecutionReportsUnavailableWithoutOpeningInputsOrCreatingOutputs()
    {
        var root = TempRoot();
        var output = Path.Combine(root, "capture.png");
        var parsed = ClassicWorldNativeCaptureCommand.Create().Parse([root, "-e", "start", "-o", output]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        var listing = ClassicWorldNativeCaptureCommand.Create().Parse([root, "--list"]);
        Assert.Empty(listing.Errors);
        Assert.Equal(2, await listing.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(output + ".capture.json"));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task UsageErrorsExitOneBeforeTheBuildIsConsulted()
    {
        var root = TempRoot();
        var text = ClassicWorldNativeCaptureCommand.Create()
            .Parse([root, "-e", "start", "-o", Path.Combine(root, "capture.txt")]);
        Assert.Empty(text.Errors);
        Assert.Equal(1, await text.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        var profile = ClassicWorldNativeCaptureCommand.Create().Parse([root, "--list", "--profile", "morrowind"]);
        Assert.Empty(profile.Errors);
        Assert.Equal(1, await profile.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void ExactIdWinsAndMustOfferAScene()
    {
        var catalog = Catalog();
        Assert.Equal("arena/mif/START.MIF",
            ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "arena/mif/START.MIF").Id);
        Assert.Throws<NotSupportedException>(() =>
            ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "daggerfall/world"));
        var plain = Assert.Throws<NotSupportedException>(() =>
            ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "arena/city/plain"));
        Assert.Contains("not generated", plain.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamePrefixesPreferSceneEntriesAndRefuseAmbiguity()
    {
        var catalog = Catalog();
        Assert.Equal("arena/mif/START.MIF", ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "start (").Id);
        Assert.Equal("arena/mif/STARTDUNGEON.MIF",
            ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "START DUNGEON").Id);
        var ambiguous = Assert.Throws<ArgumentException>(() =>
            ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "start"));
        Assert.Contains("arena/mif/START.MIF", ambiguous.Message, StringComparison.Ordinal);
        Assert.Contains("arena/mif/STARTDUNGEON.MIF", ambiguous.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "world"));
        Assert.Throws<ArgumentException>(() => ClassicWorldNativeCaptureSelection.SelectEntry(catalog, "zzz"));
        Assert.Equal(2, ClassicWorldNativeCaptureSelection.MatchEntries(catalog, "arena/mif/").Count);
        Assert.Equal(3, ClassicWorldNativeCaptureSelection.MatchEntries(catalog, "ARENA/").Count);
        Assert.Empty(ClassicWorldNativeCaptureSelection.MatchEntries(catalog, "mif/"));
    }

    [Fact]
    public void ListingLinesCarryIdViewsKindNameAndDetail()
    {
        var catalog = Catalog();
        Assert.Equal("arena/mif/START.MIF\t2D+3D\tLevel\tStart (START.MIF)",
            ClassicWorldNativeCaptureSelection.FormatEntry(catalog.Entries[0]));
        Assert.Equal("arena/mif/STARTDUNGEON.MIF\t3D\tLevel\tStart Dungeon\tSTARTDUNGEON.MIF",
            ClassicWorldNativeCaptureSelection.FormatEntry(catalog.Entries[1]));
        Assert.Equal("daggerfall/world\t2D\tExterior\tWorld map",
            ClassicWorldNativeCaptureSelection.FormatEntry(catalog.Entries[2]));
        Assert.Equal("arena/city/plain\tnone\tOther\tPlain\tnot generated",
            ClassicWorldNativeCaptureSelection.FormatEntry(catalog.Entries[3]));
    }

    [Fact]
    public async Task ANamedGameOpensTheDataRootAsGivenWithoutTouchingIt()
    {
        var root = TempRoot();
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: root));
        await using (install.Source)
        {
            Assert.False(install.Detected);
            Assert.Equal(BethesdaGame.Arena, install.Source.Profile.Game);
            Assert.Equal(root, install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
        }

        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     A capture turns off the request's layer sets and then the adapter's default-off ones the request does not name, as
    ///     Explore &gt; Maps tells its presenter to: a Brotherhood of Steel capture hides the collision terraces without
    ///     --hide-layer and keeps the request's order; every other adapter names none, so an Arena capture's sets are the
    ///     request's own list, unchanged, and so are its receipts.
    /// </summary>
    [Fact]
    public async Task TheAdaptersDefaultOffLayerSetsJoinTheRequestsOwn()
    {
        var bos = ClassicWorldNativeCaptureSelection.ResolveInstall(
            Options(profile: "FalloutBrotherhoodOfSteel", root: TempRoot()));
        var arena = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: TempRoot()));
        await using (bos.Source)
        await using (arena.Source)
        {
            var plain = Options();
            var named = new ClassicWorldNativeCaptureOptions("install", null, "arena/mif/START.MIF", "capture.png",
                false, null, null) { HiddenLayerSets = ["scene.markers", "scene.collision"] };

            Assert.Equal(["scene.collision"], ClassicWorldNativeCaptureSelection.HiddenLayerSets(plain, bos.Source));
            Assert.Equal(["scene.markers", "scene.collision"],
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(named, bos.Source));
            Assert.Same(plain.HiddenLayerSets, ClassicWorldNativeCaptureSelection.HiddenLayerSets(plain, arena.Source));
            Assert.Same(named.HiddenLayerSets, ClassicWorldNativeCaptureSelection.HiddenLayerSets(named, arena.Source));
        }
    }

    /// <summary>
    ///     --no-fog chooses the fog's layer sets (D9): a Stormhold capture hides the plain copy its adapter hides by default,
    ///     and with --no-fog the faded copy instead; an Arena capture with --no-fog is refused, naming the game; a
    ///     --hide-layer naming the set the fog choice shows is refused, while one naming the set the choice hides is
    ///     admitted and changes nothing (the capture gate replays a receipt's own list so). Controls that must fail:
    ///     --no-fog ignored (the second assert reads the plain set); the Arena refusal missing; a blanket refusal of every
    ///     fog set named by --hide-layer (the two admitted cases at the end).
    /// </summary>
    [Fact]
    public async Task NoFog_SwapsTheFogSetsAndIsRefusedElsewhere()
    {
        var stormhold = ClassicWorldNativeCaptureSelection.ResolveInstall(
            Options(profile: "Stormhold", root: TempRoot()));
        var arena = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: TempRoot()));
        await using (stormhold.Source)
        await using (arena.Source)
        {
            Assert.Equal(PlainSetOnly, ClassicWorldNativeCaptureSelection.HiddenLayerSets(Options(), stormhold.Source));
            Assert.Equal(FadedSetOnly,
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(true), stormhold.Source));
            var unsupported = Assert.Throws<NotSupportedException>(() =>
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(true), arena.Source));
            Assert.Equal("--no-fog applies to Stormhold and Dawnstar only: Arena's 3D scene draws no fog.",
                unsupported.Message);
            var shown = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(false, FadedSetOnly), stormhold.Source));
            Assert.StartsWith(
                "--hide-layer cannot name travels.fog.faded without --no-fog, nor travels.fog.plain with it;",
                shown.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(true, PlainSetOnly), stormhold.Source));
            Assert.Equal(PlainSetOnly,
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(false, PlainSetOnly), stormhold.Source));
            Assert.Equal(FadedSetOnly,
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(FogOptions(true, FadedSetOnly), stormhold.Source));
        }
    }

    /// <summary>
    ///     The receipt's request.distanceFade: on for a Stormhold or Dawnstar capture, off with --no-fog, none for every
    ///     other game. Control that must fail: a value that never answers off (the second assert).
    /// </summary>
    [Fact]
    public async Task DistanceFade_IsOnOffOrNone()
    {
        var stormhold = ClassicWorldNativeCaptureSelection.ResolveInstall(
            Options(profile: "Stormhold", root: TempRoot()));
        var dawnstar = ClassicWorldNativeCaptureSelection.ResolveInstall(
            Options(profile: "Dawnstar", root: TempRoot()));
        var arena = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: TempRoot()));
        await using (stormhold.Source)
        await using (dawnstar.Source)
        await using (arena.Source)
        {
            Assert.Equal("on", ClassicWorldNativeCaptureSelection.DistanceFade(Options(), stormhold.Source));
            Assert.Equal("off", ClassicWorldNativeCaptureSelection.DistanceFade(FogOptions(true), stormhold.Source));
            Assert.Equal("on", ClassicWorldNativeCaptureSelection.DistanceFade(Options(), dawnstar.Source));
            Assert.Equal("none", ClassicWorldNativeCaptureSelection.DistanceFade(Options(), arena.Source));
        }
    }

    [Fact]
    public void ATwoDimensionalGameIsRefusedAsUnsupported()
    {
        var failure = Assert.Throws<NotSupportedException>(() =>
            ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "fallout1", root: TempRoot())));
        Assert.Contains("two-dimensional", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DetectionFindsTheInstallRootAtOrAboveTheDataRoot()
    {
        var root = TempRoot();
        Directory.CreateDirectory(Path.Combine(root, "SAVES"));
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "GLOBAL.BSA"), Array.Empty<byte>(),
                TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(root, "TEMPLATE.DAT"), Array.Empty<byte>(),
                TestContext.Current.CancellationToken);
            var direct = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: root));
            await using (direct.Source)
            {
                Assert.True(direct.Detected);
                Assert.Equal(BethesdaGame.Arena, direct.Source.Profile.Game);
                Assert.Equal(root, direct.Source.InstallRoot);
            }

            var below = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: Path.Combine(root, "SAVES")));
            await using (below.Source)
            {
                Assert.True(below.Detected);
                Assert.Equal(root, below.Source.InstallRoot);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The Steam wrapper and its data child resolve to the same source without a profile override.</summary>
    [Theory]
    [InlineData("ARENA")]
    [InlineData("arena")]
    public async Task ArenaWrapperResolvesTheSameInstallAsExplore(string child)
    {
        var root = TempRoot();
        var data = WriteRoutingMarkers(root, child, BethesdaGame.Arena);
        try
        {
            foreach (var selected in new[] { root, data })
            {
                var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: selected));
                await using (install.Source)
                {
                    Assert.True(install.Detected);
                    Assert.Equal(BethesdaGame.Arena, install.Source.Profile.Game);
                    Assert.Equal(data, install.Source.InstallRoot, ignoreCase: true);
                    Assert.Equal(ExploreSourcePlanner.Create(root).AssetPath, install.Source.InstallRoot, ignoreCase: true);
                }
            }

            var named = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: root));
            await using (named.Source)
            {
                Assert.False(named.Detected);
                Assert.Equal(root, named.Source.InstallRoot);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Neither an exact game root nor a containing install is displaced by an Arena child.</summary>
    [Theory]
    [InlineData(BethesdaGame.Arena, false)]
    [InlineData(BethesdaGame.Daggerfall, false)]
    [InlineData(BethesdaGame.Daggerfall, true)]
    public async Task ExistingInstallDetectionWinsOverArenaWrapper(BethesdaGame game, bool below)
    {
        var root = TempRoot();
        WriteRoutingMarkers(root, string.Empty, game);
        var selected = below ? Directory.CreateDirectory(Path.Combine(root, "SAVES")).FullName : root;
        WriteRoutingMarkers(selected, "ARENA", BethesdaGame.Arena);
        try
        {
            var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: selected));
            await using (install.Source)
            {
                Assert.True(install.Detected);
                Assert.Equal(game, install.Source.Profile.Game);
                Assert.Equal(root, install.Source.InstallRoot);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The wrapper fallback preserves Explore's complete-marker, depth and plugin-precedence boundaries.</summary>
    [Theory]
    [InlineData("incomplete")]
    [InlineData("other-name")]
    [InlineData("nested")]
    [InlineData("plugin")]
    [InlineData("ambiguous-plugins")]
    [InlineData("data-plugin")]
    [InlineData("data-ambiguous-plugins")]
    public void UnsupportedArenaWrappersRemainUsageErrors(string kind)
    {
        var root = TempRoot();
        var child = kind == "other-name" ? "other" : kind == "nested" ? "other/ARENA" : "ARENA";
        var data = WriteRoutingMarkers(root, child, BethesdaGame.Arena);
        try
        {
            if (kind == "incomplete") File.Delete(Path.Combine(data, "TEMPLATE.DAT"));
            if (kind.Contains("plugin", StringComparison.Ordinal))
            {
                var directory = kind.StartsWith("data-", StringComparison.Ordinal)
                    ? Directory.CreateDirectory(Path.Combine(root, "Data")).FullName : root;
                File.WriteAllBytes(Path.Combine(directory, "one.esm"), "TES4"u8.ToArray());
                if (kind.Contains("ambiguous", StringComparison.Ordinal))
                    File.WriteAllBytes(Path.Combine(directory, "two.esm"), "TES4"u8.ToArray());
            }
            Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string WriteRoutingMarkers(string root, string child, BethesdaGame game)
    {
        var install = Directory.CreateDirectory(Path.Combine(root,
            child.Replace('/', Path.DirectorySeparatorChar))).FullName;
        foreach (var marker in GameProfiles.For(game).InstallMarkers)
        {
            var file = Path.Combine(install, marker.Split('|')[0].Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, Array.Empty<byte>());
        }
        return install;
    }

    [Fact]
    public void AnUnrecognizedDirectoryIsAUsageErrorThatNamesTheProfileOption()
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var failure = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: root)));
            Assert.Contains("--profile", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     ⚑ A disc image that IS the install is detected without --profile, as Explore detects it: a synthetic
    ///     Brotherhood of Steel PS2 image (ISO 9660 with <c>SYSTEM.CNF</c>, <c>DATA/ALL.DDF</c> and one level) alone in
    ///     a directory resolves to Brotherhood of Steel with the image itself as the install root, the game and root of
    ///     the session Explore opens for the same path (<see cref="ExploreSourcePlanner" />, then
    ///     <see cref="BethesdaBrowseSource.Open" />), and the adapter lists the image's level from that root, which is
    ///     what <c>--list</c> prints.
    /// </summary>
    [Fact]
    public async Task ADiscImageThatIsTheInstallIsDetectedAsExploreDetectsIt()
    {
        using var disc = BosLevelWorldTestData.CreateDisc();
        var token = TestContext.Current.CancellationToken;
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: disc.Image));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc.Image), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Equal(["scene.collision"], install.Source.HiddenLayerSets);

            await using (var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc.Image, token)))
            {
                Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
                Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
            }

            var catalog = await install.Source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry(BosLevelWorldTestData.LevelId, out var level));
            Assert.True(level.HasScene3D);
        }
    }

    /// <summary>
    ///     ⚑ An Oblivion PSP UMD image that IS the install is detected without --profile, as Explore detects it: an ISO
    ///     9660 image of the synthetic UMD tree (<c>PSP_GAME</c> with <c>PARAM.SFO</c>, <c>SYSDIR/EBOOT.BIN</c> and a
    ///     <c>USRDIR/GR.ARC</c> holding four zones) alone in a directory resolves to Oblivion PSP with the image itself as
    ///     the install root, the game and root of the session Explore opens for the same path; the adapter lists the
    ///     tree's zones from the image, the pack read inside it. The near miss is the shared rule before the PSP readers
    ///     read an image: it named the game and refused the image (the usage error), and Explore opened it as a plain
    ///     archive.
    /// </summary>
    [Fact]
    public async Task AnOblivionPspUmdImageIsDetectedAsExploreDetectsIt()
    {
        using var tree = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(tree.Root);
        var token = TestContext.Current.CancellationToken;
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: disc.Image));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.OblivionPsp, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc.Image), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Equal("scene.editor", Assert.Single(install.Source.HiddenLayerSets));

            await using (var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc.Image, token)))
            {
                Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
                Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
            }

            var catalog = await install.Source.LoadCatalogAsync(token);
            Assert.Equal(["oblivion-psp/zone/gamma", "oblivion-psp/zone/delta", "oblivion-psp/zone/alpha",
                "oblivion-psp/zone/beta"], catalog.Entries.Select(static entry => entry.Id));
            Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alpha));
            Assert.True(alpha.HasScene3D);
        }
    }

    /// <summary>
    ///     ⚑ An image of the Arena CD's layout that IS the install is detected without --profile, as Explore detects it:
    ///     an ISO 9660 image of the synthetic Arena install (<see cref="ArenaDiscTestData" />: <c>GLOBAL.BSA</c> and
    ///     <c>TEMPLATE.DAT</c> at its root with the maps, PAL.COL and CITYDATA.00) alone in a directory resolves to Arena
    ///     with the image itself as the install root, the game and root of the session Explore opens for the same path;
    ///     the adapter lists the install's maps from the image (START.MIF loose at its root, BSBD01A.MIF only in its
    ///     GLOBAL.BSA). The near miss is the shared rule before Arena's readers read an image: it named the game and
    ///     refused the image (the usage error), and Explore opened it as a plain archive.
    /// </summary>
    [Fact]
    public async Task AnArenaDiscImageIsDetectedAsExploreDetectsIt()
    {
        using var disc = ArenaDiscTestData.Create();
        var token = TestContext.Current.CancellationToken;
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: disc.Image));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.Arena, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc.Image), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Empty(install.Source.HiddenLayerSets);

            await using (var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc.Image, token)))
            {
                Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
                Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
            }

            var catalog = await install.Source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var start));
            Assert.True(start.HasScene3D);
            Assert.True(catalog.TryGetEntry("arena/mif/BSBD01A.MIF", out _));
        }
    }

    /// <summary>
    ///     The Xbox disc is detected by its own descriptor: a synthetic trimmed XDVDFS image (<c>default.xbe</c> and
    ///     <c>resx/all.ddf</c>) that carries no ISO 9660 descriptor, so only the probe's XDVDFS gate admits it,
    ///     resolves to Brotherhood of Steel with the image as the install root.
    /// </summary>
    [Fact]
    public async Task AnXboxDiscImageIsDetectedByItsXdvdfsDescriptor()
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var image = BosLevelSceneXboxDiscFixture.Build(new Dictionary<string, byte[]>
            {
                ["default.xbe"] = [1, 2, 3, 4],
                ["resx/all.ddf"] = [5, 6, 7, 8]
            });
            Assert.False("CD001"u8.SequenceEqual(image.AsSpan(16 * 2048 + 1, 5)));
            var path = Path.Combine(root, "xbox.iso");
            await File.WriteAllBytesAsync(path, image, TestContext.Current.CancellationToken);

            var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: path));
            await using (install.Source)
            {
                Assert.True(install.Detected);
                Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, install.Source.Profile.Game);
                Assert.Equal(path, install.Source.InstallRoot);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     A file that is no install is not claimed, and the refusal is the usage error that names --profile: a file
    ///     named <c>.iso</c> with neither disc descriptor, one named <c>.chd</c> without the CHD header, and a
    ///     <c>.txt</c>, each alone in a directory with no install around it. A signature admits a file to the disc
    ///     probe, never its name.
    /// </summary>
    /// <param name="name">The file's name.</param>
    [Theory]
    [InlineData("disc.iso")]
    [InlineData("disc.chd")]
    [InlineData("notes.txt")]
    public void AFileThatIsNoInstallIsNotClaimed(string name)
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, name);
            File.WriteAllBytes(path, new byte[96 * 1024]);
            var failure = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: path)));
            Assert.Contains("--profile", failure.Message, StringComparison.Ordinal);
            Assert.Contains("no JAR or disc image", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     A disc image is claimed by its entries, not by being a disc image: an ISO 9660 image of another PS2 title
    ///     (<c>SYSTEM.CNF</c> and its executable, no <c>DATA/ALL.DDF</c>) passes the signature gate, is mounted and
    ///     listed, and matches no game's install markers, so it is the same usage error. The near miss of the detected
    ///     image: the Brotherhood of Steel boot marker alone claims nothing.
    /// </summary>
    [Fact]
    public void ADiscImageOfAnotherTitleIsNotClaimed()
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "other.iso");
            File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
            {
                ["SYSTEM.CNF"] = "BOOT2 = cdrom0:SLUS_999.99;1\n"u8.ToArray(),
                ["SLUS_999.99"] = [0, 1, 2, 3]
            }));
            var failure = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: path)));
            Assert.Contains("--profile", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     ⚑ A disc image Explore opens as a plain archive is refused here by the same rule, with its reason: an ISO 9660
    ///     image carrying Daggerfall's install markers (<c>ARENA2/ARCH3D.BSA</c> and <c>ARENA2/MAPS.BSA</c> at its root;
    ///     Daggerfall's readers read directories). The near miss: the disc probe names the game
    ///     (<see cref="ClassicSourceProbe.TryDetectDiscImage" />, asserted first), so a direct call to it, as the command
    ///     made before it shared Explore's rule, detects the game and opens its directory-only world adapter on the image;
    ///     the shared rule (<see cref="AssetBrowseSession.DetectInstallFile" />) refuses the image, so the usage error
    ///     names the game and why, and the session Explore opens for the same path carries no game. (An Oblivion PSP UMD
    ///     and the Arena CD were refused the same way until their readers read an image:
    ///     <see cref="AnOblivionPspUmdImageIsDetectedAsExploreDetectsIt" />,
    ///     <see cref="AnArenaDiscImageIsDetectedAsExploreDetectsIt" />.)
    /// </summary>
    /// <param name="game">The game whose install markers the image carries.</param>
    [Theory]
    [InlineData(BethesdaGame.Daggerfall)]
    public async Task ADiscImageExploreOpensAsAPlainArchiveIsRefusedWithTheSharedReason(BethesdaGame game)
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var token = TestContext.Current.CancellationToken;
            var path = Path.Combine(root, "disc.iso");
            await File.WriteAllBytesAsync(path, BosLevelSceneDiscFixture.Build(InstallMarkerEntries(game)), token);
            var probed = ClassicSourceProbe.TryDetectDiscImage(path);
            Assert.NotNull(probed);
            Assert.Equal(game, probed.Game);

            var failure = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: path)));
            Assert.Contains("disc image of " + game, failure.Message, StringComparison.Ordinal);
            Assert.Contains("read an install directory", failure.Message, StringComparison.Ordinal);
            Assert.Contains("--profile", failure.Message, StringComparison.Ordinal);

            await using (var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path, token)))
            {
                Assert.Null(browse.Session.Profile);
                Assert.Equal(Path.GetFullPath(path), browse.Session.SourcePath);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     --profile overrides detection: a named game opens the disc image as given, even when the image is another
    ///     game's install (Arena over the Brotherhood of Steel image), and naming the image's own game opens it
    ///     undetected.
    /// </summary>
    [Fact]
    public async Task ANamedGameOverridesTheDiscImagesOwn()
    {
        using var disc = BosLevelWorldTestData.CreateDisc();
        var named = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(profile: "arena", root: disc.Image));
        var own = ClassicWorldNativeCaptureSelection.ResolveInstall(
            Options(profile: "FalloutBrotherhoodOfSteel", root: disc.Image));
        await using (named.Source)
        await using (own.Source)
        {
            Assert.False(named.Detected);
            Assert.Equal(BethesdaGame.Arena, named.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc.Image), named.Source.InstallRoot);
            Assert.False(own.Detected);
            Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, own.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc.Image), own.Source.InstallRoot);
        }
    }

    /// <summary>
    ///     A file that lies in an install opens that install, as Explore's source planner opens it, so the disc rule
    ///     applies only to a file no install surrounds: the Brotherhood of Steel image inside an Arena install root
    ///     resolves to Arena at that root, the folder Explore plans for the same path.
    /// </summary>
    [Fact]
    public async Task AFileInsideAnInstallOpensTheInstallAsExploreDoes()
    {
        using var disc = BosLevelWorldTestData.CreateDisc();
        disc.Write("GLOBAL.BSA", Array.Empty<byte>());
        disc.Write("TEMPLATE.DAT", Array.Empty<byte>());
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: disc.Image));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.Arena, install.Source.Profile.Game);
            Assert.Equal(disc.Root, install.Source.InstallRoot);
        }

        var plan = ExploreSourcePlanner.Create(disc.Image, TestContext.Current.CancellationToken);
        Assert.Equal(ExploreAssetSourceKind.Folder, plan.AssetKind);
        Assert.Equal(disc.Root, plan.AssetPath);
    }

    /// <summary>
    ///     A JAR that is the install is recognized by Explore's rule as well (the JAR, then the disc image), so a
    ///     two-dimensional game's JAR is refused as two-dimensional (exit 2), as --profile refuses it, rather than
    ///     reported as no install: a zip whose entries are Oblivion mobile's install markers.
    /// </summary>
    [Fact]
    public void AJarThatIsATwoDimensionalGamesInstallIsRefusedAsTwoDimensional()
    {
        var root = TempRoot();
        Directory.CreateDirectory(root);
        try
        {
            var jar = Path.Combine(root, "game.jar");
            using (var zip = ZipFile.Open(jar, ZipArchiveMode.Create))
            {
                // Oblivion mobile's install markers (GameProfiles): everything is loose at the JAR's root.
                zip.CreateEntry("eso.ver");
                zip.CreateEntry("startup.scr");
                zip.CreateEntry("lang_0.txt");
            }

            var failure = Assert.Throws<NotSupportedException>(() =>
                ClassicWorldNativeCaptureSelection.ResolveInstall(Options(root: jar)));
            Assert.Contains("OblivionMobile", failure.Message, StringComparison.Ordinal);
            Assert.Contains("two-dimensional", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     The help names exactly the games --profile accepts, the registered games whose worlds offer 3D views
    ///     (<see cref="ClassicWorldNativeCaptureOptions.ThreeDimensionalProfileNames" />, which its refusals print),
    ///     so a new adapter fails here until the help names it; and it says a disc image is a data root.
    /// </summary>
    [Fact]
    public void TheHelpNamesTheThreeDimensionalGamesAndADiscImage()
    {
        var command = ClassicWorldNativeCaptureCommand.Create();
        var profile = command.Options.Single(option => option.Name == "--profile").Description ?? string.Empty;
        var games = Enum.GetNames<BethesdaGame>().ToHashSet(StringComparer.Ordinal);
        var named = profile.Split(HelpSeparators, StringSplitOptions.RemoveEmptyEntries).Where(games.Contains)
            .Order(StringComparer.Ordinal).ToList();

        Assert.Equal(ClassicWorldNativeCaptureOptions.ThreeDimensionalProfileNames().Split(", "), named);
        Assert.Contains(nameof(BethesdaGame.FalloutBrotherhoodOfSteel), named);
        Assert.DoesNotContain(nameof(BethesdaGame.Fallout1), named);
        Assert.Contains("disc image", Assert.Single(command.Arguments).Description ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Contains("--profile", command.Description ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, -1)]
    [InlineData(90, 0, 1, 0, 0)]
    [InlineData(-90, 0, -1, 0, 0)]
    [InlineData(180, 0, 0, 0, 1)]
    [InlineData(0, 45, 0, 0.70710678, -0.70710678)]
    [InlineData(90, -30, 0.8660254, -0.5, 0)]
    public void ExplicitPoseFacesYawRightOfTheMapsTopAndPitchUp(double yaw, double pitch, double x, double y,
        double z)
    {
        var pose = ClassicWorldNativeCaptureSelection.CreatePose(Document(), Vector3.UnitY,
            new ClassicWorldCapturePose(10, 20, 30, yaw, pitch));
        Assert.Equal(new Vector3(10, 20, 30), pose.Position);
        Assert.Equal(x, pose.Forward.X, 1e-5);
        Assert.Equal(y, pose.Forward.Y, 1e-5);
        Assert.Equal(z, pose.Forward.Z, 1e-5);
    }

    /// <summary>The explicit pose retains both an optional custom lens and the unchanged null-default lens.</summary>
    /// <param name="verticalFieldOfViewRadians">The document's optional vertical field of view.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(0.5289f)]
    public void ExplicitPoseGoesThroughTheSharedStartCameraPlan(float? verticalFieldOfViewRadians)
    {
        var document = Document(verticalFieldOfViewRadians);
        var up = Vector3.UnitY;
        var pose = ClassicWorldNativeCaptureSelection.CreatePose(document, up,
            new ClassicWorldCapturePose(10, 20, 30, 90, 0));
        var framed = ClassicWorldNativeCaptureSelection.WithStartPose(document, pose);
        Assert.Same(pose, framed.StartPose);
        Assert.NotSame(pose, document.StartPose);
        Assert.Equal(verticalFieldOfViewRadians, framed.VerticalFieldOfViewRadians);
        Assert.Same(document.Coordinates, framed.Coordinates);
        Assert.Same(document.Units, framed.Units);
        Assert.Same(document.Bounds, framed.Bounds);
        Assert.Equal(document.WorldUp, framed.WorldUp);
        Assert.Equal(document.Instances.Count, framed.Instances.Count);
        Assert.Equal(document.Instances[0].Id, framed.Instances[0].Id);
        var motion = WorldSceneCameraPlan.CreateMotionOptions(framed, up);
        var camera = WorldSceneCameraPlan.CreateStartCamera(framed, up, motion, 16f / 9);
        Assert.Equal(new Vector3(10, 20, 30), camera.Pose.Position);
        Assert.Equal(1, camera.Pose.Forward.X, 1e-5);
        Assert.Equal(0, camera.Pose.Forward.Y, 1e-5);
        Assert.Equal(0, camera.Pose.Forward.Z, 1e-5);
        var expectedFieldOfView = verticalFieldOfViewRadians ?? WorldSceneCameraPlan.FieldOfViewRadians;
        Assert.Equal(expectedFieldOfView, camera.Lens.VerticalExtent);
        Assert.True(camera.Lens.IsPerspective);
        Assert.False(camera.Lens.IsAuthored);
        var start = WorldSceneCameraPlan.CreateStartCamera(document, up, motion, 16f / 9);
        Assert.Equal(Vector3.Zero, start.Pose.Position);
        Assert.Equal(expectedFieldOfView, start.Lens.VerticalExtent);
    }

    /// <summary>
    ///     The copy an explicit pose makes keeps the document's view shape: none for a document that states none, and
    ///     Stormhold's and Dawnstar's 176 / 156 (1.1282051282051282) for one that states it, so an explicit pose is
    ///     framed as the start pose is. Control that must fail: a copy without the member gives null in the second case.
    /// </summary>
    /// <param name="preferredAspectRatio">The document's optional view shape.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(1.1282051282051282)]
    public void ExplicitPoseKeepsTheDeclaredFrame(double? preferredAspectRatio)
    {
        var document = Document(null, preferredAspectRatio);
        var pose = new CameraPose(new Vector3(1, 2, 3), -Vector3.UnitZ, Vector3.UnitY);

        var framed = ClassicWorldNativeCaptureSelection.WithStartPose(document, pose);

        Assert.Equal(preferredAspectRatio, document.PreferredAspectRatio);
        Assert.Equal(preferredAspectRatio, framed.PreferredAspectRatio);
    }

    /// <summary>
    ///     The capture frames a scene that states its game's view shape as Explore &gt; Maps' presenter does by default,
    ///     unless the request fills the output. Worked by hand from Shared's SceneViewportFraming.Resolve (the limited
    ///     side rounded down): at 1920 x 1080 the surface's 1.7777778 exceeds 176 / 156 = 1.1282051, so the width is
    ///     floor(1080 x 1.1282051) = floor(1218.46) = 1218 and the aspect 1218 / 1080 = 1.1277778 (351 bar columns on
    ///     each side); at 1000 x 2000 the height is floor(1000 / 1.1282051) = floor(886.36) = 886, the aspect
    ///     1000 / 886; at 1001 x 777 (the surface's 1.2882883) the width is floor(777 x 1.1282051) = floor(876.62)
    ///     = 876, the aspect 876 / 777 (62 bar columns on the left, 63 on the right); at 600 x 800 the height is
    ///     floor(600 / 1.1282051) = floor(531.82) = 531, the aspect 600 / 531; without a shape the aspect is the
    ///     output's, 1920 / 1080. A synthetic Arena level's scene states no shape, so its capture keeps the output's
    ///     aspect, as before. Controls that must fail: the output's aspect for a framed scene (1.7777778);
    ///     the fill flag ignored (176 / 156 instead of null); width and height swapped, 156 / 176, which gives
    ///     floor(1080 x 0.8863636) = 957 columns, 957 / 1080; the limited side rounded to nearest instead of down
    ///     (877 / 777 and 600 / 532, the two sizes whose limited side has a fraction above one half).
    /// </summary>
    [Fact]
    public void CaptureFramesADeclaringSceneUnlessItFills()
    {
        const double shape = 176d / 156;
        var framed = ClassicWorldNativeCaptureSelection.CameraAspect(1920, 1080, shape);
        Assert.Equal(1218f / 1080, framed);
        Assert.Equal(1.1277778, framed, 1e-6);
        Assert.NotEqual(1920f / 1080, framed);
        Assert.Equal(1920f / 1080, ClassicWorldNativeCaptureSelection.CameraAspect(1920, 1080, null));
        Assert.Equal(1000f / 886, ClassicWorldNativeCaptureSelection.CameraAspect(1000, 2000, shape));
        Assert.Equal(957f / 1080, ClassicWorldNativeCaptureSelection.CameraAspect(1920, 1080, 156d / 176));
        Assert.Equal(876f / 777, ClassicWorldNativeCaptureSelection.CameraAspect(1001, 777, shape));
        Assert.Equal(600f / 531, ClassicWorldNativeCaptureSelection.CameraAspect(600, 800, shape));

        Assert.Equal<double?>(shape, ClassicWorldNativeCaptureSelection.PreferredAspect(Document(null, shape), false));
        Assert.Null(ClassicWorldNativeCaptureSelection.PreferredAspect(Document(null, shape), true));
        Assert.Null(ClassicWorldNativeCaptureSelection.PreferredAspect(Document(), false));

        var arena = ArenaWorldSceneBuilder.Build(ArenaWorldTestData.Level(ArenaWorldTestData.Planes(2, 2)),
            new NoModels());
        Assert.Null(arena.PreferredAspectRatio);
        var arenaAspect = ClassicWorldNativeCaptureSelection.PreferredAspect(arena, false);
        Assert.Null(arenaAspect);
        Assert.Equal(1920f / 1080, ClassicWorldNativeCaptureSelection.CameraAspect(1920, 1080, arenaAspect));
    }

    /// <summary>
    ///     --fill-view is an optional switch: absent, the capture frames a scene that states its view shape (the viewer's
    ///     default); given bare before another option, it is set and that option keeps its value. Control that must
    ///     fail: a command that never registers the option (Single throws).
    /// </summary>
    [Fact]
    public void FillViewIsAnOptionalSwitch()
    {
        var command = ClassicWorldNativeCaptureCommand.Create();
        var fill = Assert.IsType<Option<bool>>(command.Options.Single(option => option.Name == "--fill-view"));
        var size = Assert.IsType<Option<string>>(command.Options.Single(option => option.Name == "--size"));

        var framed = command.Parse("root -e start -o out.png");
        Assert.Empty(framed.Errors);
        Assert.False(framed.GetValue(fill));
        var filled = command.Parse("root -e start -o out.png --fill-view --size 800x600");
        Assert.Empty(filled.Errors);
        Assert.True(filled.GetValue(fill));
        Assert.Equal("800x600", filled.GetValue(size));
        Assert.False(Options().FillsView);
    }

    /// <summary>
    ///     --no-fog is an optional switch: absent, a Stormhold or Dawnstar capture draws its fog (the viewer's default);
    ///     given bare before another option, it is set and that option keeps its value. Control that must fail: a command
    ///     that never registers the option (Single throws).
    /// </summary>
    [Fact]
    public void NoFogIsAnOptionalSwitch()
    {
        var command = ClassicWorldNativeCaptureCommand.Create();
        var noFog = Assert.IsType<Option<bool>>(command.Options.Single(option => option.Name == "--no-fog"));
        var size = Assert.IsType<Option<string>>(command.Options.Single(option => option.Name == "--size"));

        var fogged = command.Parse("root -e start -o out.png");
        Assert.Empty(fogged.Errors);
        Assert.False(fogged.GetValue(noFog));
        var plain = command.Parse("root -e start -o out.png --no-fog --size 800x600");
        Assert.Empty(plain.Errors);
        Assert.True(plain.GetValue(noFog));
        Assert.Equal("800x600", plain.GetValue(size));
        Assert.False(Options().NoFog);
    }

    /// <summary>
    ///     The copy an explicit pose makes keeps the document's walk: its ground collision (Redguard's terrain, B13), motion
    ///     options and walk body, or its full collision, each as the same instance and never the other kind.
    /// </summary>
    [Fact]
    public void ExplicitPoseKeepsTheDocumentsWalk()
    {
        var terrain = new RedguardTerrainCollision(RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD"));
        var ground = new WorldSceneGroundCollision(terrain, RedguardWorldSceneBuilder.TerrainLayerSet);
        var source = Document();
        var pose = new CameraPose(new Vector3(1, 2, 3), -Vector3.UnitZ, Vector3.UnitY);
        var walked = new WorldSceneDocument(source.Coordinates, source.WorldUp, source.Units, source.Bounds)
        {
            Instances = source.Instances, GroundCollision = ground, MotionOptions = RedguardWalkMotion.Options,
            WalkBody = RedguardWalkMotion.Body
        };

        var framed = ClassicWorldNativeCaptureSelection.WithStartPose(walked, pose);

        Assert.Same(ground, framed.GroundCollision);
        Assert.Null(framed.Collision);
        Assert.True(framed.CanWalk);
        Assert.Same(RedguardWalkMotion.Options, framed.MotionOptions);
        Assert.Same(RedguardWalkMotion.Body, framed.WalkBody);
        var whole = new WorldSceneDocument(source.Coordinates, source.WorldUp, source.Units, source.Bounds)
        {
            Instances = source.Instances, Collision = terrain
        };
        var wholeFramed = ClassicWorldNativeCaptureSelection.WithStartPose(whole, pose);
        Assert.Same(terrain, wholeFramed.Collision);
        Assert.Null(wholeFramed.GroundCollision);
    }

    [Fact]
    public void TheLargestOutputFitsTheStatedBudgets()
    {
        const long side = ClassicWorldNativeCaptureOptions.MaximumDimension;
        const long pixels = side * side * 4;
        Assert.Equal(64L * 1024 * 1024, pixels);
        Assert.True(ClassicWorldNativeCaptureOptions.MaximumTargetBytes >= pixels + 64 * 1024 + 256);
        Assert.True(ClassicWorldNativeCaptureOptions.MaximumReadbackBytes >= 2 * pixels + 64 * 1024);
        Assert.True(ClassicWorldNativeCaptureOptions.MaximumPngBytes >= pixels);
        Assert.Equal(4096, ClassicWorldNativeCaptureOptions.MaximumPlacements);
        Assert.Equal(1920, ClassicWorldNativeCaptureOptions.DefaultWidth);
        Assert.Equal(1080, ClassicWorldNativeCaptureOptions.DefaultHeight);
        Assert.Equal(256L * 1024 * 1024, ClassicWorldNativeCaptureOptions.PreparationSampleBytes);
        Assert.Equal(512UL * 1024 * 1024, ClassicWorldNativeCaptureOptions.LimitTextureBytes);
    }

    private static string TempRoot()
    {
        return Path.Combine(Path.GetTempPath(), "classic-world-capture-" + Guid.NewGuid().ToString("N"));
    }

    /// <summary>The entries of a synthetic disc image carrying a game's install markers, as <c>GameProfiles</c> declares them.</summary>
    /// <param name="game">Daggerfall (its <c>ARENA2</c> archives at the image's root).</param>
    /// <returns>Slash-separated paths, upper case like the discs, to bytes.</returns>
    private static Dictionary<string, byte[]> InstallMarkerEntries(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Daggerfall => new Dictionary<string, byte[]>
            {
                ["ARENA2/ARCH3D.BSA"] = [0, 1, 2, 3],
                ["ARENA2/MAPS.BSA"] = [4, 5, 6, 7]
            },
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "No synthetic disc layout for this game.")
        };
    }

    /// <summary>A capture request with a fog choice and the layer sets it names; nothing else is set.</summary>
    /// <param name="noFog">Whether the request carries --no-fog.</param>
    /// <param name="hidden">The --hide-layer sets, or null for none.</param>
    /// <returns>The options.</returns>
    private static ClassicWorldNativeCaptureOptions FogOptions(bool noFog, IReadOnlyList<string>? hidden = null)
    {
        return new ClassicWorldNativeCaptureOptions("install", null, "arena/mif/START.MIF", "capture.png", false, null,
            null)
        {
            NoFog = noFog,
            HiddenLayerSets = hidden ?? [],
        };
    }

    private static ClassicWorldNativeCaptureOptions Options(string? profile = null,
        string? entry = "arena/mif/START.MIF", string? output = "capture.png", bool list = false,
        string? size = null, IReadOnlyList<string>? pose = null, string root = "install")
    {
        return new ClassicWorldNativeCaptureOptions(root, profile, entry, output, list, size, pose);
    }

    private static WorldCatalog Catalog()
    {
        return new WorldCatalog(0, [new WorldCatalogGroup("maps", "Maps")],
        [
            new WorldEntry("arena/mif/START.MIF", "Start (START.MIF)", WorldEntryKind.Level, "maps",
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, 0),
            new WorldEntry("arena/mif/STARTDUNGEON.MIF", "Start Dungeon", WorldEntryKind.Level, "maps",
                WorldCapabilities.Scene3D, 0) { Detail = "STARTDUNGEON.MIF" },
            new WorldEntry("daggerfall/world", "World map", WorldEntryKind.Exterior, "maps", WorldCapabilities.Map2D,
                0),
            new WorldEntry("arena/city/plain", "Plain", WorldEntryKind.Other, "maps", WorldCapabilities.None, 0)
                { UnavailableReason = "not generated" }
        ]);
    }

    /// <summary>A Y-up document whose map's vertical axis is +Z, so the plan's front is -Z and right is +X.</summary>
    /// <param name="verticalFieldOfViewRadians">The optional vertical field of view; null retains the default.</param>
    /// <param name="preferredAspectRatio">The optional source frame; null fills the view.</param>
    /// <returns>The synthetic world document.</returns>
    private static WorldSceneDocument Document(float? verticalFieldOfViewRadians = null,
        double? preferredAspectRatio = null)
    {
        var coordinates = new MapCoordinateSpace("test/world", null, "unit", Vector3.Zero, Vector3.UnitX,
            Vector3.UnitZ);
        return new WorldSceneDocument(coordinates, Vector3.UnitY,
            new SceneUnits(1, SceneValueProvenance.Assumed, "test"),
            new Bounds3(new Vector3(-100), new Vector3(100)))
        {
            Instances = [new WorldSceneInstance(7, "model/a", Matrix4x4.Identity)],
            StartPose = new CameraPose(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY),
            VerticalFieldOfViewRadians = verticalFieldOfViewRadians,
            PreferredAspectRatio = preferredAspectRatio
        };
    }

    /// <summary>A content provider with no models (the Arena scene builder never loads one).</summary>
    private sealed class NoModels : IWorldSceneContentProvider
    {
        /// <inheritdoc />
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        /// <inheritdoc />
        public ValueTask<Slfx77.Multitool.Core.Media.DecodedImage?> LoadSpriteAsync(string spriteKey,
            CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<Slfx77.Multitool.Core.Media.DecodedImage?>(null);
        }
    }
}
