using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The texture chain end to end through the Oblivion PSP world source, over the synthetic tree of
///     <see cref="OblivionPspTextureChainTestData" />: the persistent streams read once with the catalog, the census and
///     detail, the model's images, diagnostics and native rows, and the Inspection panel, for a pack the table recognizes
///     and, as the near miss that pins the gate, the same tree under the retail table, which recognizes nothing there.
/// </summary>
public sealed class OblivionPspTextureChainSourceTests
{
    private const string GlenId = "oblivion-psp/zone/glen";

    /// <summary>The green byte of Body's CLUT (<see cref="OblivionPspTextureChainTestData.BodyClut" />).</summary>
    private const byte BodyGreen = 0xB0;

    /// <summary>The green byte of Heads' CLUT (<see cref="OblivionPspTextureChainTestData.HeadsClut" />).</summary>
    private const byte HeadsGreen = 0xC0;

    private static readonly string[] GlenImages = ["warrior01", "ROCK"];

    private static readonly string[] GlenSearched = ["Glen", "Body", "Heads"];

    private static readonly string[] GlenUnresolved =
    [
        "texture 'warrior01' is not in this zone's own dictionaries; no other zone entry of the pack holds it either; " +
        "this build's persistent streams are not read (the game also searches them)",
        "texture 'an_wall01' is not in this zone's own dictionaries; only Anti (another entry; not used); this build's " +
        "persistent streams are not read (the game also searches them)",
        "texture 'Rock' is not in this zone's own dictionaries; no other zone entry of the pack holds it either; this " +
        "build's persistent streams are not read (the game also searches them)"
    ];

