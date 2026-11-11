// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Original Commonwealth weather and LAND use the same capture context as the Windows terrain path.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout4WorldTerrainCaptureRetailTests
{
    /// <summary>Requires the existing opt-in for original game data.</summary>
    public Fallout4WorldTerrainCaptureRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>The original two-hour GMST moves the selected dawn/dusk IMGS and feeds the lighting context too.</summary>
    [Fact]
    public async Task CommonwealthCaptureUsesOriginalWeatherImagespacesAndTerrainProfile()
    {
        var path = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(loaded, TestContext.Current.CancellationToken);
        Assert.Equal((byte)'T', loaded.Accessor!.ReadByte(0)); // Admission retains the cache-owned source mapping.
        var records = loaded.Records;
        var world = Assert.Single(records.Worldspaces, value => value.FormId == 0x3Cu);
        Assert.Equal("Commonwealth", world.EditorId);
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        Assert.Equal(4096f, GameProfiles.CellWorldSizeOrDefault(records.Game));
        Assert.Contains(world.Cells, cell => !cell.IsInterior && !cell.IsPersistentCell
            && cell.GridX.HasValue && cell.GridY.HasValue && cell.Heightmap is not null
            && TerrainMeshBuilder.ResolveGridSize(cell) == 33);
        // Exact material-only chain reached by the original Financial22Ext (7, -4) terrain capture.
        // LTEX.MNAM is a MATT FormID; it must not be confused with the TXST.MNAM material path.
        var debris = Assert.Single(records.LandTextures, value => value.FormId == 0x0014EC5Cu);
        Assert.Equal("LDebrisGround", debris.EditorId);
        Assert.Equal(0x0014EC5Eu, debris.TextureSetFormId);
        Assert.Null(debris.MaterialPath);
        var materialSet = Assert.Single(records.TextureSets, value => value.FormId == 0x0014EC5Eu);
        Assert.Equal("LandscapeDebrisGround", materialSet.EditorId);
        Assert.Null(materialSet.DiffuseTexture);
        Assert.Equal(@"Landscape\Ground\DebrisGroundTile.BGSM", materialSet.MaterialPath);
        Assert.Equal(@"Landscape\Ground\DebrisGroundTile.BGSM", LandscapeTexturePathResolver.ResolveDiffuse(
            debris.FormId, records.LandTextures.ToDictionary(value => value.FormId),
            records.TextureSets.ToDictionary(value => value.FormId)));
        var context = new WorldTerrainImageSpaceContext(records.Game, world, records.Worldspaces,
            records.ImageSpaces, "automatic")
        {
            Climates = records.Climate, Weathers = records.Weather, GameSettings = records.GameSettings,
            WeatherSelector = "CommonwealthClear"
        };
        (float Hour, uint ImageSpace)[] cases = [(4.5f, 0x001C8576u), (21.5f, 0x001955D5u),
            (12f, 0x00216A9Cu), (0f, 0x001955D0u)];
        foreach (var (hour, expectedImageSpace) in cases)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var selected = context with { GameHour = hour };
            var grade = selected.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
            var lighting = WorldAtmosphereCaptureContext.Create(selected, hour, records.GameSettings);
            Assert.Equal(GpuTonemapMode.EngineFallout4, grade.Settings.Mode);
            Assert.Equal(expectedImageSpace, Assert.Single(grade.WeatherEvaluation!.Contributions).ModifierFormId);
            Assert.Equal(0x0002B52Au, grade.WeatherFormId);
            Assert.Equal(grade.WeatherFormId, lighting.WeatherFormId);
            Assert.Equal(2f, lighting.Climate.DaytimeColorExtensionHours);
            Assert.Equal(grade.WeatherSource, lighting.WeatherSource);
            Assert.Equal(MathF.Pow(grade.Settings.SunlightScale, 1f / 2.2f),
                lighting.ResolveSunlightScale(grade), precision: 6);
        }
        var neutral = (context with { Selector = "none" }).Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(GpuTonemapSettings.GammaAcesDefaults, neutral.Settings);
    }
}
