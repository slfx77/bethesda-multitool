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
///     and, as the near miss that pins the gate, the same tree under the retail table, which recognizes nothing there; and
///     the same for a June-style tree whose zones bind in G, the game's ZoneTXD dictionary, searched as on a fresh entry
///     (<see cref="OblivionPspZoneTxdTestData" />).
/// </summary>
public sealed class OblivionPspTextureChainSourceTests
{
    private const string GlenId = "oblivion-psp/zone/glen";

    /// <summary>The green byte of Body's CLUT (<see cref="OblivionPspTextureChainTestData.BodyClut" />).</summary>
    private const byte BodyGreen = 0xB0;

    /// <summary>The green byte of Heads' CLUT (<see cref="OblivionPspTextureChainTestData.HeadsClut" />).</summary>
    private const byte HeadsGreen = 0xC0;

    private const string PrisonId = "oblivion-psp/zone/prison";

    private const string CryptId = "oblivion-psp/zone/crypt";

    /// <summary>The green byte of GlobalStream's 'shared' (<see cref="OblivionPspZoneTxdTestData.GlobalClut" />).</summary>
    private const byte GlobalGreen = 0xD0;

    /// <summary>The green byte of Prison.txd's 'shared' (<see cref="OblivionPspZoneTxdTestData.LooseSharedClut" />).</summary>
    private const byte LooseSharedGreen = 0x50;

    /// <summary>The green byte of Prison.txd's 'rock' (<see cref="OblivionPspZoneTxdTestData.FirstRockClut" />).</summary>
    private const byte FirstRockGreen = 0x60;

    /// <summary>The green byte of Prison.txd's 'ROCK' (<see cref="OblivionPspZoneTxdTestData.SecondRockClut" />).</summary>
    private const byte SecondRockGreen = 0x70;

    private const string ZoneTxdRow = "textures/zonetxd-fresh-entry";

    private static readonly string[] GlenImages = ["warrior01", "ROCK"];

    private static readonly string[] PrisonImages = ["wall", "shared", "rock"];

    private static readonly string[] PrisonSearched = ["GlobalStream", "Prison.txd"];

    private static readonly string[] CryptTransitions = ["Prison-Crypt.txd", "-Crypt.txd"];

    private static readonly string[] CryptFrom = ["Prison", ""];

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
    ///     The near miss that pins the gate: the same tree under the retail table (whose rows name the six corpus packs
    ///     only) keeps the own-entry rule word for word: the catalog reads no persistent stream and says why,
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
        Assert.EndsWith(" names no build whose persistent streams were read (2006-6-9, 2006-11-21, 2007-1-11, " +
                        "2007-1-31, 2007-2-1, 2007-4-27)", persistent.NotReadReason, StringComparison.Ordinal);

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

