using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The objects of a map as upright cards (<see cref="TravelsSceneCards" />) in the model of fixture G
///     (<see cref="TravelsSceneGeometryTests" />, Dawnstar map 2 over <see cref="TravelsSceneTestPictures" />, 3 x 3
///     cells, with a gate: images and materials 0 to 4, meshes 0 to 2, nodes 0 to 3 are the map's), and over a synthetic
///     install that holds object pictures (<see cref="TravelsSceneTestInstalls" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The two cards.</b> A type-2 monster ("Bandit") at (2, 1) and chest 0 at (1, 2): each other's transpose, so
///         a card placed at (y, x) stands where the other one should. Dawnstar's art names <c>ban_male_mid.png</c> for
///         types 1 to 5 and <c>chestmidclosed.png</c> for a chest (S6-slots-dawnstar 5.3); the synthetic pictures are
///         36 x 96 with the pattern's transparent pixels (tag 30) and 27 x 23 opaque (tag 31). Expected anchors
///         (144 x + 72, 0, 144 y + 72): the monster (360, 0, 216), the chest (216, 0, 360).
///     </para>
/// </remarks>
public sealed class TravelsSceneCardsTests
{
    private const string TwoCardsText =
        "Objects as a new game places them: 1 monsters, 1 chests and 0 people stand as upright cards on their " +
        "cells; in play monsters move and chests can be emptied. Each card is the whole picture the game draws for " +
        "that object two cells ahead (its middle slots 4 to 6), one unit a pixel, standing on the floor at the " +
        "middle of its cell and turned to the camera, as the game draws its object pictures flat to the screen; the " +
        "size and the standing point are DERIVED from the scale of the face two cells ahead. No card was compared " +
        "with the running games: the cards are this app's presentation. The 3D view's walk passes through the " +
        "monster and chest cards; a person's cell blocks it.";

    private const string MarkersLabel =
        "markers: monsters, chests and people as cards, where the game puts them at the start";

    private const string HubTail =
        "The people whose picture the install holds stand as cards (diagnostic bmt.travels.object-cards, which " +
        "names any other); anything the game writes while it runs is not drawn.";

    private const string FemalePictureUnread =
        "(its picture ban_fem_mid.png is not available: Dawnstar draws its objects from ban_fem_mid.png, which the " +
        "install does not hold (imgfiles.lmp has no member of that name))";

    private const string WardenNotCarded =
        "Warden (monster type 41) at (1, 2) (its picture wardenmid.cus is not available: Stormhold draws its " +
        "objects from wardenmid.cus, which the install does not hold)";

    private const string ArantamoNotCarded =
        "Arantamo at (12, 3) (the game draws the camp's people only when straight ahead, composed of parts " +
        "(S6-slots-stormhold 7.3), and has no single picture for them)";

    private static readonly int[] RootChildren = [1, 2, 3];

    private static readonly int[] ChildrenWithCards = [1, 2, 3, 4, 5];

    private static readonly int[] CardNodes = [4, 5];

    private static readonly int[] FloorMembers = [2];

    private static readonly int[] CeilingMembers = [3];

    private static readonly int[] QuadIndices = [0, 3, 2, 0, 2, 1];

    private static readonly int[] TownCardNodes = [4, 5, 6, 7, 8];

    private static readonly int[] MaleCardNodes = [4, 5];

    private static readonly string[] LayerIds =
        ["scene.lights", "scene.markers", "scene.collision", "scene.editor", "scene.terrain", "scene.ceilings"];

    private static readonly string[] CardImageNames = ["card ban_male_mid.png", "card chestmidclosed.png"];

    private static readonly string[] TwoCardPictures = ["ban_male_mid.png", "chestmidclosed.png"];

    private static readonly string[] CardDiagnosticCodes =
    [
        "bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-colors",
        "bmt.travels.object-cards"
    ];

    private static readonly string[] MapDiagnosticCodes =
        ["bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-colors"];

    private static readonly string[] PlacedNotGenerated = ["bags and items", "neighbor maps past an edge"];

    private static readonly string[] DawnstarCardPictures =
        ["trollmid.png", "ice_mid.png", "ban_fem_mid.png", "ban_male_mid.png"];

    private static readonly string[] StormholdCardPictures =
        ["trainer_male_mid.cus", "wardenmid.cus", "chestmidclosed.cus"];

    private static readonly string[] StormholdNotCarded = [WardenNotCarded, ArantamoNotCarded];

    private static readonly string[] TownNodeNames =
    [
        "Weapon Peddler at (12, 12)", "Heavy Armor Peddler at (6, 11)", "Light Armor Peddler at (7, 7)",
        "Jakar's at (12, 8)", "Eustacia at (12, 6)"
    ];

