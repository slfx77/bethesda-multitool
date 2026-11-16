// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The <c>--view</c> option of <c>render world-terrain</c> (FO76-GROUND-CLI design D1): its words and default,
///     the refusals of the perspective view before any source or destination access, its resolve for a perspective
///     view, and the portable build's exit 2. The Windows-only capture path is pinned by
///     WorldTerrainGridsCaptureSourceContractTests.
/// </summary>
public sealed class WorldTerrainGridsViewTests
{
    /// <summary>
    ///     Both commands take --view with orthographic by default, so every existing command line parses as it did and
    ///     maps to the orthographic view, and perspective parses on both (render world refuses it in ValidateView, with
    ///     a stated reason, not as an unknown option). Near misses: a perspective default, and the option missing from
    ///     world (a parser error in place of the stated refusal).
    /// </summary>
    [Fact]
    public void View_DefaultsToOrthographicOnBothCommands()
    {
        Command[] commands =
        [
            WorldTerrainNativeCaptureCommand.Create(),
            WorldTerrainNativeCaptureCommand.CreateWorld()
        ];
        foreach (var capture in commands)
        {
            var parsed = capture.Parse(Arguments("source.esm", "preview.png"));
            Assert.Empty(parsed.Errors);
            var view = ViewOption(capture);
            Assert.Equal("orthographic", parsed.GetValue(view));
            Assert.Equal(DetailView.Orthographic,
                WorldTerrainNativeCaptureCommand.ParseView(parsed.GetValue(view)!));

            var perspective = capture.Parse([.. Arguments("source.esm", "preview.png"), "--view", "perspective"]);
            Assert.Empty(perspective.Errors);
            Assert.Equal(DetailView.Perspective,
                WorldTerrainNativeCaptureCommand.ParseView(perspective.GetValue(view)!));
        }
    }

    /// <summary>
    ///     render world refuses perspective before any file access with its own stated reason (exit 1), whatever else
    ///     is given, and admits orthographic with every option as today. Near misses: the world-terrain refusal text,
    ///     a refusal of the orthographic view, and the refusal left until after the source is loaded.
    /// </summary>
    [Fact]
    public async Task View_RenderWorldRefusesPerspectiveWithAStatedReason()
    {
        var refusal = Assert.Throws<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateView(
            DetailView.Perspective, true, false, null, null, null));
        Assert.Equal(EnglishResources.All["Cli_WorldNative_ViewRefused"], refusal.Message);
        WorldTerrainNativeCaptureCommand.ValidateView(DetailView.Orthographic, true, true, 12f, "NVWastelandClear",
            _oneLoadOrderEntry);

        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat(_perspectiveArguments).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.CreateWorld().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     Only the two words parse: another is the parser's error naming it, and the mapping refuses it too. Near
    ///     misses: an option without the value list, and a mapping that reads an unknown word as orthographic.
    /// </summary>
    [Theory]
    [InlineData("isometric")]
    [InlineData("Perspective")]
    public void View_OtherWordsAreRefused(string value)
    {
        var parsed = WorldTerrainNativeCaptureCommand.Create()
            .Parse([.. Arguments("source.esm", "preview.png"), "--view", value]);
        Assert.Contains(parsed.Errors, error => error.Message.Contains($"'{value}'", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ParseView(value));
    }

    /// <summary>
    ///     The perspective view refuses --water, --hour, --weather and --load-order, naming the first present (in that
    ///     order); the orthographic view admits all four as today. Near misses: a refusal that names another option,
    ///     and a refusal applied to the orthographic view.
    /// </summary>
    [Theory]
    [InlineData(true, null, null, false, "--water")]
    [InlineData(false, 12f, null, false, "--hour")]
    [InlineData(false, 12f, "NVWastelandClear", false, "--hour")]
    [InlineData(false, null, "NVWastelandClear", false, "--weather")]
    [InlineData(false, null, null, true, "--load-order")]
    public void ValidateView_RefusesWhatTheGridsCannotHonor(bool water, float? hour, string? weather,
        bool withLoadOrder, string named)
    {
        string[]? loadOrder = withLoadOrder ? _oneLoadOrderEntry : null;
        var refusal = Assert.Throws<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateView(
            DetailView.Perspective, false, water, hour, weather, loadOrder));
        Assert.Equal(EnglishResources.All["Cli_WorldTerrain_ViewRefused"].Replace("{0}", named,
            StringComparison.Ordinal), refusal.Message);

        WorldTerrainNativeCaptureCommand.ValidateView(DetailView.Orthographic, false, water, hour, weather,
            loadOrder);
    }

