using System.Text;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     A Redguard world source opened as Explore &gt; Maps opens it (<see cref="ClassicWorldAdapters.TryOpen" /> over a
///     pane's <see cref="ClassicPaletteLightRegistry" />) draws its terrain by palette light programs: each model read
///     registers its environment under the source's generation, the Inspection says the haze is drawn, and disposing the
///     source retires the environment. Synthetic install: <see cref="RedguardWorldTestData.CreateInstall" /> with
///     TEXTURE.302, world 1's light keys (ISLAND world 1's), SHADE.000 and HAZE.000.
/// </summary>
public sealed class RedguardWorldPaletteLightTests
{
    private const string LightKeys =
        "world_ambient[1]=36\r\nworld_sun[1]=-63000, 30000, -10000, 28\r\nworld_shade[1]=0\r\n";

    private const long Generation = 5;

    /// <summary>
    ///     The map entry's model names one environment, which the pane's registry resolves while the source lives and not
    ///     after it is disposed; reading the model again registers the same content again (accepted). ⛔ Near miss: the same
    ///     install opened directly (<see cref="RedguardWorldSource.Open" />, attached to nothing) keeps the variants and
    ///     registers nothing.
    /// </summary>
    [Fact]
    public async Task AnAttachedSource_RegistersItsTerrainEnvironment_UntilItIsDisposed()
    {
        using var install = LitInstall();
        var registry = new ClassicPaletteLightRegistry();
        var token = TestContext.Current.CancellationToken;
        string id;
        var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Redguard), install.Root, Generation,
            registry);
        Assert.NotNull(source);
        await using (source)
        {
            Assert.Same(registry, source.PaletteLights);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("redguard/map/TEST", out var entry));
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            var content = scene.Document.Content;
            Assert.NotNull(content);
            var key = Assert.Single(scene.Document.Instances,
                static instance => instance.Id == RedguardWorldLegend.GeometryElement).ModelKey;
            var model = await content.LoadModelAsync(key, token);
            Assert.NotNull(model);
            var environment = Assert.Single(registry.Registered(Generation));
            id = environment.Id;
            var programs = model.Materials.Select(static material => material.Source?.PaletteLight)
                .OfType<ScenePaletteLightProgram>().ToArray();
            Assert.NotEmpty(programs);
            Assert.All(programs, program => Assert.Equal(id, program.Environment));
            Assert.Same(environment, registry.Resolve(id));
            Assert.NotNull(await content.LoadModelAsync(key, token));
            Assert.Single(registry.Registered(Generation));
        }

        Assert.Null(registry.Resolve(id));
        Assert.Equal(0, registry.Count);

        await using var direct = RedguardWorldSource.Open(install.Root);
        await direct.LoadCatalogAsync(token);
        var unattached = await direct.Content.LoadModelAsync("redguard/map/TEST", token);
        Assert.NotNull(unattached);
        Assert.DoesNotContain(unattached.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.Contains(unattached.Materials, static material => material.Name == "TEXTURE.302#0 row 61");
    }

    /// <summary>
    ///     The Inspection of an attached source states the haze it draws and what stays unhazed; an unattached source keeps
    ///     the earlier text. ⛔ Near miss: "the haze is not drawn" on a lit terrain.
    /// </summary>
    [Fact]
    public async Task TheInspection_StatesTheDrawnHaze()
    {
        using var install = LitInstall();
        var token = TestContext.Current.CancellationToken;
        await using var attached = RedguardWorldDocumentSource.Open(install.Root, 1);
        attached.AttachPaletteLights(static _ => { });
        await using var plain = RedguardWorldDocumentSource.Open(install.Root, 2);

        var lit = Light(await attached.LoadSceneAsync(Entry(await attached.LoadCatalogAsync(token)), token));
        var unlit = Light(await plain.LoadSceneAsync(Entry(await plain.LoadCatalogAsync(token)), token));

        Assert.Contains("then the world's HAZE by each pixel's view depth from 3,032 to 3,800 world units", lit,
            StringComparison.Ordinal);
        Assert.Contains("RG.EXE hazes every span (Read), but BMT does not haze flats, statics and objects yet",
            lit, StringComparison.Ordinal);
        Assert.DoesNotContain("the haze is not drawn", lit, StringComparison.Ordinal);
        Assert.EndsWith("the haze is not drawn", unlit, StringComparison.Ordinal);
    }

    /// <summary>The synthetic install with TEXTURE.302, world 1's light keys, SHADE.000 and HAZE.000.</summary>
    private static RedguardWorldTestData.Install LitInstall()
    {
        var install = RedguardWorldTestData.CreateInstall(surfaceTextures: true);
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry + LightKeys));
        install.Write("3dart/SHADE.000",
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + row + 1) & 0xFF)));
        install.Write("3dart/HAZE.000",
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + 3 * row + 5) & 0xFF)));
        return install;
    }

    private static WorldEntry Entry(WorldCatalog catalog)
    {
        Assert.True(catalog.TryGetEntry("redguard/map/TEST", out var entry), "the catalog lists redguard/map/TEST");
        return entry;
    }

    private static string Light(WorldScenePresentation? scene)
    {
        Assert.NotNull(scene);
        var details = scene.DescribeElement!(RedguardWorldLegend.GeometryElement);
        Assert.NotNull(details);
        return Assert.Single(details.Properties,
            static property => property.Key == RedguardWorldTerrainLight.PropertyName).Value;
    }
}
