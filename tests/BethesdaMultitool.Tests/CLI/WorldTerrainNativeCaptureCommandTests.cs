// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Tests.Core.WorldData.Detail;
using ImageMagick;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Portable admission, source/context selection, native camera math and complete PNG publication.</summary>
public sealed class WorldTerrainNativeCaptureCommandTests
{
    /// <summary>A native capture cannot invent its world, cell origin or destination.</summary>
    [Theory]
    [InlineData("--worldspace")]
    [InlineData("--output")]
    [InlineData("--x")]
    [InlineData("--y")]
    public void WorldRegionAndDestinationMustBeExplicit(string omitted)
    {
        var arguments = Arguments("source.esm", "preview.png").ToList();
        arguments.RemoveRange(arguments.IndexOf(omitted), 2);
        Assert.NotEmpty(WorldTerrainNativeCaptureCommand.Create().Parse(arguments.ToArray()).Errors);
    }

    /// <summary>The render family retains existing routes and separates cell extent from pixel resolution.</summary>
    [Fact]
    public void RegistrationPreservesExistingRoutesAndUsesBoundedDefaults()
    {
        var render = RenderCommand.Create();
        Assert.Contains(render.Subcommands, command => command.Name == "npc");
        Assert.Contains(render.Subcommands, command => command.Name == "classic-world");
        var capture = Assert.Single(render.Subcommands, command => command.Name == "world-terrain");
        var parsed = capture.Parse(Arguments("source.esm", "preview.png"));
        Assert.Empty(parsed.Errors);
        var cells = Assert.IsType<Option<int>>(capture.Options.Single(option => option.Name == "--cells"));
        var pixels = Assert.IsType<Option<int>>(capture.Options.Single(option => option.Name == "--size"));
        Assert.Equal(4, parsed.GetValue(cells));
        Assert.Equal(1024, parsed.GetValue(pixels));
        var imageSpace = Assert.IsType<Option<string>>(capture.Options.Single(option => option.Name == "--imagespace"));
        Assert.Equal("none", parsed.GetValue(imageSpace));
        var water = Assert.IsType<Option<bool>>(capture.Options.Single(option => option.Name == "--water"));
        Assert.False(parsed.GetValue(water));
        var wet = capture.Parse([.. Arguments("source.esm", "preview.png"), "--water"]);
        Assert.Empty(wet.Errors);
        Assert.True(wet.GetValue(water));
        // --hour and --weather are absent by default, so the neutral capture's options are unchanged.
        var hour = Assert.IsType<Option<float?>>(capture.Options.Single(option => option.Name == "--hour"));
        var weather = Assert.IsType<Option<string?>>(capture.Options.Single(option => option.Name == "--weather"));
        Assert.Null(parsed.GetValue(hour));
        Assert.Null(parsed.GetValue(weather));
        var lit = capture.Parse([.. Arguments("source.esm", "preview.png"), "--hour", "19.5", "--weather", "NVWastelandClear"]);
        Assert.Empty(lit.Errors);
        Assert.Equal(19.5f, lit.GetValue(hour));
        Assert.Equal("NVWastelandClear", lit.GetValue(weather));
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", int.MinValue + 2, int.MaxValue - 2,
            1, 64, "preview.PNG");
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", 0, 0, 1, 64, "preview.png",
            hour: 0f, weather: "NVWastelandClear");
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", 0, 0, 1, 64, "preview.png", hour: 23.99f);
    }

    /// <summary>
    ///     --weather needs --hour, and the hour must be a finite game hour in [0, 24); each refuses with exit 1
    ///     before any source or destination is touched, on every platform (the checks run before the Windows-only
    ///     capture). Near miss: hour 0 and 23.99 are admitted (RegistrationPreservesExistingRoutesAndUsesBoundedDefaults).
    /// </summary>
    [Theory]
    [InlineData("--weather", "NVWastelandClear")]
    [InlineData("--hour", "24")]
    [InlineData("--hour", "1e9")]
    public async Task LightingRequestsRefuseBeforeCreatingOutput(string option, string value)
    {
        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat([option, value]).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Hours outside [0, 24), non-finite hours and a blank weather selector are refused by admission.</summary>
    [Theory]
    [InlineData(24f, null)]
    [InlineData(-1f, null)]
    [InlineData(float.NaN, null)]
    [InlineData(float.PositiveInfinity, null)]
    [InlineData(12f, " ")]
    [InlineData(null, "NVWastelandClear")]
    public void InvalidLightingRequestIsRejected(float? hour, string? weather)
    {
        Assert.ThrowsAny<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateOptions(
            "TestWorld", 0, 0, 1, 1024, "preview.png", hour: hour, weather: weather));
    }

    /// <summary>
    ///     T13 (design PERF-PRESETS 8): with no --detail both capture commands resolve Faithful with no row changed and
    ///     never read the saved settings, even when they hold Quality. Fallout 4's Merged models is (true, Default, true,
    ///     true), what P1's capture drew, and the receipt says faithful with no changed row. Near misses: a default that
    ///     reads the saved settings (one read, preset quality, Merged models off), the withdrawn default word "defaults",
    ///     and a receipt that names the mode "defaults".
    /// </summary>
    [Fact]
    public void Detail_DefaultIsFaithfulAndNeverReadsTheSavedSettings()
    {
        foreach (var capture in new[] { WorldTerrainNativeCaptureCommand.Create(), WorldTerrainNativeCaptureCommand.CreateWorld() })
        {
            var parsed = capture.Parse(Arguments("source.esm", "preview.png"));
            Assert.Empty(parsed.Errors);
            var detail = DetailOption(capture);
            Assert.Equal("faithful", parsed.GetValue(detail));
            Assert.Equal(DetailMode.Defaults, WorldTerrainNativeCaptureCommand.ParseDetailMode(parsed.GetValue(detail)!));
        }

        var saved = new InMemorySettingsSource(new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = false });
        var warnings = new List<string>();
        var resolved = WorldTerrainNativeCaptureCommand.ResolveDetail(DetailMode.Defaults, BethesdaGame.Fallout4, saved,
            warnings.Add);

        Assert.Equal(0, saved.Reads);
        Assert.Equal(DetailMode.Defaults, resolved.Mode);
        Assert.Equal(DetailPreset.Faithful, resolved.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
        Assert.Equal("detail.mode=faithful; detail.preset=faithful; detail.changedRows=[]; " +
                     "detail.mergedModels={value=true, source=preset, applies=true, gameRead=true}" + NoHostValues +
                     OrthographicViewRows,
            CommandLineReceipt(resolved));
        Assert.Empty(warnings);
    }

    /// <summary>
    ///     T13: --detail quality and --detail performance resolve those presets and never read the saved settings:
    ///     Fallout 4's Merged models is the owner's Quality value (Default, applying, its game value read) under Quality
    ///     and the owner's Performance value under Performance (<see cref="ViewerDetailPresetsTests.OwnerTable" />, the
    ///     one place the owner's values are written in the tests). Near misses: GameRead false under Quality (a
    ///     preset-dependent GameRead, review M2), the saved settings read for a preset mode, and Quality and Performance
    ///     mapped to each other (the preset word and Preset differ).
    /// </summary>
    [Fact]
    public void Detail_PresetValuesResolveThosePresetsWithoutReadingTheSavedSettings()
    {
        var owner = ViewerDetailPresetsTests.OwnerTable;
        var capture = WorldTerrainNativeCaptureCommand.CreateWorld();
        var detail = DetailOption(capture);
        var saved = new InMemorySettingsSource(new ViewerDetailSettings { MergedModels = false });

        var quality = capture.Parse([.. Arguments("source.esm", "preview.png"), "--detail", "quality"]);
        Assert.Empty(quality.Errors);
        var qualityMode = WorldTerrainNativeCaptureCommand.ParseDetailMode(quality.GetValue(detail)!);
        Assert.Equal(DetailMode.Quality, qualityMode);
        var underQuality = WorldTerrainNativeCaptureCommand.ResolveDetail(qualityMode, BethesdaGame.Fallout4, saved,
            NoWarning);
        Assert.Equal(DetailPreset.Quality, underQuality.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(owner.MergedModels.Quality, DetailSource.Default, true, true),
            underQuality.MergedModels);
        Assert.Equal("detail.mode=quality; detail.preset=quality; detail.changedRows=[]; " +
                     $"detail.mergedModels={{value={Word(owner.MergedModels.Quality)}, source=preset, applies=true, " +
                     "gameRead=true}" + NoHostValues + OrthographicViewRows,
            CommandLineReceipt(underQuality));

        var performance = capture.Parse([.. Arguments("source.esm", "preview.png"), "--detail", "performance"]);
        Assert.Empty(performance.Errors);
        var performanceMode = WorldTerrainNativeCaptureCommand.ParseDetailMode(performance.GetValue(detail)!);
        Assert.Equal(DetailMode.Performance, performanceMode);
        var underPerformance = WorldTerrainNativeCaptureCommand.ResolveDetail(performanceMode, BethesdaGame.Fallout4,
            saved, NoWarning);
        Assert.Equal(DetailPreset.Performance, underPerformance.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(owner.MergedModels.Performance, DetailSource.Default, true, true),
            underPerformance.MergedModels);
        Assert.Equal("detail.mode=performance; detail.preset=performance; detail.changedRows=[]; " +
                     $"detail.mergedModels={{value={Word(owner.MergedModels.Performance)}, source=preset, " +
                     "applies=true, gameRead=true}" + NoHostValues + OrthographicViewRows,
            CommandLineReceipt(underPerformance));

        Assert.Equal(0, saved.Reads);
    }

    /// <summary>
    ///     --detail saved reads the settings source once and resolves what it holds: Quality with Merged models changed
    ///     from Quality's value (the owner's, <see cref="ViewerDetailPresetsTests.OwnerTable" />) is (that value, Saved,
    ///     true, true), one changed row, and the receipt writes the row's source "changed". Near misses: saved resolved as
    ///     the defaults (no read, preset faithful), a receipt that writes the source "saved", and a changed row measured
    ///     against another preset's value.
    /// </summary>
    [Fact]
    public void Detail_SavedReadsTheSettingsSourceOnce()
    {
        var capture = WorldTerrainNativeCaptureCommand.Create();
        var parsed = capture.Parse([.. Arguments("source.esm", "preview.png"), "--detail", "saved"]);
        Assert.Empty(parsed.Errors);
        var mode = WorldTerrainNativeCaptureCommand.ParseDetailMode(parsed.GetValue(DetailOption(capture))!);
        Assert.Equal(DetailMode.Saved, mode);

        var changedValue = !ViewerDetailPresetsTests.OwnerTable.MergedModels.Quality;
        var saved = new InMemorySettingsSource(
            new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = changedValue });
        var resolved = WorldTerrainNativeCaptureCommand.ResolveDetail(mode, BethesdaGame.Fallout4, saved, NoWarning);

        Assert.Equal(1, saved.Reads);
        Assert.Equal(DetailPreset.Quality, resolved.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(changedValue, DetailSource.Saved, true, true), resolved.MergedModels);
        Assert.Equal("detail.mode=saved; detail.preset=quality; detail.changedRows=[MergedModels]; " +
                     $"detail.mergedModels={{value={Word(changedValue)}, source=changed, applies=true, " +
                     "gameRead=true}" + NoHostValues + OrthographicViewRows,
            CommandLineReceipt(resolved));
    }

    /// <summary>
    ///     T36 (design PERF-P3B 4.4, 7.1): the capture commands resolve for an orthographic view, so no View row
    ///     applies under any mode. Fallout 4 with a saved source holding Faithful with every View row changed (Draw
    ///     distance 40 cells, LOD distance Never, Cell LODs off), under each of the four modes: Draw distance, LOD
    ///     distance and Cell LODs do not apply and keep Faithful's production values (Best, Game, on) from the preset,
    ///     no View row is a changed row, and the receipt ends with <see cref="OrthographicViewRows" />. Only the Saved
    ///     mode reads the source, once. Near misses: ResolveDetail resolving for a perspective view (the saved 40 cells
    ///     and Never would apply and be listed as changed under Saved, and the presets' rows would apply under the
    ///     other modes), the receipt printing the saved values instead of Faithful's, and the View rows' fields missing
    ///     from the line.
    /// </summary>
    [Fact]
    public void Detail_TheCommandLineNeverAppliesTheViewRows()
    {
        var changed = ViewerDetailPresets.Settings(DetailPreset.Faithful) with
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never,
            CellLods = false,
            GroundDetail = DetailValue.Of(64f)
        };
        foreach (var mode in _everyDetailMode)
        {
            // Ground detail applies to Fallout 76 perspective frames only: the orthographic capture of Fallout 76
            // keeps the game's width under every mode, Quality's 64 cells and the saved 64 cells included.
            var fallout76 = WorldTerrainNativeCaptureCommand.ResolveDetail(mode, BethesdaGame.Fallout76,
                new InMemorySettingsSource(changed), NoWarning);
            Assert.Equal(
                new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Default, false, false),
                fallout76.GroundDetail);
            Assert.Empty(ViewerDetailPresets.ChangedRows(fallout76));

            var saved = new InMemorySettingsSource(changed);
            var resolved = WorldTerrainNativeCaptureCommand.ResolveDetail(mode, BethesdaGame.Fallout4, saved,
                NoWarning);

            Assert.Equal(mode == DetailMode.Saved ? 1 : 0, saved.Reads);
            Assert.False(resolved.DrawDistance.Applies);
            Assert.False(resolved.LodDistance.Applies);
            Assert.False(resolved.CellLods.Applies);
            Assert.Equal(
                new ResolvedDetailValue<DetailValue>(DetailValue.Best, DetailSource.Default, false, false),
                resolved.DrawDistance);
            Assert.Equal(
                new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Default, false, false),
                resolved.LodDistance);
            Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), resolved.CellLods);
            Assert.Empty(ViewerDetailPresets.ChangedRows(resolved));
            Assert.EndsWith(NoHostValues + OrthographicViewRows, CommandLineReceipt(resolved),
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The withdrawn values "full" and "defaults" (design PERF-PRESETS 4: never shipped) are refused by the parser of
    ///     both commands with its own error naming the value, and the mapping refuses them too. Near misses: an option
    ///     without the value list (no parse error), and a mapping that reads an unknown word as faithful.
    /// </summary>
    [Theory]
    [InlineData("full")]
    [InlineData("defaults")]
    public void Detail_FullAndDefaultsAreRefusedByTheParser(string value)
    {
        foreach (var capture in new[] { WorldTerrainNativeCaptureCommand.Create(), WorldTerrainNativeCaptureCommand.CreateWorld() })
        {
            var parsed = capture.Parse([.. Arguments("source.esm", "preview.png"), "--detail", value]);
            Assert.Contains(parsed.Errors, error => error.Message.Contains($"'{value}'", StringComparison.Ordinal));
        }

        Assert.Throws<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ParseDetailMode(value));
    }

    /// <summary>
    ///     The option's help is the authored Cli_WorldTerrain_Detail entry of the English catalog, the same on both
    ///     commands (CLI help is never a literal; CliHelpLocalizationTests checks that it is pseudo-localized). Near
    ///     misses: a literal description, and the option missing from one of the two commands.
    /// </summary>
    [Fact]
    public void Detail_DescriptionIsTheAuthoredEntry()
    {
        const string expected = "Performance preset the capture draws with: faithful (default; the game's own best " +
                                "settings where read), performance, quality, or saved (the choices on the app's " +
                                "Performance card, read from its workflows.json; no other value reads them)";
        Assert.Equal(expected, EnglishResources.All["Cli_WorldTerrain_Detail"]);
        Assert.Equal(expected, DetailOption(WorldTerrainNativeCaptureCommand.Create()).Description);
        Assert.Equal(expected, DetailOption(WorldTerrainNativeCaptureCommand.CreateWorld()).Description);
    }

    /// <summary>
    ///     Only a plugin-qualified --weather FormID goes through the load order's resolver, as --imagespace does;
    ///     a bare FormID and an EditorID stay as written, and without a load order nothing is translated.
    /// </summary>
    [Fact]
    public void WeatherSelectorTranslatesOnlyPluginQualifiedFormIds()
    {
        var calls = new List<string>();
        uint Resolve(string selector)
        {
            calls.Add(selector);
            return 0x0100FFC8;
        }

        Assert.Equal("0x0100FFC8", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("DeadMoney.esm:0000FFC8", Resolve));
        Assert.Equal("0x000FFC88", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("0x000FFC88", Resolve));
        Assert.Equal("NVWastelandClear", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("NVWastelandClear", Resolve));
        Assert.Null(WorldTerrainNativeCaptureCommand.TranslateWeatherSelector(null, Resolve));
        Assert.Equal(["DeadMoney.esm:0000FFC8"], calls);
        // Near miss: with no load order a plugin-qualified selector is passed through unchanged (and then matches no WTHR).
        Assert.Equal("DeadMoney.esm:0000FFC8", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("DeadMoney.esm:0000FFC8", null));
    }

    /// <summary>Requested geometry and the texture halo must fit before any filesystem or decoder access.</summary>
    [Theory]
    [InlineData(0, 0, 0, 1024)]
    [InlineData(0, 0, 33, 1024)]
    [InlineData(0, 0, 1, 63)]
    [InlineData(0, 0, 1, 4097)]
    [InlineData(int.MinValue + 1, 0, 1, 1024)]
    [InlineData(0, int.MinValue + 1, 1, 1024)]
    [InlineData(int.MaxValue - 1, 0, 1, 1024)]
    [InlineData(0, int.MaxValue - 1, 1, 1024)]
    public async Task InvalidExtentsRefuseBeforeCreatingOutput(int x, int y, int cells, int pixels)
    {
        var root = UncreatedDirectory();
        var arguments = new[] { Path.Combine(root, "missing.esm"), "--worldspace", "TestWorld",
            "--output", Path.Combine(root, "output", "preview.png"), "--x", x.ToString(), "--y", y.ToString(),
            "--cells", cells.ToString(), "--size", pixels.ToString() };
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Syntax admission rejects missing source policy and a non-PNG destination without probing paths.</summary>
    [Theory]
    [InlineData("", "preview.png", false)]
    [InlineData("TestWorld", "preview.jpg", false)]
    [InlineData("TestWorld", "preview.png", true)]
    public void InvalidSelectionOrOutputPolicyIsRejected(string selector, string output, bool allowMissing)
    {
        Assert.ThrowsAny<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateOptions(
            selector, 0, 0, 1, 1024, output, allowMissing: allowMissing));
    }

    /// <summary>Valid portable syntax returns unsupported without even probing missing sources or texture archives.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("automatic")]
    [InlineData("0x00000200")]
    public async Task PortableExecutionReportsUnavailableWithoutOpeningInputsOrCreatingOutputs(string imageSpace)
    {
        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat(["--textures-archive", Path.Combine(root, "missing.bsa"), "--imagespace", imageSpace]).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Neighbor metadata is retained without decoding heights or changing the unpadded selection.</summary>
    [Fact]
    public void RegionSelectionKeepsOneCellHaloWithoutDecodingOrExpandingRequestedSquare()
    {
        var requested = Cell(1, 4, -2);
        var west = Cell(2, 3, -2);
        var east = Cell(3, 5, -2);
        var south = Cell(4, 4, -3);
        var north = Cell(5, 4, -1);
        var corner = Cell(6, 3, -3);
        var world = new WorldspaceRecord { FormId = 0x100, Cells = [requested, west, east, south, north, corner,
            Cell(7, 6, -2), Cell(8, 4, -2) with { Flags = 1 }, Cell(9, 4, -2) with { GridX = null }] };
        var plain = WorldPreviewCommand.SelectRegion(world, 4, -2, 1, TestContext.Current.CancellationToken);
        var context = WorldPreviewCommand.SelectRegion(world, 4, -2, 1, TestContext.Current.CancellationToken, padding: 1);
        Assert.Same(requested, Assert.Single(plain).Value);
        Assert.Equal(new uint[] { 1, 2, 3, 4, 5, 6 }, context.Values.Select(cell => cell.FormId).Order().ToArray());
        Assert.Same(west, context[(3, -2)]);
        Assert.Same(requested, context[(4, -2)]);
    }

    /// <summary>Conflicting halo records cannot silently select an arbitrary texture neighbor.</summary>
    [Fact]
    public void DuplicateHaloCoordinatesAreRejectedOnlyWhenSelected()
    {
        var world = new WorldspaceRecord { FormId = 0x100, Cells = [Cell(1, 0, 0), Cell(2, -1, 0), Cell(3, -1, 0)] };
        Assert.Single(WorldPreviewCommand.SelectRegion(world, 0, 0, 1, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => WorldPreviewCommand.SelectRegion(world, 0, 0, 1,
            TestContext.Current.CancellationToken, padding: 1));
    }

    /// <summary>Cancellation wins before source discovery, context traversal or pixel publication.</summary>
    [Fact]
    public async Task CancellationStopsBeforeAnySourceOrDestinationAccess()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var root = UncreatedDirectory();
        Assert.Throws<OperationCanceledException>(() => WorldPreviewCommand.SelectRegion(new WorldspaceRecord(),
            0, 0, 1, cancellation.Token, padding: 1));
        Assert.Throws<OperationCanceledException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(
            Path.Combine(root, "missing.esm"), null, [Path.Combine(root, "missing.bsa")], cancellation.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => WorldPreviewCommand.SaveRgbaAsync(
            [1, 2, 3, 255], 1, 1, Path.Combine(root, "preview.png"), cancellation.Token));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Explicit archives keep declared order and exclude unrelated discovered content.</summary>
    [Fact]
    public async Task ExplicitTextureArchivesKeepTheirOrderAndDoNotRunDiscovery()
    {
        var root = Directory.CreateTempSubdirectory("bmt-terrain-plan-").FullName;
        try
        {
            var first = Path.Combine(root, "later-name.bsa");
            var second = Path.Combine(root, "earlier-name.bsa");
            await File.WriteAllTextAsync(first, "synthetic first mount", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(second, "synthetic second mount", TestContext.Current.CancellationToken);
            var plan = WorldTerrainNativeCaptureCommand.ResolveTexturePlan(Path.Combine(root, "absent", "source.esm"),
                [Path.Combine(root, "absent", "master.esm")], [first, second, first], TestContext.Current.CancellationToken);
            Assert.Equal(new[] { first, second }, plan.Mounts.Select(mount => mount.Path).ToArray());
            Assert.All(plan.Mounts, mount =>
            {
                Assert.Equal(AssetMountKind.Archive, mount.Kind);
                Assert.Equal("explicit", mount.Role);
                Assert.NotNull(mount.SourceLength);
            });
            Assert.Equal(AssetSourcePlan.DeclaredOrderPolicy, plan.Policy);
            Assert.False(plan.EnginePriorityVerified);
            Assert.Throws<FileNotFoundException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(first,
                null, [root], TestContext.Current.CancellationToken));
            Assert.Throws<FileNotFoundException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(first,
                null, [Path.Combine(root, "missing.bsa")], TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Native RGBA output keeps channel order and dimensions; repeat publication preserves the first image.</summary>
    [Fact]
    public async Task RgbaPublicationRoundTripsAsymmetricPixelsWithoutOverwriting()
    {
        var root = Directory.CreateTempSubdirectory("bmt-terrain-png-").FullName;
        try
        {
            byte[] rgba = [10, 20, 30, 255, 200, 100, 50, 255];
            var output = Path.Combine(root, "capture.png");
            await WorldPreviewCommand.SaveRgbaAsync(rgba, 2, 1, output, TestContext.Current.CancellationToken);
            var original = await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken);
            using (var image = new MagickImage(original))
            using (var pixels = image.GetPixels())
            {
                Assert.Equal((2u, 1u), (image.Width, image.Height));
                Assert.Equal(rgba, pixels.ToByteArray(PixelMapping.RGBA));
            }
            await Assert.ThrowsAsync<IOException>(() => WorldPreviewCommand.SaveRgbaAsync(rgba, 2, 1,
                output, TestContext.Current.CancellationToken));
            Assert.Equal(original, await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken));
            Assert.Equal([output], Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Bad pixel dimensions or incomplete buffers cannot create output directories or temporary files.</summary>
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(2, 1, 4)]
    [InlineData(int.MaxValue, 2, 0)]
    public async Task InvalidRgbaIsRejectedBeforeFilesystemMutation(int width, int height, int length)
    {
        var root = UncreatedDirectory();
        var error = await Record.ExceptionAsync(() => WorldPreviewCommand.SaveRgbaAsync(new byte[length], width,
            height, Path.Combine(root, "preview.png"), TestContext.Current.CancellationToken));
        Assert.True(error is ArgumentException or OverflowException);
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Flat, tall and translated bounds fit a square, while the native reversed-depth target sees nearer points first.</summary>
    [Theory]
    [InlineData(0, 0, 0, 4096, 4096, 0)]
    [InlineData(-8192, 4096, -200, 4096, 8192, 20000)]
    [InlineData(32768, -131072, 500, 49152, -122880, 3000)]
    public void CameraEnclosesEveryCornerWithSquareFitAndReversedDepth(float minX, float minY, float minZ,
        float maxX, float maxY, float maxZ)
    {
        var minimum = new Vector3(minX, minY, minZ);
        var maximum = new Vector3(maxX, maxY, maxZ);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum);
        Assert.Equal(maximum - minimum, camera.Size);
        Assert.True(camera.Eye.X > camera.Center.X && camera.Eye.Y < camera.Center.Y && camera.Eye.Z > camera.Center.Z);
        var extent = 0f;
        for (var corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? minX : maxX, (corner & 2) == 0 ? minY : maxY,
                (corner & 4) == 0 ? minZ : maxZ);
            var projected = Project(point, camera.ViewProjection);
            Assert.InRange(projected.X, -1f, 1f);
            Assert.InRange(projected.Y, -1f, 1f);
            Assert.InRange(projected.Z, 0f, 1f);
            extent = MathF.Max(extent, MathF.Max(MathF.Abs(projected.X), MathF.Abs(projected.Y)));
        }
        Assert.InRange(extent, 0.90f, 0.92f); // The limiting axis fills 1/1.1 of the half-width, retaining the fit margin.
        var towardEye = Vector3.Normalize(camera.Eye - camera.Center);
        var distance = camera.Size.Length() * 0.1f;
        Assert.True(Project(camera.Center + towardEye * distance, camera.ViewProjection).Z >
            Project(camera.Center - towardEye * distance, camera.ViewProjection).Z);
        var right = Vector3.Normalize(Vector3.Cross(-towardEye, Vector3.UnitZ));
        var up = Vector3.Normalize(Vector3.Cross(right, -towardEye));
        var center = Project(camera.Center, camera.ViewProjection);
        var horizontal = Project(camera.Center + right * distance, camera.ViewProjection) - center;
        var vertical = Project(camera.Center + up * distance, camera.ViewProjection) - center;
        Assert.InRange(MathF.Abs(MathF.Abs(horizontal.X) - MathF.Abs(vertical.Y)), 0, 0.0001f);
    }

    /// <summary>Nonfinite, zero-area, inverted and overflow-sized bounds refuse a misleading native projection.</summary>
    [Theory]
    [InlineData(float.NaN, 0, 0, 1, 1, 1)]
    [InlineData(0, 0, 0, 0, 1, 1)]
    [InlineData(0, 0, 1, 1, 1, 0)]
    [InlineData(-float.MaxValue, 0, 0, float.MaxValue, 1, 1)]
    public void CameraRejectsMalformedOrNumericallyUnrepresentableBounds(float minX, float minY, float minZ,
        float maxX, float maxY, float maxZ)
    {
        Assert.Throws<ArgumentException>(() => WorldTerrainCaptureCamera.Create(new(minX, minY, minZ), new(maxX, maxY, maxZ)));
    }

    private static string[] Arguments(string input, string output) =>
        [input, "--worldspace", "TestWorld", "--output", output, "--x", "0", "--y", "0"];

    private static Option<string> DetailOption(Command capture) =>
        Assert.IsType<Option<string>>(capture.Options.Single(candidate => candidate.Name == "--detail"));

    private static void NoWarning(string message) => Assert.Fail("Unexpected warning: " + message);

    /// <summary>The command line's three host values: none recorded (the orthographic capture has no draw distance).</summary>
    private const string NoHostValues =
        "; detail.renderDistanceUnits=null; memory.decodedCacheBytes=null; memory.uploadRingBytes=null";

    /// <summary>
    ///     The three View fields of the command line's receipt (design PERF-P3B 7.2): the capture is orthographic, so
    ///     no View row applies and each keeps Faithful's production value (best, game, on) from the preset; then
    ///     Ground detail (FO76-CLIPMAP-DRAW addendum C1), which applies to perspective frames only, at the game's width.
    /// </summary>
    private const string OrthographicViewRows =
        "; detail.drawDistance={value=best, source=preset, applies=false, gameRead=false}; " +
        "detail.lodDistance={value=game, source=preset, applies=false, gameRead=false}; " +
        "detail.cellLods={value=true, source=preset, applies=false, gameRead=false}; " +
        "detail.groundDetail={value=game, source=preset, applies=false, gameRead=false}";

    /// <summary>The four --detail modes (T36).</summary>
    private static readonly DetailMode[] _everyDetailMode =
    [
        DetailMode.Saved,
        DetailMode.Defaults,
        DetailMode.Performance,
        DetailMode.Quality
    ];

    /// <summary>The receipt line as RunAsync prints it.</summary>
    private static string CommandLineReceipt(ResolvedViewerDetail resolved) =>
        DetailReceipt.Line(resolved, renderDistanceUnits: null, decodedCacheBytes: null, uploadRingBytes: null);

    /// <summary>A boolean as the receipt writes it.</summary>
    private static string Word(bool value) => value ? "true" : "false";

    /// <summary>An in-memory saved-settings source that counts its reads (design PERF-SECTION 6: tests never read the user's file).</summary>
    private sealed class InMemorySettingsSource(ViewerDetailSettings settings) : IViewerDetailSettingsSource
    {
        internal int Reads { get; private set; }

        public ViewerDetailSettings Read(Action<string> warn)
        {
            Reads++;
            return settings;
        }
    }

    private static string UncreatedDirectory() => Path.Combine(Path.GetTempPath(), "bmt-terrain-" + Guid.NewGuid().ToString("N"));

    private static Vector3 Project(Vector3 point, Matrix4x4 matrix)
    {
        var projected = Vector4.Transform(new Vector4(point, 1), matrix);
        Assert.True(float.IsFinite(projected.X) && float.IsFinite(projected.Y) && float.IsFinite(projected.Z) &&
            float.IsFinite(projected.W) && projected.W != 0);
        return new Vector3(projected.X, projected.Y, projected.Z) / projected.W;
    }

    private static CellRecord Cell(uint id, int x, int y) => new()
    {
        FormId = id, GridX = x, GridY = y, WorldspaceFormId = 0x100,
        Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeightsProvider = () =>
            throw new InvalidOperationException("Metadata selection must not decode terrain.") }
    };
}
