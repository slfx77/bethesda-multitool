using System.CommandLine;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Checks the portable half of <c>render classic-world</c>: option admission, entry selection, install resolution,
///     the explicit pose through the shared camera plan, the stated budgets and the portable refusal. Nothing here needs
///     native hardware or a game install.
/// </summary>
public sealed class ClassicWorldNativeCaptureCommandTests
{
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

    [Fact]
    public void ExplicitPoseGoesThroughTheSharedStartCameraPlan()
    {
        var document = Document();
        var up = Vector3.UnitY;
        var pose = ClassicWorldNativeCaptureSelection.CreatePose(document, up,
            new ClassicWorldCapturePose(10, 20, 30, 90, 0));
        var framed = ClassicWorldNativeCaptureSelection.WithStartPose(document, pose);
        Assert.Same(pose, framed.StartPose);
        Assert.NotSame(pose, document.StartPose);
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
        var start = WorldSceneCameraPlan.CreateStartCamera(document, up, motion, 16f / 9);
        Assert.Equal(Vector3.Zero, start.Pose.Position);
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
    private static WorldSceneDocument Document()
    {
        var coordinates = new MapCoordinateSpace("test/world", null, "unit", Vector3.Zero, Vector3.UnitX,
            Vector3.UnitZ);
        return new WorldSceneDocument(coordinates, Vector3.UnitY,
            new SceneUnits(1, SceneValueProvenance.Assumed, "test"),
            new Bounds3(new Vector3(-100), new Vector3(100)))
        {
            Instances = [new WorldSceneInstance(7, "model/a", Matrix4x4.Identity)],
            StartPose = new CameraPose(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY)
        };
    }
}
