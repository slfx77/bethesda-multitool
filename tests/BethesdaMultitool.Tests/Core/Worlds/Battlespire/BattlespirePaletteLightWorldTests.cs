using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The world view's palette light adoption (7.4) over the synthetic lit install of
///     <see cref="BattlespireWorldTestData" /> (BLOCK.3D placed on ONE beside its LITD light, WALL.BSI and TORCH.BSI with an
///     HTBL), its GAMEDATA also holding HAZE.555 and HAZE.666: with a palette light publisher attached the source reads ONE's
///     model by programs, from the line's settings (HAZE.555, far 1,336, start 824; no water, so the under-water level is
///     10,000) and publishes one environment per read, the same content each time; without a publisher, or without the
///     line's haze table, the model keeps the baked variants, and the Inspection says which.
/// </summary>
public sealed class BattlespirePaletteLightWorldTests
{
    private static readonly string[] States = [Bs6ScenePaletteLight.DefaultState, Bs6ScenePaletteLight.UnderWaterState];

    /// <summary>
    ///     An attached publisher: ONE's model carries programmed materials and no <c>@row</c> variant; one environment is
    ///     published, holding HAZE.555 as the line's table and HAZE.666 for the under-water state at y 10,000 (no WATR on
    ///     the line), each table the file's bytes; a second read publishes the same content (the registry's one-id rule); the
    ///     near miss, the same source unattached, draws the variants.
    /// </summary>
    [Fact]
    public async Task AnAttachedPublisher_DrawsTheLitModelByPrograms()
    {
        using var install = CreateInstall(withLineHaze: true);
        var token = TestContext.Current.CancellationToken;
        var published = new List<ScenePaletteLightEnvironment>();
        await using var source = BattlespireWorldSource.Open(install.Root);
        source.AttachPaletteLights(environment =>
        {
            lock (published)
            {
                published.Add(environment);
            }
        });
        await source.LoadCatalogAsync(token);

        var model = Assert.IsType<ModelDocument>(await source.Content.LoadModelAsync("battlespire/level/ONE", token));
        var again = Assert.IsType<ModelDocument>(await source.Content.LoadModelAsync("battlespire/level/ONE", token));

        Assert.True(source.DrawsPaletteLights);
        Assert.Contains(model.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.DoesNotContain(model.Materials,
            static material => material.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal));
        Assert.Equal(2, published.Count);
        var environment = published[0];
        Assert.Equal((environment.Id, environment.Digest), (published[1].Id, published[1].Digest));
        Assert.Equal(States, environment.States.Select(static state => state.Id));
        Assert.Equal(10_000, environment.StateSelector?.Height);
        Assert.Equal(Sha(BattlespireEnvironmentTestData.LineHazeBytes()),
            environment.FindTable(Bs6ScenePaletteLight.LineHazeTable, 0)?.Content.Sha256);
        Assert.Equal(Sha(BattlespireEnvironmentTestData.UnderHazeBytes()),
            environment.FindTable(Bs6ScenePaletteLight.LineHazeTable, 1)?.Content.Sha256);
        Assert.Equal((1336L, 824L), (environment.Scalars[Bs6ScenePaletteLight.HazeFarScalar],
            environment.Scalars[Bs6ScenePaletteLight.HazeStartScalar]));
        Assert.NotNull(again);

        await using var unattached = BattlespireWorldSource.Open(install.Root);
        await unattached.LoadCatalogAsync(token);
        var variants = Assert.IsType<ModelDocument>(
            await unattached.Content.LoadModelAsync("battlespire/level/ONE", token));
        Assert.Contains(variants.Materials,
            static material => material.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal));
        Assert.DoesNotContain(variants.Materials, static material => material.Source?.PaletteLight is not null);
    }

    /// <summary>
    ///     Without the line's HAZE.555 the programs are refused: the model keeps the variants, nothing is published, and the
    ///     palette light note names the missing table (the near miss: the install with it draws programs, above).
    /// </summary>
    [Fact]
    public async Task WithoutTheLinesHazeTable_TheModelKeepsTheVariants()
    {
        using var install = CreateInstall(withLineHaze: false);
        var token = TestContext.Current.CancellationToken;
        var published = new List<ScenePaletteLightEnvironment>();
        await using var source = BattlespireWorldSource.Open(install.Root);
        source.AttachPaletteLights(published.Add);
        await source.LoadCatalogAsync(token);

        var model = Assert.IsType<ModelDocument>(await source.Content.LoadModelAsync("battlespire/level/ONE", token));

        Assert.Empty(published);
        Assert.Contains(model.Materials,
            static material => material.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal));
        var note = Assert.Single(model.Diagnostics,
                static diagnostic => diagnostic.Code == Bs6SceneDiagnostics.PaletteLight).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("the line's haze table does not read", note, StringComparison.Ordinal);
        Assert.Contains("HAZE.555", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Inspection names what draws the light: the programs' note when the registry is attached, the baked rows' note
    ///     otherwise (the near miss).
    /// </summary>
    [Fact]
    public async Task Inspection_NamesThePrograms_WhenTheRegistryIsAttached()
    {
        using var install = CreateInstall(withLineHaze: true);
        var token = TestContext.Current.CancellationToken;
        await using var attached = BattlespireWorldDocumentSource.Open(install.Root, 1);
        attached.AttachPaletteLights(static _ => { });
        await using var plain = BattlespireWorldDocumentSource.Open(install.Root, 2);

        var lit = await LightAsync(attached, token);
        var baked = await LightAsync(plain, token);

        Assert.EndsWith(BattlespireWorldInspection.PaletteLitNote, lit, StringComparison.Ordinal);
        Assert.EndsWith(BattlespireWorldInspection.LitNote, baked, StringComparison.Ordinal);
    }

    private static async Task<string> LightAsync(BattlespireWorldDocumentSource documents, CancellationToken token)
    {
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/ONE", out var one));
        var scene = Assert.IsType<WorldScenePresentation>(await documents.LoadSceneAsync(one, token));
        var describe = scene.DescribeElement;
        Assert.NotNull(describe);
        var description = describe(BattlespireWorldLegend.GeometryElement);
        Assert.NotNull(description);
        return Assert.Single(description.Properties, static property => property.Key == "Light").Value;
    }

    /// <summary>The lit install (textures with an HTBL) with HAZE.666 and, when asked, the line's HAZE.555.</summary>
    private static BattlespireWorldTestData.Install CreateInstall(bool withLineHaze)
    {
        var install = BattlespireWorldTestData.CreateInstall();
        using var containers = new ClassicContainerFixture();
        var archive = containers.WriteNamedBsa(
            ("WALL.BSI", Bs6SceneLightingFixtures.Bsi(Bs6SceneLightingFixtures.WallColour, true), false),
            ("TORCH.BSI", Bs6SceneLightingFixtures.Bsi(Bs6SceneLightingFixtures.TorchColour, true), false));
        install.Write("GAMEDATA/BSI.BSA", File.ReadAllBytes(archive));
        install.Write("GAMEDATA/HAZE.666", BattlespireEnvironmentTestData.UnderHazeBytes());
        if (withLineHaze)
        {
            install.Write("GAMEDATA/HAZE.555", BattlespireEnvironmentTestData.LineHazeBytes());
        }

        return install;
    }

    private static string Sha(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