    private static readonly (string Name, int Width, int Height)[] TownPictures =
        [("ban_male_mid.png", 20, 30), ("ban_fem_mid.png", 18, 40)];

    private static readonly (string Name, int Width, int Height)[] MalePictureOnly = [("ban_male_mid.png", 20, 30)];

    private static readonly string[] MaleNodeNames = ["Weapon Peddler at (12, 12)", "Heavy Armor Peddler at (6, 11)"];

    private static readonly string[] FemaleNotCarded =
    [
        "Light Armor Peddler at (7, 7) " + FemalePictureUnread, "Jakar's at (12, 8) " + FemalePictureUnread,
        "Eustacia at (12, 6) " + FemalePictureUnread
    ];

    private static readonly Dictionary<string, string> NoneUnread = new(StringComparer.Ordinal);

    private static readonly string LongReason = new string('r', 300) + ".";

    private static readonly Dictionary<string, string> WardenUnread = new(StringComparer.Ordinal)
    {
        ["wardenmid.cus"] = "Stormhold draws its objects from wardenmid.cus, which the install does not hold."
    };

    private static readonly TravelsMonsterRecord Bandit = new(2, 0, 2, 1, 2, "Bandit", (byte)7, (short)1);

    private static readonly TravelsChestRecord Chest =
        new(2, 0, 3, 1, 2, 1, 1, 12, "Iron Dagger", (short)1, 1);