    /// <summary>
    ///     A June-style pack the table recognizes (one persistent stream, GlobalStream; zones with no dictionary of their
    ///     own): each zone's chain is GlobalStream, then G as on a fresh entry, its loose ZoneTXD file walked first stored
    ///     raster first (re-14). Prison's 'shared' binds GlobalStream (green 0xD0; near miss G first: Prison.txd's 0x50),
    ///     'Rock' binds Prison.txd raster 1 'rock' (0x60; near miss last stored first: 'ROCK', 0x70) and 'wall' binds in G;
    ///     the detail, the census, the images, the render-state row (payload 3, the zoneTxd object, the approximated
    ///     textures/zonetxd-fresh-entry row counting the 2 used materials bound in G, the binding Assumed because they bind
    ///     in G: review R-06) and the Inspection say so. Crypt holds the two transitions in entry order (XPrison-Crypt.txd is
    ///     no transition: the near miss of the name rule), its row counts only 'moss' and names them, and its 'wall', held
    ///     only by Prison's ZoneTXD file, is unbound, the text adding that entered from Prison the game may still bind the
    ///     copy Prison left in G (review R-04).
    /// </summary>
    [Fact]
    public async Task JunePack_SearchesGAsAFreshEntry()
    {
        using var install = OblivionPspZoneTxdTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0,
            OblivionPspZoneTxdTestData.Table(install.Root));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(PrisonId, out var prison));
        Assert.True(catalog.TryGetEntry(CryptId, out var crypt));

        Assert.Contains("textures: 0 of 3 in the entry, 1 in persistent streams (GlobalStream 1), 2 in Prison.txd;",
            prison.Detail, StringComparison.Ordinal);
        Assert.Contains("textures: 0 of 2 in the entry, 1 in Crypt.txd, 1 in no live dictionary (1 names; untextured, " +
                        "as the game draws them);", crypt.Detail, StringComparison.Ordinal);
        var result = source.CatalogResult!;
        Assert.True(result.Persistent.IsComplete);
        var prisonZone = result.Zones["prison"];
        Assert.True(prisonZone.TextureChain.IsComplete);
        Assert.Equal(PrisonSearched, prisonZone.TextureChain.Searched.Select(static item => item.EntryName));
        Assert.Empty(prisonZone.ZoneTxdTransitions);
        var cryptZone = result.Zones["crypt"];
        Assert.Equal(CryptTransitions, cryptZone.ZoneTxdTransitions.Select(static item => item.EntryName));
        Assert.Equal(CryptFrom, cryptZone.ZoneTxdTransitions.Select(static item => item.From));

        var geometry = await source.LoadGeometryAsync(prison, token);
        var model = await source.LoadModelAsync(PrisonId, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        Assert.Equal(PrisonImages, model.Images.Select(static image => image.Name));
        Assert.Empty(model.Diagnostics);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Loose, "Prison.txd", 0, 0, 0),
            geometry.Materials[0].Binding);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "GlobalStream", 0, 0, 1),
            geometry.Materials[1].Binding);
        Assert.Equal(GlobalGreen, Green(geometry.Materials[1]));
        Assert.NotEqual(LooseSharedGreen, Green(geometry.Materials[1]));
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Loose, "Prison.txd", 0, 1, 1),
            geometry.Materials[2].Binding);
        Assert.Equal(FirstRockGreen, Green(geometry.Materials[2]));
        Assert.NotEqual(SecondRockGreen, Green(geometry.Materials[2]));

        Assert.Equal(3, Assert.Single(model.NativeStates,
            static row => row.Kind == OblivionPspWorldNativeState.RenderStateKind).Version);
        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal("Assumed", (string)state["binding"]!["provenance"]!);
        Assert.True((bool)state["textureChain"]!["complete"]!);
        var zoneTxd = state["textureChain"]!["zoneTxd"]!;
        Assert.Equal("Prison.txd", (string)zoneTxd["file"]!);
        Assert.Equal("first stored first", (string)zoneTxd["order"]!);
        Assert.Empty(zoneTxd["transitions"]!.AsArray());
        Assert.Equal(2, Field(state["approximated"]!, ZoneTxdRow));

        var cryptModel = await source.LoadModelAsync(CryptId, token);

        Assert.NotNull(cryptModel);
        var cryptState = Row(cryptModel, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal(1, Field(cryptState["approximated"]!, ZoneTxdRow));
        Assert.Contains("this pack holds Prison-Crypt.txd, -Crypt.txd", Reason(cryptState["approximated"]!, ZoneTxdRow),
            StringComparison.Ordinal);
        Assert.Equal(CryptTransitions, cryptState["textureChain"]!["zoneTxd"]!["transitions"]!.AsArray()
            .Select(static item => (string)item!["entry"]!));
        var unbound = Assert.Single(cryptModel.Diagnostics);
        Assert.Equal(OblivionPspWorldModelBuilder.TextureUnboundCode, unbound.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, unbound.Severity);
        Assert.Equal("texture 'wall' is in no dictionary live when this zone loads (its own, the persistent stream " +
                     "GlobalStream, and the loose Crypt.txd): untextured, as the game draws it; only Prison holds it " +
                     "(another zone, released and purged before this zone's stream loads; entered from it, the game may " +
                     "still hold its ZoneTXD textures in G (only the PostPurge after this zone's load prunes them) and " +
                     "bind the name there: BMT searches G as on a fresh entry)", Resolve(unbound));

        var scene = await source.LoadSceneAsync(prison, token);
        Assert.NotNull(scene);
        var world = OblivionPspWorldInspection.DescribeSceneElement(prison, scene, OblivionPspWorldLegend.GeometryElement);
        Assert.NotNull(world);
        var binding = Assert.Single(world.Properties, static property => property.Key == "Texture binding").Value;
        Assert.Contains("G is searched as on a fresh entry, holding only Prison.txd", binding, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The near miss that pins the gate for G: the same June-style tree under the retail table, which recognizes no
    ///     synthetic pack, searches no persistent stream ('shared' binds Prison.txd's copy, raster 3, green 0x50, not
    ///     GlobalStream's 0xD0), while the loose entry keeps G's first stored first order in every chain ('Rock' still binds
    ///     'rock', 0x60); the binding is Assumed and the textureChain unread, its zoneTxd object kept.
    /// </summary>
    [Fact]
    public async Task JunePack_UnderTheRetailTable_KeepsTheOwnEntryRule()
    {
        using var install = OblivionPspZoneTxdTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(PrisonId, out var prison));

        Assert.False(source.CatalogResult!.Persistent.IsRead);
        Assert.Contains("textures: 0 of 3 in the entry, 3 in Prison.txd;", prison.Detail, StringComparison.Ordinal);
        var geometry = await source.LoadGeometryAsync(prison, token);
        var model = await source.LoadModelAsync(PrisonId, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Loose, "Prison.txd", 0, 3, 0),
            geometry.Materials[1].Binding);
        Assert.Equal(LooseSharedGreen, Green(geometry.Materials[1]));
        Assert.Equal(FirstRockGreen, Green(geometry.Materials[2]));
        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal("Assumed", (string)state["binding"]!["provenance"]!);
        Assert.False((bool)state["textureChain"]!["read"]!);
        Assert.Equal("Prison.txd", (string)state["textureChain"]!["zoneTxd"]!["file"]!);
    }

    /// <summary>The green byte of a bound texture's first texel (index 0 of its CLUT).</summary>
    private static byte Green(OblivionPspMaterialTexture resolution)
    {
        var texture = resolution.Texture;
        Assert.NotNull(texture);
        return texture.Rgba[1];
    }

    /// <summary>The value of a fidelity list's row.</summary>
    private static int Field(JsonNode list, string field)
    {
        var item = Assert.Single(list.AsArray(), node => (string?)node!["field"] == field);
        return (int)item!["value"]!;
    }

    /// <summary>The reason of a fidelity list's row.</summary>
    private static string Reason(JsonNode list, string field)
    {
        var item = Assert.Single(list.AsArray(), node => (string?)node!["field"] == field);
        return (string)item!["reason"]!;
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
