using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The lit world view (plan slice B10) over the synthetic install of <see cref="BattlespireWorldTestData" />, its
///     BSI.BSA replaced by textures that carry an HTBL (<see cref="Bs6SceneLightingFixtures.Bsi" />): each scene's model key
///     names the LEVELS.TXT line whose ambient it draws (ONE line 1, A 1,024; TWO's own entry its first line, the foggy
///     31,000 clamped to 16,128; TWO's night line 2,048), the model is lit at the row that ambient and the level's LITD
///     lights give BLOCK.3D's plane (ONE's light raises it from row 2 to 31; TWO, which has none, draws rows 31 and 4), a
///     level no line names (OTHER) is read unlit, and the Inspection panel names the light.
/// </summary>
public sealed class BattlespireWorldLightingTests
{
    /// <summary>
    ///     A level's entry draws its first line (key: the level's identity); a LEVELS.TXT line's entry draws that line (key:
    ///     <c>level#levels-txt/N</c>); a level no line names has no light.
    /// </summary>
    [Fact]
    public async Task ModelKeys_NameTheLineWhoseLightTheyDraw()
    {
        using var install = CreateLitInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var one = await SceneAsync(source, catalog, "battlespire/level/ONE");
        var two = await SceneAsync(source, catalog, "battlespire/level/TWO");
        var foggy = await SceneAsync(source, catalog, "battlespire/levels-txt/2");
        var night = await SceneAsync(source, catalog, "battlespire/levels-txt/3");
        var other = await SceneAsync(source, catalog, "battlespire/level/OTHER");

        Assert.Equal(("battlespire/level/ONE", 1024, 1), (Key(one), one.Light?.Ambient, one.Light?.Line));
        Assert.Equal(("battlespire/level/TWO", 16128, 2), (Key(two), two.Light?.Ambient, two.Light?.Line));
        Assert.Equal(("battlespire/level/TWO#levels-txt/2", 16128, 2), (Key(foggy), foggy.Light?.Ambient, foggy.Light?.Line));
        Assert.Equal(("battlespire/level/TWO#levels-txt/3", 2048, 3), (Key(night), night.Light?.Ambient, night.Light?.Line));
        Assert.Equal("battlespire/level/OTHER", Key(other));
        Assert.Null(other.Light);
        Assert.True(night.Document.Coordinates.HasSameFrame(two.Document.Coordinates));
    }