    /// <summary>
    ///     Both cards are child nodes of the map after its node 3, in record order (the monster, then the chest), each
    ///     with its picture's mesh (3 and 4, after the map's three), the cards' one billboard instance and the transform
    ///     role, at its anchor: the monster (360, 0, 216), the chest (216, 0, 360). Shared's structural validation accepts
    ///     the document. Controls that must fail: a transposed placement puts the monster at (216, 0, 360); a mirrored
    ///     column (2 - x) at (72, 0, 216); a card that is not a child of the map leaves node 0's children [1, 2, 3].
    /// </summary>
    [Fact]
    public void Cards_AreChildBillboardsOfTheMap()
    {
        var document = Document(TwoCards());

        Assert.Equal(6, document.Nodes.Count);
        Assert.Equal(ChildrenWithCards, document.Nodes[0].Children);
        var monster = document.Nodes[4];
        Assert.Equal("Bandit (monster type 2) at (2, 1)", monster.Name);
        Assert.Equal(new Vector3(360, 0, 216), monster.LocalTransform.Translation);
        Assert.Equal(3, monster.MeshIndex);
        var chest = document.Nodes[5];
        Assert.Equal("chest 0 at (1, 2)", chest.Name);
        Assert.Equal(new Vector3(216, 0, 360), chest.LocalTransform.Translation);
        Assert.Equal(4, chest.MeshIndex);
        foreach (var node in document.Nodes.Skip(4))
        {
            Assert.Same(TravelsSceneCards.Billboard, node.Billboard);
            Assert.Equal(SceneNodeRole.Transform, node.Role);
            Assert.Null(node.Presentation);
        }

        var billboard = TravelsSceneCards.Billboard;
        Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
        Assert.Equal(Vector3.UnitY, billboard.LockedAxis);
        Assert.Equal(SceneBillboardAxisFrame.Document, billboard.LockedAxisFrame);
        Assert.True(billboard.Rigid);
        Assert.Equal(Vector3.UnitZ, billboard.Front);
        Assert.Equal(Vector3.UnitY, billboard.Up);
        Assert.Equal(5, document.Meshes.Count);
        SceneValidation.ValidateStructure(document, TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     A card stands on its bottom edge, one unit a pixel: the monster's quad (36 x 96) is (-18, 96, 0), (18, 96, 0),
    ///     (18, 0, 0), (-18, 0, 0) with UVs (0, 0), (1, 0), (1, 1), (0, 1) and triangles 0 3 2, 0 2 1, wound
    ///     counter-clockwise seen from +Z; the chest's (27 x 23) spans X -13.5 to 13.5 and Y 0 to 23. Controls that must
    ///     fail: a vertically centred quad has its bottom at Y -48; a quad of half size spans X -9 to 9; a mirrored
    ///     picture has UV (1, 0) at its top-left corner.
    /// </summary>
    [Fact]
    public void Card_StandsOnItsBottomEdge()
    {
        var document = Document(TwoCards());

        var monster = Assert.Single(document.Meshes[3].Primitives);
        Assert.Equal("card ban_male_mid.png", monster.Name);
        Assert.Equal(5, monster.MaterialIndex);
        Assert.Equal(QuadIndices, monster.Indices);
        Assert.Equal(SceneNormalMode.Flat, monster.NormalMode);
        var v = monster.Vertices;
        Assert.Equal(new Vector3(-18, 96, 0), v[0].Position);
        Assert.Equal(new Vector3(18, 96, 0), v[1].Position);
        Assert.Equal(new Vector3(18, 0, 0), v[2].Position);
        Assert.Equal(new Vector3(-18, 0, 0), v[3].Position);
        Assert.Equal(new Vector2(0, 0), v[0].TexCoord);
        Assert.Equal(new Vector2(1, 0), v[1].TexCoord);
        Assert.Equal(new Vector2(1, 1), v[2].TexCoord);
        Assert.Equal(new Vector2(0, 1), v[3].TexCoord);
        var a = v[monster.Indices[0]].Position;
        var b = v[monster.Indices[1]].Position;
        var c = v[monster.Indices[2]].Position;
        Assert.True(Vector3.Cross(b - a, c - a).Z > 0);

        var chest = Assert.Single(document.Meshes[4].Primitives);
        Assert.Equal(6, chest.MaterialIndex);
        Assert.Equal(new Vector3(-13.5f, 23, 0), chest.Vertices[0].Position);
        Assert.Equal(new Vector3(13.5f, 0, 0), chest.Vertices[2].Position);
    }

    /// <summary>
    ///     The cards are the members [4, 5] of the conventional <c>scene.markers</c> set, relabeled "markers: monsters,
    ///     chests and people as cards, where the game puts them at the start" (design 3.3), default-off, source kind <c>bmt.scene.include</c>; the six
    ///     sets keep their identities and order, the floor [2] and the ceiling [3]. Control that must fail: a set of the
    ///     reader's own, which <c>SceneLayerKinds</c> forbids a registered reader, would make seven sets.
    /// </summary>
    [Fact]
    public void Cards_AreInTheMarkersSet_Relabeled()
    {
        var document = Document(TwoCards());

        Assert.Equal(LayerIds, document.LayerSets.Select(static set => set.Id));
        var markers = document.LayerSets[1];
        Assert.Equal(MarkersLabel, markers.Label);
        Assert.Equal(CardNodes, markers.Members);
        Assert.False(markers.DefaultOn);
        Assert.Equal("bmt.scene.include", markers.SourceKind);
        Assert.Equal(FloorMembers, document.LayerSets[4].Members);
        Assert.Equal(CeilingMembers, document.LayerSets[5].Members);
        Assert.Equal("lights", document.LayerSets[0].Label);
    }

    /// <summary>
    ///     Each card picture is one derived cut image of the WHOLE picture, named <c>card &lt;picture&gt;</c> (5 and 6,
    ///     after the gate), with the layout <c>row-major</c> that Shared's GLB image preparation takes and the picture's
    ///     size; the payload, decoded by the app's PNG decoder, is the picture as it is: (0, 0) is (0, 0, 30, 255),
    ///     (3, 0) transparent, (35, 95) (35, 95, 30, 255). Its material binds image 5 through sampler 1, masked at 0.5
    ///     (the picture has a transparent pixel), unlit and double-sided; the opaque chest picture's material 6 is
    ///     opaque. Two samplers: the map's (Repeat, ClampToEdge) and the cards' (ClampToEdge both ways, Nearest both
    ///     ways). Controls that must fail: a mirrored payload has (35, 0, 30, 255) at (0, 0); a binding through sampler 0
    ///     would repeat the picture; a masked opaque picture or an opaque masked one.
    /// </summary>
    [Fact]
    public void Cards_AreMaskedNearestUnlitWholePictures()
    {
        var document = Document(TwoCards());

        Assert.Equal(CardImageNames, document.Images.Skip(5).Select(static image => image.Name));
        var source = document.Images[5].Source;
        Assert.NotNull(source);
        Assert.Equal(SceneImageOrigin.Derived, source.Origin);
        Assert.Equal("row-major", source.Descriptor.Layout);
        Assert.Equal("the games' PNG palettes as decoded; a phone screen's response is not known",
            source.Descriptor.ColorSpaceEvidence);
        Assert.NotNull(source.Derivation);
        Assert.NotNull(source.Derivation.Payload);
        var picture = PngImageDecoder.Decode(source.Derivation.Payload.CopyContent());
        Assert.Equal(36, picture.Width);
        Assert.Equal(96, picture.Height);
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 30), Rgba(picture.Pixels, 36, 0, 0));
        Assert.Equal(0, Rgba(picture.Pixels, 36, 3, 0)[3]);
        Assert.Equal(TravelsObjectTestPictures.Expected(35, 95, 30), Rgba(picture.Pixels, 36, 35, 95));

        var monster = document.Materials[5];
        Assert.Equal<SceneTextureBinding?>(new SceneTextureBinding(5, 1), monster.Texture);
        Assert.Equal(SceneAlphaMode.Mask, monster.AlphaMode);
        Assert.Equal(0.5f, monster.AlphaCutoff);
        Assert.True(monster.Unlit);
        Assert.True(monster.DoubleSided);
        var chest = document.Materials[6];
        Assert.Equal<SceneTextureBinding?>(new SceneTextureBinding(6, 1), chest.Texture);
        Assert.Equal(SceneAlphaMode.Opaque, chest.AlphaMode);

        Assert.Equal(2, document.Samplers.Count);
        Assert.Equal(TravelsSceneDocuments.Sampler, document.Samplers[0]);
        var cards = document.Samplers[1];
        Assert.Equal(SceneTextureWrap.ClampToEdge, cards.WrapU);
        Assert.Equal(SceneTextureWrap.ClampToEdge, cards.WrapV);
        Assert.Equal(SceneTextureFilter.Nearest, cards.MinFilter);
        Assert.Equal(SceneTextureFilter.Nearest, cards.MagFilter);
    }