    /// <summary>
    ///     The perspective view of world-terrain with none of the four options is admitted; an unnamed view is a
    ///     programming error.
    /// </summary>
    [Fact]
    public void ValidateView_AdmitsThePlainPerspectiveRequest()
    {
        WorldTerrainNativeCaptureCommand.ValidateView(DetailView.Perspective, false, false, null, null, null);
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldTerrainNativeCaptureCommand.ValidateView(
            DetailView.Unset, false, false, null, null, null));
    }

    /// <summary>
    ///     Each refusal exits 1 before any source or destination is touched, on every platform (the checks run before
    ///     the Windows-only capture). Near miss: the refusal left to the capture, after the source is loaded.
    /// </summary>
    [Theory]
    [InlineData("--water", null)]
    [InlineData("--hour", "12")]
    [InlineData("--load-order", "missing.esm")]
    public async Task View_PerspectiveRefusalsExitOneBeforeCreatingOutput(string option, string? value)
    {
        var root = UncreatedDirectory();
        var extra = new List<string> { option };
        if (value is not null)
        {
            extra.Add(value);
        }

        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat(_perspectiveArguments).Concat(extra).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     An admitted perspective request in the portable build returns 2 (the Windows build only) without opening the
    ///     missing source or creating the output folder. Near miss: a refusal (exit 1) of the plain request.
    /// </summary>
    [Fact]
    public async Task View_PortablePerspectiveReportsUnavailableWithoutFileAccess()
    {
        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat(_perspectiveQualityArguments).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     For the perspective view the one resolve applies Ground detail and the View rows on Fallout 76: saved
    ///     Ground detail 16 cells draws a level 0 of 16 x 256 = 4,096 texels, saved Draw distance 40 cells with LOD
    ///     distance Never gives a draw distance of 40 x 4,096 = 163,840 units, and the receipt prints that distance and
    ///     the three rows as applying and changed. Near misses: the orthographic resolve (Ground detail at the game's
    ///     1,024 texels, no draw distance), and a receipt that keeps renderDistanceUnits null.
    /// </summary>
    [Fact]
    public void ResolveDetail_PerspectiveAppliesGroundDetailAndTheDrawDistance()
    {
        var saved = new InMemorySettingsSource(new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never,
            GroundDetail = DetailValue.Of(16f)
        });
        var resolved = WorldTerrainNativeCaptureCommand.ResolveDetail(DetailMode.Saved, BethesdaGame.Fallout76,
            saved, NoWarning, DetailView.Perspective);

        Assert.Equal(1, saved.Reads);
        Assert.Equal(new ResolvedDetailValue<DetailValue>(DetailValue.Of(16f), DetailSource.Saved, true, true),
            resolved.GroundDetail);
        Assert.True(resolved.DrawDistance.Applies);
        Assert.Equal(4096, GroundDetail.Level0Width(resolved));
        var units = TerrainClipmapCaptureCamera.RenderDistanceUnits(resolved);
        Assert.Equal(163840f, units);
        var receipt = DetailReceipt.Line(resolved, units, null, null);
        Assert.Contains("detail.changedRows=[DrawDistance, LodDistance, GroundDetail]", receipt,
            StringComparison.Ordinal);
        Assert.Contains("detail.renderDistanceUnits=163840;", receipt, StringComparison.Ordinal);
        Assert.Contains("detail.groundDetail={value=16, source=changed, applies=true, gameRead=true}", receipt,
            StringComparison.Ordinal);

        // The default (today's callers) still resolves for an orthographic capture: the game's width, no distance.
        var orthographic = WorldTerrainNativeCaptureCommand.ResolveDetail(DetailMode.Saved, BethesdaGame.Fallout76,
            saved, NoWarning);
        Assert.False(orthographic.GroundDetail.Applies);
        Assert.Equal(1024, GroundDetail.Level0Width(orthographic));
        Assert.False(orthographic.DrawDistance.Applies);
    }

    /// <summary>The option's help is one authored catalog entry, shared by both commands (never a literal).</summary>
    [Fact]
    public void View_DescriptionIsTheAuthoredEntry()
    {
        Assert.Equal(EnglishResources.All["Cli_WorldTerrain_View"],
            ViewOption(WorldTerrainNativeCaptureCommand.Create()).Description);
        Assert.Equal(EnglishResources.All["Cli_WorldTerrain_View"],
            ViewOption(WorldTerrainNativeCaptureCommand.CreateWorld()).Description);
    }

    private static readonly string[] _oneLoadOrderEntry = ["FalloutNV.esm"];

    private static readonly string[] _perspectiveArguments = ["--view", "perspective"];

    private static readonly string[] _perspectiveQualityArguments = ["--view", "perspective", "--detail", "quality"];

    private static string[] Arguments(string input, string output) =>
        [input, "--worldspace", "TestWorld", "--output", output, "--x", "0", "--y", "0"];

    private static Option<string> ViewOption(Command capture) =>
        Assert.IsType<Option<string>>(capture.Options.Single(candidate => candidate.Name == "--view"));

    private static void NoWarning(string message) => Assert.Fail("Unexpected warning: " + message);

    private static string UncreatedDirectory() =>
        Path.Combine(Path.GetTempPath(), "bmt-grids-view-" + Guid.NewGuid().ToString("N"));

    /// <summary>An in-memory saved-settings source that counts its reads (tests never read the user's file).</summary>
    private sealed class InMemorySettingsSource(ViewerDetailSettings settings) : IViewerDetailSettingsSource
    {
        internal int Reads { get; private set; }

        public ViewerDetailSettings Read(Action<string> warn)
        {
            Reads++;
            return settings;
        }
    }
}
