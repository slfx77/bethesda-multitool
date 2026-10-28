using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena world source with a palette light registry attached (adoption 7.2), over the synthetic install
///     (<see cref="ArenaWorldTestData.CreateInstall" />) plus a NORMAL.LGT: START.MIF, an interior, draws ACD.EXE's light
///     and registers one environment; BSBD01A.MIF, an exterior opened by file, has no moment and registers nothing; the
///     Inspection's lighting line says what the model read drew, from the document returned (review A2-B2).
/// </summary>
public sealed class ArenaWorldPaletteLightTests
{
    /// <summary>
    ///     An attached source's interior model names one registered environment and carries programs; its Inspection
    ///     states the interior state. ⛔ Near miss: the same source unattached reads no program and registers nothing.
    /// </summary>
    [Fact]
    public async Task AttachedSource_LightsTheInterior_AndRegistersItsEnvironment()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("NORMAL.LGT", Lgt());
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        await using (var source = ArenaWorldSource.Open(install.Root, 3))
        {
            source.AttachPaletteLights(environment => registry.Register(3, environment));
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var entry));
            var scene = await source.LoadSceneResultAsync(entry, token);
            Assert.NotNull(scene);
            Assert.StartsWith(ArenaPaletteLightEnvironment.ExpectedPrefix, scene.Lighting, StringComparison.Ordinal);
            var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);
            Assert.NotNull(model);

            var programs = model.Materials.Select(static material => material.Source?.PaletteLight)
                .OfType<ScenePaletteLightProgram>().ToArray();
            Assert.NotEmpty(programs);
            var id = Assert.Single(programs.Select(static program => program.Environment).Distinct());
            var environment = registry.Resolve(id);
            Assert.NotNull(environment);
            Assert.Equal("interior", Assert.Single(environment.States).Id);
            Assert.StartsWith("ACD.EXE's, by Shared palette light programs: an interior", scene.Lighting,
                StringComparison.Ordinal);
            var details = ArenaWorldInspection.DescribeSceneElement(entry, scene, ArenaWorldLegend.GeometryElement);
            Assert.NotNull(details);
            Assert.Contains(new KeyValuePair<string, string>(ArenaWorldInspection.LightingProperty, scene.Lighting!),
                details.Properties);

            Assert.True(catalog.TryGetEntry("arena/mif/BSBD01A.MIF", out var block));
            var blockScene = await source.LoadSceneResultAsync(block, token);
            Assert.NotNull(blockScene);
            var blockModel = await source.Content.LoadModelAsync(
                Assert.Single(blockScene.Document.Instances).ModelKey, token);
            Assert.NotNull(blockModel);
            Assert.DoesNotContain(blockModel.Materials, static material => material.Source?.PaletteLight is not null);
            Assert.Equal(1, registry.Count);
            Assert.StartsWith("not drawn", blockScene.Lighting, StringComparison.Ordinal);
        }

        await using var plain = ArenaWorldSource.Open(install.Root, 4);
        var plainCatalog = await plain.LoadCatalogAsync(token);
        Assert.True(plainCatalog.TryGetEntry("arena/mif/START.MIF", out var plainEntry));
        var plainScene = await plain.LoadSceneResultAsync(plainEntry, token);
        Assert.NotNull(plainScene);
        var plainModel = await plain.Content.LoadModelAsync(Assert.Single(plainScene.Document.Instances).ModelKey,
            token);
        Assert.NotNull(plainModel);
        Assert.DoesNotContain(plainModel.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.Empty(registry.Registered(4));
    }

    /// <summary>
    ///     Without NORMAL.LGT the lit pass falls back unlit: the model carries no program, nothing registers, and the
    ///     Inspection's lighting line, read from the model returned, says not drawn and names the missing file. ⛔ Near
    ///     miss: the line the moment alone gives (attached, an interior), "ACD.EXE's, by Shared palette light programs: ...",
    ///     which the source still states as expected before the read.
    /// </summary>
    [Fact]
    public async Task MissingLightTable_TheLightingLineSaysNotDrawn()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        await using var source = ArenaWorldSource.Open(install.Root, 6);
        source.AttachPaletteLights(environment => registry.Register(6, environment));
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var entry));
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        Assert.StartsWith(ArenaPaletteLightEnvironment.ExpectedPrefix + ArenaPaletteLightEnvironment.DrawnPrefix,
            scene.Lighting, StringComparison.Ordinal);

        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.DoesNotContain(model.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.Equal(0, registry.Count);
        Assert.StartsWith(ArenaPaletteLightEnvironment.NotDrawnPrefix, scene.Lighting, StringComparison.Ordinal);
        Assert.Contains("NORMAL.LGT is unavailable", scene.Lighting, StringComparison.Ordinal);
        var details = ArenaWorldInspection.DescribeSceneElement(entry, scene, ArenaWorldLegend.GeometryElement);
        Assert.NotNull(details);
        Assert.Contains(new KeyValuePair<string, string>(ArenaWorldInspection.LightingProperty, scene.Lighting!),
            details.Properties);
    }

    /// <summary>A synthetic NORMAL.LGT: row 0 the identity, rows 1 to 12 keeping 0 to 15 and shifting the rest.</summary>
    private static byte[] Lgt()
    {
        var bytes = new byte[13 * 256];
        for (var row = 0; row < 13; row++)
        {
            for (var index = 0; index < 256; index++)
            {
                bytes[row * 256 + index] = (byte)(row == 0 || index < 16 ? index : 16 + (index - 16 + 5 * row) % 240);
            }
        }

        return bytes;
    }
}