    /// <summary>
    ///     The fourth diagnostic, <c>bmt.travels.object-cards</c>, is exactly the worked text ("1 monsters, 1 chests and 0
    ///     people", the plural rule plain); the native row gains <c>objects</c> (state, rule, 1 monster, 1 chest, 0 people,
    ///     2 cards, the two pictures, none without a card) and its <c>notGenerated</c> becomes bags and items and the
    ///     neighbor maps; the generated text's tail names the two kinds that stand as cards (no people: none is carded)
    ///     and the geometry text names the cards diagnostic. Control that must fail: a type-12 troll in the bandit's place adds the sentence that 1 card stands
    ///     for an object Dawnstar's view may not draw, which the bandit's text does not hold.
    /// </summary>
    [Fact]
    public void Diagnostic_SaysWhereTheGamePutsThem()
    {
        var document = Document(TwoCards());

        Assert.Equal(CardDiagnosticCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Equal(TwoCardsText, Text(document, 3));
        Assert.EndsWith("Not generated: bags and items; the monsters and chests stand as cards (diagnostic " +
                        "bmt.travels.object-cards).", Text(document, 0), StringComparison.Ordinal);
        Assert.Contains("Not modeled: the objects as the game draws them (they stand as cards: diagnostic " +
                        "bmt.travels.object-cards), the neighbor maps past an edge", Text(document, 1),
            StringComparison.Ordinal);

        var payload = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        Assert.Equal(PlacedNotGenerated, Strings(payload["notGenerated"]));
        var objects = payload["objects"];
        Assert.NotNull(objects);
        Assert.Equal("as a new game places them", objects["state"]!.GetValue<string>());
        Assert.Equal("dawnstar.objects.1", objects["rule"]!.GetValue<string>());
        Assert.Null(objects["refusal"]);
        Assert.Equal(1, objects["monsters"]!.GetValue<int>());
        Assert.Equal(1, objects["chests"]!.GetValue<int>());
        Assert.Equal(0, objects["people"]!.GetValue<int>());
        Assert.Equal(2, objects["cards"]!.GetValue<int>());
        Assert.Equal(TwoCardPictures, Strings(objects["pictures"]));
        Assert.Empty(Strings(objects["notCarded"]));

        var troll = new TravelsMonsterRecord(2, 0, 2, 1, 12, "Trollkin", (byte)7, (short)1);
        var trollPictures = new TravelsObjectPictures([
            TravelsObjectTestPictures.Picture("trollmid.png", 30, 40, 32),
            TravelsObjectTestPictures.Opaque("chestmidclosed.png", 27, 23, 31)
        ]);
        var trollCards = TravelsSceneCards.For(Objects([troll], [Chest], [], null), TravelsObjectArt.Dawnstar,
            trollPictures, NoneUnread);
        var trollText = TravelsSceneCards.DiagnosticText(trollCards);
        Assert.StartsWith(TwoCardsText, trollText, StringComparison.Ordinal);
        Assert.EndsWith(" 1 of these cards stand for objects that Dawnstar's view may not draw (trolls, ice warriors " +
                        "and champions: its picture loader is not settled, S6-slots-dawnstar 11.1 and 11.2); they " +
                        "show the pictures its drawing code names.", trollText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The card picture of each object is the middle-distance picture the games' tables name (S6-slots-dawnstar 5.3
    ///     and 7.1, S6-slots-stormhold 5.1 and 5.2), each once in first-use order. Dawnstar: a type-12 troll
    ///     <c>trollmid.png</c>, a type-30 ice warrior <c>ice_mid.png</c>, the champion offered as "A" (Alhavara)
    ///     <c>ban_fem_mid.png</c>, the one offered as "C" (Chung) <c>ban_male_mid.png</c>; all four cards are marked as
    ///     objects its view may not draw. Stormhold: a type-1 trainer <c>trainer_male_mid.cus</c>, the type-41 Warden
    ///     <c>wardenmid.cus</c>, a chest <c>chestmidclosed.cus</c>, and no picture for the camp person. Controls that
    ///     must fail: the loader's band order (S6-slots-dawnstar mutation 8) names <c>ice_mid.png</c> for the troll;
    ///     the far pictures name <c>trollfar.png</c>.
    /// </summary>
    [Fact]
    public void CardPictures_FollowTheGamesTables()
    {
        var dawnstar = Objects(
            [
                new TravelsMonsterRecord(3, 0, 2, 1, 12, "Trollkin", (byte)7, (short)1),
                new TravelsMonsterRecord(3, 1, 0, 2, 30, "Snow Warrior", (byte)7, (short)2)
            ],
            [],
            [
                new TravelsPersonRecord(3, 5, "Alhavara", "A", 1, 1),
                new TravelsPersonRecord(3, 7, "Chung", "C", 0, 0)
            ],
            null);
        Assert.Equal(DawnstarCardPictures, TravelsSceneCards.CardPictureNames(dawnstar, TravelsObjectArt.Dawnstar));
        var pictures = new TravelsObjectPictures([
            TravelsObjectTestPictures.Opaque("trollmid.png", 4, 6, 40),
            TravelsObjectTestPictures.Opaque("ice_mid.png", 4, 6, 41),
            TravelsObjectTestPictures.Opaque("ban_fem_mid.png", 4, 6, 42),
            TravelsObjectTestPictures.Opaque("ban_male_mid.png", 4, 6, 43)
        ]);
        var cards = TravelsSceneCards.For(dawnstar, TravelsObjectArt.Dawnstar, pictures, NoneUnread);
        Assert.Equal(4, cards.Cards.Length);
        Assert.All(cards.Cards, static card => Assert.True(card.Unsettled));
        Assert.Equal(DawnstarCardPictures, cards.Pictures.Select(static picture => picture.Name));
        Assert.Empty(cards.NotCarded);

        var stormhold = Objects(
            [
                new TravelsMonsterRecord(37, 0, 2, 1, 1, "Trainer", (byte)7, null),
                new TravelsMonsterRecord(37, 14, 1, 2, 41, "Warden", (byte)7, null)
            ],
            [Chest],
            [new TravelsPersonRecord(1, 0, "Arantamo", "Arantamo", 12, 3)],
            null);
        Assert.Equal(StormholdCardPictures,
            TravelsSceneCards.CardPictureNames(stormhold, TravelsObjectArt.Stormhold));
    }

    /// <summary>
    ///     An object whose picture the install does not hold, and a Stormhold camp person, stand without a card and are
    ///     named, exactly, with their cells and why (the Warden with the store's own refusal, its final period dropped);
    ///     the trainer and the chest stand as cards and are not marked as unsettled, and a <c>.cus</c> card image names
    ///     its own color-space evidence (the port's widening by 17), not the PNG one. A map whose only object is a camp
    ///     person gets a set with no card and that person named. Control that must fail: carding the camp person, which
    ///     the game draws only when straight ahead and composed, would make three cards.
    /// </summary>
    [Fact]
    public void MissingPictures_AndCampPeople_AreNamedNotCarded()
    {
        var stormhold = Objects(
            [
                new TravelsMonsterRecord(37, 0, 2, 1, 1, "Trainer", (byte)7, null),
                new TravelsMonsterRecord(37, 14, 1, 2, 41, "Warden", (byte)7, null)
            ],
            [Chest],
            [new TravelsPersonRecord(1, 0, "Arantamo", "Arantamo", 12, 3)],
            null);
        var pictures = new TravelsObjectPictures([
            TravelsObjectTestPictures.Opaque("trainer_male_mid.cus", 4, 6, 50),
            TravelsObjectTestPictures.Opaque("chestmidclosed.cus", 4, 6, 51)
        ]);

        var cards = TravelsSceneCards.For(stormhold, TravelsObjectArt.Stormhold, pictures, WardenUnread);

        Assert.Equal(2, cards.Cards.Length);
        Assert.Equal(TravelsSlotKind.Monster, cards.Cards[0].Kind);
        Assert.Equal(TravelsSlotKind.Chest, cards.Cards[1].Kind);
        Assert.All(cards.Cards, static card => Assert.False(card.Unsettled));
        Assert.Equal(StormholdNotCarded, cards.NotCarded);
        var cusSource = TravelsSceneCards.Elements(cards.Pictures[0], 5).Image.Source;
        Assert.NotNull(cusSource);
        Assert.Equal("the .cus pictures' 4-bit channels widened by 17, this port's choice (how the phone widens " +
                     "them is not written); a phone screen's response is not known",
            cusSource.Descriptor.ColorSpaceEvidence);

        var camp = TravelsSceneCards.For(Objects([], [], [new TravelsPersonRecord(1, 0, "Arantamo", "Arantamo", 12, 3)],
            null), TravelsObjectArt.Stormhold, pictures, NoneUnread);
        Assert.Empty(camp.Cards);
        Assert.Equal(ArantamoNotCarded, Assert.Single(camp.NotCarded));
    }

    /// <summary>
    ///     The no-card rule. Without a set (null) the document is the map alone: 4 nodes, node 0's children [1, 2, 3], 3
    ///     meshes, 5 images and materials, one sampler, the markers set empty and labeled "markers", 3 diagnostics, no
    ///     <c>objects</c> in the payload and its five <c>notGenerated</c> entries. A set with NO card (a camp whose only
    ///     person has no picture) adds no image, material, mesh, node, sampler or markers member either, but names that
    ///     person in the cards diagnostic and the payload's <c>objects</c>, and the hub's text keeps "Not drawn: the
    ///     people". A dungeon's set with no card (its bandit's and chest's pictures not read) adds no element either,
    ///     and its generated text says that no object stands as a card. Control that must fail: the two-card document
    ///     has 6 nodes and 2 samplers.
    /// </summary>
    [Fact]
    public void NoCardRule_AddsNoElementWithoutACard()
    {
        var alone = Document(null);
        AssertMapAlone(alone);
        Assert.Equal(MapDiagnosticCodes, alone.Diagnostics.Select(static diagnostic => diagnostic.Code));
        var payload = JsonNode.Parse(Assert.Single(alone.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        Assert.Null(payload["objects"]);
        Assert.Equal(5, payload["notGenerated"]!.AsArray().Count);

        var camp = TravelsSceneCards.For(Objects([], [], [new TravelsPersonRecord(1, 0, "Arantamo", "Arantamo", 12, 3)],
            null), TravelsObjectArt.Stormhold, new TravelsObjectPictures([]), NoneUnread);
        var empty = TravelsSceneDocuments.Build(Inputs(1, camp), TestContext.Current.CancellationToken);
        AssertMapAlone(empty);
        Assert.Equal(CardDiagnosticCodes, empty.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Contains("Not carded: " + ArantamoNotCarded + ".", Text(empty, 3), StringComparison.Ordinal);
        Assert.EndsWith("Not drawn: the people (their cells are floor here) and anything the game writes while it " +
                        "runs.", Text(empty, 0), StringComparison.Ordinal);
        var emptyPayload = JsonNode.Parse(Assert.Single(empty.NativeStates).PayloadJson);
        Assert.NotNull(emptyPayload);
        Assert.Equal(0, emptyPayload["objects"]!["cards"]!.GetValue<int>());

        var uncarded = TravelsSceneCards.For(Objects([Bandit], [Chest], [], null), TravelsObjectArt.Dawnstar,
            new TravelsObjectPictures([]), NoneUnread);
        var dungeon = Document(uncarded);
        AssertMapAlone(dungeon);
        Assert.EndsWith("Not generated: bags and items; no object stands as a card (diagnostic " +
                        "bmt.travels.object-cards).", Text(dungeon, 0), StringComparison.Ordinal);

        var carded = Document(TwoCards());
        Assert.Equal(6, carded.Nodes.Count);
        Assert.Equal(2, carded.Samplers.Count);
    }

    /// <summary>
    ///     The world source's model of Dawnstar's town, in an install that holds the two bandit mid pictures
    ///     (<c>ban_male_mid.png</c> 20 x 30, <c>ban_fem_mid.png</c> 18 x 40) and no object table: its five people
    ///     (S4-town 1.3, rows 0 to 4, the cells of the town pattern) stand as cards, nodes 4 to 8 in row order, the male
    ///     picture (mesh 3) for the two peddlers of S6-slots-dawnstar 7.1 and the female one (mesh 4) for the others:
    ///     the Heavy Armor Peddler at (6, 11), (936, 0, 1656), Eustacia at (12, 6), (1800, 0, 936). The fourth diagnostic
    ///     counts 5 people. Controls that must fail: a transposed placement puts the peddler at (1656, 0, 936); the same
    ///     town in the plain install, which holds no object picture, is the map alone (4 nodes, 3 diagnostics, one
    ///     sampler, the markers set empty).
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task WorldSource_TheTownsPeopleStandAsCards()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectoryWithObjectPictures(TownPictures);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        _ = await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("travels/dungeon/1", token);

        Assert.NotNull(model);
        Assert.Equal(TownNodeNames, model.Nodes.Skip(4).Select(static node => node.Name));
        Assert.Equal(TownCardNodes, model.LayerSets[1].Members);
        Assert.Equal(new Vector3(936, 0, 1656), model.Nodes[5].LocalTransform.Translation);
        Assert.Equal(3, model.Nodes[5].MeshIndex);
        Assert.Equal(new Vector3(1800, 0, 936), model.Nodes[8].LocalTransform.Translation);
        Assert.Equal(4, model.Nodes[8].MeshIndex);
        Assert.Equal(new Vector3(-10, 30, 0), Assert.Single(model.Meshes[3].Primitives).Vertices[0].Position);
        Assert.Equal(new Vector3(-9, 40, 0), Assert.Single(model.Meshes[4].Primitives).Vertices[0].Position);
        Assert.Equal("bmt.travels.object-cards", model.Diagnostics[3].Code);
        Assert.StartsWith("Objects as a new game places them: 0 monsters, 0 chests and 5 people stand as upright",
            Text(model, 3), StringComparison.Ordinal);
        Assert.EndsWith(HubTail, Text(model, 0), StringComparison.Ordinal);

        using var plainInstall = TravelsSceneTestInstalls.DawnstarDirectory();
        await using var plain = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, plainInstall.Root);
        _ = await plain.LoadCatalogAsync(token);
        var alone = await plain.LoadModelAsync("travels/dungeon/1", token);
        Assert.NotNull(alone);
        Assert.Equal(4, alone.Nodes.Count);
        Assert.Equal(MapDiagnosticCodes, alone.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Single(alone.Samplers);
        Assert.Empty(alone.LayerSets[1].Members);
    }

    /// <summary>
    ///     A picture the install lacks costs only its own cards (each card picture is read on its own): in a Dawnstar
    ///     install that holds <c>ban_male_mid.png</c> (20 x 30) and not <c>ban_fem_mid.png</c>, the town's two male
    ///     peddlers (S6-slots-dawnstar 7.1) stand as cards, nodes 4 and 5 with mesh 3, the Weapon Peddler at (12, 12),
    ///     (1800, 0, 1800); the other three people are named with the lump's own refusal, its final period dropped.
    ///     Controls that must fail: reading every name in one call, which the first missing picture refuses whole,
    ///     leaves no card and the map alone; a set handed only when every picture reads does the same.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task WorldSource_AMissingPictureCostsOnlyItsCards()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectoryWithObjectPictures(MalePictureOnly);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        _ = await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("travels/dungeon/1", token);

        Assert.NotNull(model);
        Assert.Equal(6, model.Nodes.Count);
        Assert.Equal(MaleNodeNames, model.Nodes.Skip(4).Select(static node => node.Name));
        Assert.Equal(MaleCardNodes, model.LayerSets[1].Members);
        Assert.Equal(new Vector3(1800, 0, 1800), model.Nodes[4].LocalTransform.Translation);
        Assert.Equal(3, model.Nodes[4].MeshIndex);
        Assert.Equal(3, model.Nodes[5].MeshIndex);
        Assert.Equal(4, model.Meshes.Count);
        var payload = JsonNode.Parse(Assert.Single(model.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        var objects = payload["objects"];
        Assert.NotNull(objects);
        Assert.Equal(2, objects["cards"]!.GetValue<int>());
        Assert.Equal(FemaleNotCarded, Strings(objects["notCarded"]));
        Assert.Contains("Not carded: " + string.Join("; ", FemaleNotCarded) + ".", Text(model, 3),
            StringComparison.Ordinal);
        Assert.EndsWith(HubTail, Text(model, 0), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The cards diagnostic stays within Shared's 2,048-character bound, past which the convert summary omits the
    ///     row whole: 20 type-2 bandits at (10 + i mod 5, 10 + i div 5) whose picture did not read, each named with a
    ///     300-character reason (385 characters an entry), give the first sentence (157) and the derivation (517),
    ///     "Not carded: ", the first three entries, ". " and "17 more stand without a card; the payload's
    ///     objects.notCarded names every one.": 1,925 characters; the payload's <c>objects.notCarded</c> keeps all 20.
    ///     Two such bandits are both named with no count sentence. A refusal of 401 characters is left to the payload.
    ///     Controls that must fail: the unbounded text is 8,425 characters; listing a fourth entry or counting 16 more.
    /// </summary>
    [Fact]
    public void DiagnosticText_StaysWithinSharedsBound()
    {
        var monsters = ImmutableArray.CreateRange(Enumerable.Range(0, 20).Select(static i =>
            new TravelsMonsterRecord(2, i, 10 + i % 5, 10 + i / 5, 2, "Bandit", (byte)7, (short)i)));
        var unread = new Dictionary<string, string>(StringComparer.Ordinal) { ["ban_male_mid.png"] = LongReason };
        var cards = TravelsSceneCards.For(Objects(monsters, [], [], null), TravelsObjectArt.Dawnstar,
            new TravelsObjectPictures([]), unread);

        var text = TravelsSceneCards.DiagnosticText(cards);

        Assert.True(text.Length <= 2048, text.Length.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(1925, text.Length);
        Assert.Contains("; " + BanditNotCarded(12, 10) + ". 17 more stand without a card; ", text,
            StringComparison.Ordinal);
        Assert.EndsWith("17 more stand without a card; the payload's objects.notCarded names every one.", text,
            StringComparison.Ordinal);
        Assert.Equal(20, Strings(TravelsSceneCards.PayloadNode(cards)["notCarded"]).Length);

        var few = TravelsSceneCards.For(Objects([.. monsters.Take(2)], [], [], null), TravelsObjectArt.Dawnstar,
            new TravelsObjectPictures([]), unread);
        Assert.EndsWith("Not carded: " + BanditNotCarded(10, 10) + "; " + BanditNotCarded(11, 10) + ".",
            TravelsSceneCards.DiagnosticText(few), StringComparison.Ordinal);

        var refused = TravelsSceneCards.For(Objects([], [], [], new string('x', 401)), TravelsObjectArt.Dawnstar,
            new TravelsObjectPictures([]), NoneUnread);
        Assert.Contains("No monster or chest is placed here; the payload's objects.refusal says why. Each card ",
            TravelsSceneCards.DiagnosticText(refused), StringComparison.Ordinal);
    }

    /// <summary>The fixture-G document as Dawnstar map 2 with a card set.</summary>
    private static ModelDocument Document(TravelsSceneCardSet? cards)
    {
        return TravelsSceneDocuments.Build(Inputs(2, cards), TestContext.Current.CancellationToken);
    }

    /// <summary>Fixture G and the synthetic pictures as Dawnstar map 1 or 2, with a card set.</summary>
    private static TravelsSceneInputs Inputs(int mapId, TravelsSceneCardSet? cards)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, mapId, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read,
            TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2))
        {
            Cards = cards
        };
    }

    /// <summary>The bandit and the chest, with their two pictures.</summary>
    private static TravelsSceneCardSet TwoCards()
    {
        var pictures = new TravelsObjectPictures([
            TravelsObjectTestPictures.Picture("ban_male_mid.png", 36, 96, 30),
            TravelsObjectTestPictures.Opaque("chestmidclosed.png", 27, 23, 31)
        ]);
        return TravelsSceneCards.For(Objects([Bandit], [Chest], [], null), TravelsObjectArt.Dawnstar, pictures,
            NoneUnread);
    }

    /// <summary>A map's objects as a new game places them, under Dawnstar's rule id.</summary>
    private static TravelsMapObjects Objects(ImmutableArray<TravelsMonsterRecord> monsters,
        ImmutableArray<TravelsChestRecord> chests, ImmutableArray<TravelsPersonRecord> people, string? refusal)
    {
        return new TravelsMapObjects(2, TravelsObjectState.NewGame, monsters, chests, people, null,
            new TravelsObjectProvenance("dawnstar.objects.1", 58, 5, refusal));
    }

    /// <summary>The elements of the map alone for fixture G (<see cref="TravelsSceneDocumentsTests" /> pins them).</summary>
    private static void AssertMapAlone(ModelDocument document)
    {
        Assert.Equal(4, document.Nodes.Count);
        Assert.Equal(RootChildren, document.Nodes[0].Children);
        Assert.Equal(3, document.Meshes.Count);
        Assert.Equal(5, document.Images.Count);
        Assert.Equal(5, document.Materials.Count);
        Assert.Single(document.Samplers);
        Assert.Empty(document.LayerSets[1].Members);
        Assert.Equal("markers", document.LayerSets[1].Label);
    }

    private static string BanditNotCarded(int x, int y)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Bandit (monster type 2) at ({x}, {y}) (its picture ban_male_mid.png is not available: " +
            $"{new string('r', 300)})");
    }

    private static byte[] Rgba(byte[] pixels, int width, int x, int y)
    {
        var at = 4 * (y * width + x);
        return [pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]];
    }

    private static string Text(ModelDocument document, int diagnostic)
    {
        return document.Diagnostics[diagnostic].Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static string[] Strings(JsonNode? node)
    {
        Assert.NotNull(node);
        return node.AsArray().Select(static item => item!.GetValue<string>()).ToArray();
    }
}