    /// <summary>
    ///     A recognized pack: Glen's own dictionary is empty, so warrior01 binds the NEWER persistent stream Body (its CLUT's
    ///     green 0xB0, not Heads' 0xC0) and 'Rock' Body's last stored 'ROCK'; an_wall01, held only by the zone Anti, is in no
    ///     live dictionary, so it stays untextured with one information diagnostic naming Anti; the detail, the census, the
    ///     render-state row (binding read from the code, the chain Glen, Body, Heads), the materials row and the Inspection
    ///     say so.
    /// </summary>
    [Fact]
    public async Task RecognizedPack_BindsThroughThePersistentStreams()
    {
        using var install = OblivionPspTextureChainTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0,
            OblivionPspTextureChainTestData.Table(install.Root));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(GlenId, out var glen));

        Assert.Contains("textures: 0 of 3 in the entry, 2 in persistent streams (Body 2), 1 in no live dictionary " +
                        "(1 names; untextured, as the game draws them)", glen.Detail, StringComparison.Ordinal);
        var result = source.CatalogResult!;
        Assert.True(result.Persistent.IsComplete);
        Assert.Equal(2, result.Persistent.LoadOrder.Count);
        var census = result.Zones["glen"].Textures;
        Assert.NotNull(census);
        Assert.Equal((3, 0, 2, 0, 1), (census.References, census.InEntry, census.InPersistent, census.InLooseDictionary,
            census.MissingReferences));
        Assert.Equal(2, census.PersistentCounts["Body"]);
        Assert.True(census.ChainRead);

        var geometry = await source.LoadGeometryAsync(glen, token);
        var model = await source.LoadModelAsync(GlenId, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        Assert.Equal(GlenImages, model.Images.Select(static image => image.Name));
        var warrior = geometry.Materials[0].Texture;
        Assert.NotNull(warrior);
        Assert.Equal(BodyGreen, warrior.Rgba[1]);
        Assert.NotEqual(HeadsGreen, warrior.Rgba[1]);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 0, 1),
            geometry.Materials[0].Binding);
        Assert.Equal(OblivionPspTextureOutcome.Unbound, geometry.Materials[1].Outcome);
        var rock = geometry.Materials[2].Texture;
        Assert.NotNull(rock);
        Assert.Equal("ROCK", rock.Name);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 2, 1),
            geometry.Materials[2].Binding);

        var diagnostic = Assert.Single(model.Diagnostics);
        Assert.Equal(OblivionPspWorldModelBuilder.TextureUnboundCode, diagnostic.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, diagnostic.Severity);
        Assert.Equal("texture 'an_wall01' is in no dictionary live when this zone loads (its own and the persistent " +
                     "streams Body, Heads): untextured, as the game draws it; only Anti holds it (another zone, " +
                     "released and purged before this zone's stream loads)", Resolve(diagnostic));

        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal("ReverseEngineered", (string)state["binding"]!["provenance"]!);
        var chain = state["textureChain"]!;
        Assert.True((bool)chain["read"]!);
        Assert.True((bool)chain["complete"]!);
        Assert.Equal("synthetic", (string)chain["build"]!);
        Assert.Equal(GlenSearched, chain["searched"]!.AsArray().Select(static item => (string)item!["entry"]!));
        Assert.DoesNotContain(state["approximated"]!.AsArray(),
            static node => (string?)node!["field"] == "textures/dictionary-binding");
        var materials = Row(model, OblivionPspWorldNativeState.MaterialsKind)["materials"]!;
        Assert.Equal(("Persistent", "Body", 0, 1, "Bound"), ((string)materials[0]![17]!, (string)materials[0]![18]!,
            (int)materials[0]![19]!, (int)materials[0]![20]!, (string)materials[0]![21]!));
        Assert.Equal("Unbound", (string)materials[1]![21]!);
        Assert.Equal(OblivionPspWorldNativeState.MaterialsPayloadVersion,
            Assert.Single(model.NativeStates, static row => row.Kind == OblivionPspWorldNativeState.MaterialsKind)
                .Version);

        var scene = await source.LoadSceneAsync(glen, token);
        Assert.NotNull(scene);
        var world = OblivionPspWorldInspection.DescribeSceneElement(glen, scene, OblivionPspWorldLegend.GeometryElement);
        Assert.NotNull(world);
        var binding = Assert.Single(world.Properties, static property => property.Key == "Texture binding").Value;
        Assert.Contains("Glen (0 raster(s)), Body (3 raster(s)), Heads (1 raster(s))", binding, StringComparison.Ordinal);
        Assert.Contains(world.Properties, static property => property.Key == "Untextured as in the game");
        Assert.DoesNotContain(world.Properties, static property => property.Key == "Unresolved textures");
    }

    /// <summary>
    ///     The near miss that pins the gate: the same tree under the retail table (whose rows name the 2006-11-21 and
    ///     2007-1-11 packs only) keeps the own-entry rule word for word: the catalog reads no persistent stream and says why,
    ///     every name of Glen is unresolved (three warnings, today's texts and the clause that the game also searches the
    ///     persistent streams), the detail is today's, the binding Assumed, no new diagnostic.
    /// </summary>
    [Fact]
    public async Task UnrecognizedPack_KeepsTheOwnEntryRule()
    {
        using var install = OblivionPspTextureChainTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(GlenId, out var glen));

        Assert.Contains("textures: 0 of 3 in the entry, 3 unresolved (3 names; drawn untextured);", glen.Detail,
            StringComparison.Ordinal);
        var persistent = source.CatalogResult!.Persistent;
        Assert.Null(persistent.List);
        Assert.Empty(persistent.LoadOrder);
        Assert.StartsWith("the pack's directory SHA-256 ", persistent.NotReadReason, StringComparison.Ordinal);
        Assert.EndsWith(" names no build whose persistent streams were read (2006-11-21, 2007-1-11)",
            persistent.NotReadReason, StringComparison.Ordinal);

        var model = await source.LoadModelAsync(GlenId, token);

        Assert.NotNull(model);
        Assert.Empty(model.Images);
        Assert.All(model.Diagnostics, static diagnostic =>
        {
            Assert.Equal(OblivionPspWorldModelBuilder.TextureUnresolvedCode, diagnostic.Code);
            Assert.Equal(SceneDiagnosticSeverity.Warning, diagnostic.Severity);
        });
        Assert.Equal(GlenUnresolved, model.Diagnostics.Select(Resolve));
        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal("Assumed", (string)state["binding"]!["provenance"]!);
        Assert.False((bool)state["textureChain"]!["read"]!);
    }

    /// <summary>
    ///     A recognized pack whose list names a stream the pack lacks (Quests, loaded after Body): one persistent-streams
    ///     warning for the document; an_wall01 is unresolved (a warning naming the gap), not unbound; warrior01 and 'Rock'
    ///     still bind Body but each warns that Quests, which the game walks first, does not read; the detail and the
    ///     Inspection title say the chain is incomplete. Near miss: the complete chain above (one information diagnostic,
    ///     no warning).
    /// </summary>
    [Fact]
    public async Task IncompleteChain_WarnsAndNeverCallsAMissTheGames()
    {
        using var install = OblivionPspTextureChainTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0,
            OblivionPspTextureChainTestData.Table(install.Root, "Quests"));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(GlenId, out var glen));

        Assert.Contains("1 unresolved (1 names; drawn untextured) (the persistent stream Quests is not in the pack)",
            glen.Detail, StringComparison.Ordinal);
        var model = await source.LoadModelAsync(GlenId, token);

        Assert.NotNull(model);
        var codes = model.Diagnostics.Select(static diagnostic => diagnostic.Code).ToArray();
        Assert.Single(codes, static code => code == OblivionPspWorldModelBuilder.PersistentStreamsUnreadCode);
        Assert.Single(codes, static code => code == OblivionPspWorldModelBuilder.TextureUnresolvedCode);
        Assert.Equal(2, codes.Count(static code => code == OblivionPspWorldModelBuilder.TextureBindingUncertainCode));
        Assert.DoesNotContain(OblivionPspWorldModelBuilder.TextureUnboundCode, codes);
        Assert.Contains("texture 'warrior01' binds raster 0 of the persistent stream Body",
            Resolve(model.Diagnostics.First(static diagnostic =>
                diagnostic.Code == OblivionPspWorldModelBuilder.TextureBindingUncertainCode)), StringComparison.Ordinal);
        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal("Assumed", (string)state["binding"]!["provenance"]!);
        Assert.False((bool)state["textureChain"]!["complete"]!);

        var scene = await source.LoadSceneAsync(glen, token);
        Assert.NotNull(scene);
        var world = OblivionPspWorldInspection.DescribeSceneElement(glen, scene, OblivionPspWorldLegend.GeometryElement);
        Assert.NotNull(world);
        Assert.Contains(world.Properties, static property => property.Key == "Unresolved textures");
    }

    private static string Resolve(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static JsonNode Row(ModelDocument model, string kind)
    {
        var row = Assert.Single(model.NativeStates, state => state.Kind == kind);
        var payload = JsonNode.Parse(row.PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }
}