    /// <summary>
    ///     Each key's model is lit by its line: BLOCK.3D's byte-0 plane draws <c>wall@row04</c> under TWO's night 2,048 and
    ///     <c>wall@row31</c> under the foggy 16,128, whose variant is the read image byte for byte; under ONE's 1,024 it would
    ///     draw row 2 (the near miss, its row without lights), but ONE's LITD (BRIT 49, RADI 256, 30 units in front of the
    ///     face's plane, d^2 12,289 from its centroid) adds trunc(25,088 - 0.3828125 x 12,289) = 20,383 and saturates it
    ///     at 0x3F00, row 31, as it does ONE's torch (d^2 11,700); OTHER, which no line names, carries no lighting row and
    ///     keeps the read material; a key whose line names another level, or no line, resolves to nothing.
    /// </summary>
    [Fact]
    public async Task Models_AreLitByTheirLine_AndALevelNoLineNamesIsNot()
    {
        using var install = CreateLitInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var one = await ModelAsync(source, "battlespire/level/ONE");
        var night = await ModelAsync(source, "battlespire/level/TWO#levels-txt/3");
        var foggy = await ModelAsync(source, "battlespire/level/TWO#levels-txt/2");
        var other = await ModelAsync(source, "battlespire/level/OTHER");

        Assert.True(Material(one, "wall@row31").Unlit);
        Assert.True(Material(one, "torch@row31").Unlit);
        using (var lit = JsonDocument.Parse(Assert.Single(one.NativeStates,
                   static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson))
        {
            var root = lit.RootElement;
            Assert.Equal(1, root.GetProperty("planesByRow").GetProperty("31").GetInt32());
            Assert.Equal(1, root.GetProperty("planesByRowWithoutLights").GetProperty("2").GetInt32());
            Assert.Equal(1, root.GetProperty("pointLights").GetProperty("facesByRegisteredLights").GetProperty("1")
                .GetInt32());
        }

        Assert.True(Material(night, "wall@row04").Unlit);
        Assert.True(Material(foggy, "wall@row31").Unlit);
        Assert.Equal(1024, LightingA(one));
        Assert.Equal(2048, LightingA(night));
        Assert.Equal(16128, LightingA(foggy));
        var full = Assert.Single(foggy.Images, static image => image.Name == "wall@row31");
        var read = foggy.Images[Assert.Single(Assert.IsType<SceneImageDerivation>(full.Source?.Derivation).InputImageIndices)];
        Assert.Equal(Bs6SceneLightingFixtures.Png(read), Bs6SceneLightingFixtures.Png(full));

        Assert.DoesNotContain(other.NativeStates, static row => row.Kind == Bs6SceneNativeState.LightingKind);
        Assert.False(Material(other, "wall").Unlit);
        Assert.DoesNotContain(other.Materials, static material => material.Unlit);
        Assert.Null(await source.Content.LoadModelAsync("battlespire/level/TWO#levels-txt/1", token));
        Assert.Null(await source.Content.LoadModelAsync("battlespire/level/TWO#levels-txt/9", token));
    }

    /// <summary>Model keys parse in exactly two forms; everything else is refused.</summary>
    [Theory]
    [InlineData("battlespire/level/L1", true, "battlespire/level/L1", 0)]
    [InlineData("battlespire/level/DMKK#levels-txt/13", true, "battlespire/level/DMKK", 13)]
    [InlineData("battlespire/level/DMKK#levels-txt/0", false, null, 0)]
    [InlineData("battlespire/level/DMKK#levels-txt/-3", false, null, 0)]
    [InlineData("battlespire/level/DMKK#levels-txt/", false, null, 0)]
    [InlineData("battlespire/level/DMKK#levels-txt/1x", false, null, 0)]
    [InlineData("other/L1#levels-txt/2", false, null, 0)]
    [InlineData("other/L1", false, null, 0)]
    public void ModelKeys_ParseInTwoForms(string key, bool valid, string? level, int line)
    {
        var parsed = BattlespireWorldIds.TryParseModel(key, out var parsedLevel, out var parsedLine);

        Assert.Equal(valid, parsed);
        if (valid)
        {
            Assert.Equal(level, parsedLevel);
            Assert.Equal(line == 0 ? null : line, parsedLine);
            Assert.Equal(key, parsedLine is { } own ? BattlespireWorldIds.RowModel(parsedLevel, own) : parsedLevel);
        }
    }

    /// <summary>The Inspection panel names the light the geometry is drawn with, or why it is drawn unlit.</summary>
    [Fact]
    public async Task Inspection_NamesTheLight()
    {
        using var install = CreateLitInstall();
        await using var documents = BattlespireWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/ONE", out var one));
        Assert.True(catalog.TryGetEntry("battlespire/level/OTHER", out var other));

        var lit = Describe(await documents.LoadSceneAsync(one, token));
        var unlit = Describe(await documents.LoadSceneAsync(other, token));

        Assert.StartsWith("A = 1024 (LEVELS.TXT line 1 (Lv1), 7th token '1024' = 1024)",
            Assert.Single(lit, static property => property.Key == "Light").Value, StringComparison.Ordinal);
        Assert.EndsWith(BattlespireWorldInspection.LitNote,
            Assert.Single(lit, static property => property.Key == "Light").Value, StringComparison.Ordinal);
        Assert.Equal(BattlespireWorldInspection.UnlitNote,
            Assert.Single(unlit, static property => property.Key == "Light").Value);
    }

    /// <summary>The synthetic install with BSI.BSA holding a WALL.BSI and a TORCH.BSI that carry an HTBL.</summary>
    private static BattlespireWorldTestData.Install CreateLitInstall()
    {
        var install = BattlespireWorldTestData.CreateInstall();
        using var containers = new ClassicContainerFixture();
        var archive = containers.WriteNamedBsa(
            ("WALL.BSI", Bs6SceneLightingFixtures.Bsi(Bs6SceneLightingFixtures.WallColour, true), false),
            ("TORCH.BSI", Bs6SceneLightingFixtures.Bsi(Bs6SceneLightingFixtures.TorchColour, true), false));
        install.Write("GAMEDATA/BSI.BSA", File.ReadAllBytes(archive));
        return install;
    }

    private static async Task<BattlespireWorldSceneResult> SceneAsync(BattlespireWorldSource source,
        WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        return Assert.IsType<BattlespireWorldSceneResult>(
            await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken));
    }

    private static async Task<ModelDocument> ModelAsync(BattlespireWorldSource source, string key)
    {
        return Assert.IsType<ModelDocument>(
            await source.Content.LoadModelAsync(key, TestContext.Current.CancellationToken));
    }

    private static string Key(BattlespireWorldSceneResult scene)
    {
        return Assert.Single(scene.Document.Instances).ModelKey;
    }

    private static SceneMaterial Material(ModelDocument document, string name)
    {
        return Assert.Single(document.Materials, material => material.Name == name);
    }

    private static int LightingA(ModelDocument document)
    {
        using var row = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
        return row.RootElement.GetProperty("a").GetInt32();
    }

    private static IReadOnlyList<KeyValuePair<string, string>> Describe(WorldScenePresentation? scene)
    {
        Assert.NotNull(scene);
        var describe = scene.DescribeElement;
        Assert.NotNull(describe);
        var description = describe(BattlespireWorldLegend.GeometryElement);
        Assert.NotNull(description);
        return description.Properties;
    }
}
