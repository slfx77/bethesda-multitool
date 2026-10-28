using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena exterior background through Shared's screen background contract (<see cref="ArenaSkyBackground" />), the
///     scene builder and the world source: its clock, Describe and Fill as the renderer computes them, which documents
///     declare it, and the Background line of those that do not.
/// </summary>
public sealed class ArenaSkyBackgroundTests
{
    /// <summary>
    ///     The background has no clock (one moment's still picture, owner call O5): zero frames a second, which Shared
    ///     refuses a tick interval, and first frame 1, the Redguard sky's, so a Maps pane that shows an Arena exterior first
    ///     seeds its counter where a Redguard sky starts. ⛔ Near miss: the Brotherhood of Steel clear's 0.
    /// </summary>
    [Fact]
    public void Clock_IsNone_AndStartsWhereTheRedguardSkyStarts()
    {
        var background = new ArenaSkyBackground(ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87()));

        ScreenBackgroundClock.Validate(background);

        Assert.Equal(0d, background.FramesPerSecond);
        Assert.Equal(1L, background.FirstFrame);
        Assert.Equal(RedguardSkyClock.FirstFrame, background.FirstFrame);
        Assert.Throws<ArgumentException>(() => ScreenBackgroundClock.Interval(background));
    }

    /// <summary>
    ///     A level built with a renderer declares it as the document's screen background; without one the document keeps
    ///     none, as before. ⛔ Near miss: a builder that dropped the renderer would leave every exterior on the viewer's gray.
    /// </summary>
    [Fact]
    public void SceneBuilder_DeclaresTheSky()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var level = ArenaWorldTestData.Level(ArenaWorldTestData.Planes(4, 3), ArenaMapKind.City);

        var withSky = ArenaWorldSceneBuilder.Build(level, new NoContent(), renderer);
        var without = ArenaWorldSceneBuilder.Build(level, new NoContent());

        Assert.Same(renderer, Assert.IsType<ArenaSkyBackground>(withSky.ScreenBackground).Renderer);
        Assert.Null(without.ScreenBackground);
    }

    /// <summary>
    ///     Describe and Fill are the renderer's: the request's camera (north, level) gives heading 0x100 and shift 0, the
    ///     image is the viewport's size, and every filled pixel is the renderer's color of its index; an image described for
    ///     another request is refused and nothing is written. ⛔ Near miss: a Fill that skipped the check would write a
    ///     stale image's pixels.
    /// </summary>
    [Fact]
    public void DescribeAndFill_AreTheRenderers()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var background = new ArenaSkyBackground(renderer);
        var camera = new CameraFrame(new CameraPose(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY),
            CameraLens.Perspective((float)(Math.PI / 3), 1, 10_000), 320f / 180f);
        var request = new ScreenBackgroundRequest(320, 180, camera, 1);

        var image = background.Describe(request);
        var pixels = new uint[320 * 180];
        background.Fill(request, image, new ScreenBackgroundPixels(pixels, 320, 180));

        var expected = renderer.Describe(320, 180, 0x100, 0);
        Assert.Equal((expected.Width, expected.Height, expected.ContentKey), (image.Width, image.Height, image.ContentKey));
        var indices = renderer.Indices(expected);
        Assert.Equal(indices.Select(index => renderer.Colors[index]).ToArray(), pixels);
        var stale = new ScreenBackgroundImage(320, 180, image.ContentKey ^ 1);
        var untouched = new uint[320 * 180];
        Assert.Throws<ArgumentException>(() =>
            background.Fill(request, stale, new ScreenBackgroundPixels(untouched, 320, 180)));
        Assert.All(untouched, static pixel => Assert.Equal(0u, pixel));
    }

    /// <summary>
    ///     Over the synthetic install (no executable, so no generated city or wilderness window), no map level or chunk draws
    ///     a sky: START.MIF is an interior (<see cref="ArenaWorldSky.InteriorReason" />), BSBD01A.MIF a city-kind level with
    ///     no INFO and WILD001.RMD a wilderness chunk, both opened by file with no location record
    ///     (<see cref="ArenaWorldSky.NoLocationReason" />, owner call O3); each Background line says why. ⛔ Near miss: a
    ///     default location for every exterior-kind level would invent a latitude and a seed for BSBD01A.MIF and WILD001.RMD.
    /// </summary>
    [Fact]
    public async Task WorldSource_DrawsNoSkyWithoutALocation()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var (id, reason) in new[]
                 {
                     ("arena/mif/START.MIF", ArenaWorldSky.InteriorReason),
                     ("arena/mif/BSBD01A.MIF", ArenaWorldSky.NoLocationReason),
                     ("arena/rmd/WILD001.RMD", ArenaWorldSky.NoLocationReason)
                 })
        {
            Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
            var scene = await source.LoadSceneResultAsync(entry, token);

            Assert.NotNull(scene);
            Assert.Null(scene.Document.ScreenBackground);
            Assert.Null(scene.Sky);
            Assert.Equal(reason, scene.SkyReason);
            Assert.Equal("none, the viewer's clear color: " + reason, ArenaWorldSky.Describe(scene));
            var details = ArenaWorldInspection.DescribeSceneElement(entry, scene, ArenaWorldLegend.GeometryElement);
            Assert.NotNull(details);
            Assert.Contains(new KeyValuePair<string, string>(ArenaWorldSky.PropertyName, ArenaWorldSky.Describe(scene)),
                details.Properties);
        }
    }

    /// <summary>A content provider with no models (the builder never loads one).</summary>
    private sealed class NoContent : IWorldSceneContentProvider
    {
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
