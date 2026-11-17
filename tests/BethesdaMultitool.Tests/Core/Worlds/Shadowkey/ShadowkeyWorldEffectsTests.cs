using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The effects a level script's Init creates, on the 2D map of the synthetic application directory
///     (<see cref="ShadowkeyWorldTestData" />): the install is written as there, then <c>global.spr</c> (the 12-slot pack of
///     <see cref="ShadowkeySpriteTestData.EffectPack" />: slot 3 16 x 64, slot 7 8 x 8, slot 5 empty, the rest 4 x 4) and an
///     <c>alpha.s</c> that keeps the fixture's EnterZone member and adds an Init (its calls start on line 16). alpha's
///     sprite list holds 3, 7 and 11; the cell (1, 2) under (384, 640) is the Flat prototype, floor 0. The shared fixture
///     file is not changed, so every other test keeps an <c>alpha.s</c> without an Init and no <c>global.spr</c>.
/// </summary>
public sealed class ShadowkeyWorldEffectsTests
{
    /// <summary>Drawn: slot 3 is listed, mode 1 is half, 256 and 40 on 16 x 64 give 512 x 1,280.</summary>
    internal const string DrawnCall = "Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);";

    /// <summary>Not resident: slot 1 exists (4 x 4) and the list does not hold it.</summary>
    internal const string UnlistedCall = "Level.CreateEffect(1, 1, 1, 640, 128, 64, 128, 0, 8, 8);";

    /// <summary>Not drawn: mode 2.</summary>
    internal const string ModeTwoCall = "Level.CreateEffect(7, 7, 2, 128, 128, 0, 128, 0, 8, 8);";

    /// <summary>The fixture's EnterZone member, lines 1 to 13 of every level script written here.</summary>
    private static readonly string[] EnterZoneLines =
    [
        "{",
        "\tEnterZone[ (s)",
        "\t{",
        "\t\tif( s = \"gate\" )",
        "\t\t{",
        "\t\t\tLevel.LoadLevel(\"beta\");",
        "\t\t\tGetPlayer().SetCameraStart( 300, 200, 0, 0, 16384, 0 );",
        "\t\t}",
        "\t\tif( s = \"Start\" )",
        "\t\t{",
        "\t\t\tLoadLevel(\"beta\");",
        "\t\t}",
        "\t} ]"
    ];

    /// <summary>The layers of a zone with effects: the placements, then the effects, then the arrivals.</summary>
    private static readonly string[] LayerOrder =
    [
        ShadowkeyWorldMapBuilder.FloorPlanLayerId, ShadowkeyWorldMapBuilder.FloorLayerId,
        ShadowkeyWorldMapBuilder.SolidLayerId, ShadowkeyWorldMapBuilder.CeilingLayerId,
        ShadowkeyWorldMapBuilder.TriggersLayerId, ShadowkeyWorldMapBuilder.PathsLayerId,
        ShadowkeyWorldMapBuilder.PlacementsLayerId, ShadowkeyWorldMapBuilder.EffectsLayerId,
        ShadowkeyWorldMapBuilder.ArrivalsLayerId
    ];

    /// <summary>The three markers' labels.</summary>
    private static readonly string[] EffectLabels = ["Effect 1 (sprites 3 to 5)", "Effect 2 (sprite 1)", "Effect 3 (sprite 7)"];

    /// <summary>A global.spr that is no pack: three bytes, too short for one size word.</summary>
    private static readonly byte[] NotAPack = [1, 2, 3];

    /// <summary>
    ///     Nine layers, the new one between the placements and the arrivals, labeled "Effects at load"; the unchanged
    ///     install has none (its pin is ShadowkeyWorldMapDocumentTests'). Catches a layer added to every zone.
    /// </summary>
    [Fact]
    public async Task TheMap_GainsTheEffectsLayerBetweenPlacementsAndArrivals()
    {
        using var install = EffectsInstall(DrawnCall, UnlistedCall, ModeTwoCall);
        using var plain = ShadowkeyWorldTestData.CreateInstall();

        var (map, _) = await AlphaMapAsync(install);
        var (plainMap, _) = await AlphaMapAsync(plain);

        Assert.Equal(LayerOrder, map.Document.Layers.Select(static layer => layer.Id));
        Assert.Equal("Effects at load", map.Document.Layers[7].Label);
        Assert.DoesNotContain(plainMap.Document.Layers,
            static layer => layer.Id == ShadowkeyWorldMapBuilder.EffectsLayerId);
        Assert.Equal("Effects at load",
            ShadowkeyWorldLegend.Legend.Categories[ShadowkeyWorldLegend.Effect].Label);
    }

    /// <summary>
    ///     Three markers, one per call with a place, drawn or not: ids family 5 ordinals 0 to 2, at (384, -640),
    ///     (640, -128) and (128, -128), category 14, the second (not resident) and third (mode 2) disabled. Catches a
    ///     flipped row (the first would stand at (384, -128) on a 3-row grid read flipped) and markers for drawn calls only.
    /// </summary>
    [Fact]
    public async Task Markers_StandAtTheCallsPlace()
    {
        using var install = EffectsInstall(DrawnCall, UnlistedCall, ModeTwoCall);
        var (map, _) = await AlphaMapAsync(install);

        var markers = map.Document.Layers[7].Markers;
        Assert.Equal(3, markers.Count);
        Assert.Equal(EffectLabels, markers.Select(static marker => marker.Label));
        for (var ordinal = 0; ordinal < 3; ordinal++)
        {
            Assert.Equal(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, ordinal), markers[ordinal].Id);
            Assert.Equal(ShadowkeyWorldLegend.Effect, markers[ordinal].CategoryIndex);
            Assert.Null(markers[ordinal].Heading);
        }

        Assert.Equal(new MapPoint(384, -640), markers[0].Position);
        Assert.Equal(new MapPoint(640, -128), markers[1].Position);
        Assert.Equal(new MapPoint(128, -128), markers[2].Position);
        Assert.Equal(MapMarkerStates.None, markers[0].Flags);
        Assert.Equal(MapMarkerStates.Disabled, markers[1].Flags);
        Assert.Equal(MapMarkerStates.Disabled, markers[2].Flags);
    }

    /// <summary>
    ///     The first marker's rows say what is read and what is derived; the other two say why they are not drawn. The
    ///     size and residency come from the creation slot 3 alone (4 and 5 are unlisted and 5 is empty: residency or size
    ///     taken from the last frame or from all frames fails here).
    /// </summary>
    [Fact]
    public async Task AMarkersRows_SayWhatIsReadAndDerived()
    {
        using var install = EffectsInstall(DrawnCall, UnlistedCall, ModeTwoCall);
        var (map, entry) = await AlphaMapAsync(install);
        var presentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var first = Describe(presentation, elements, 0);
        Assert.Equal("Effect 1 (sprites 3 to 5)", first.DisplayName);
        Assert.Contains(Property("Category", "Effects at load"), first.Properties);
        Assert.Contains(Property("Created by",
            "alpha.s Init, line 16: Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40)"), first.Properties);
        Assert.Contains(Property("Position (x, y, height)",
            "384, 640, 64 (zone units, 256 a tile: the picture's bottom center; a billboard has no 64-unit drop)"),
            first.Properties);
        Assert.Contains(Property("Tile position (x, y, height)", "1.5, 2.5, 0.25"), first.Properties);
        Assert.Contains(Property("Grid cell (column, row)", "1, 2 (open)"), first.Properties);
        Assert.Contains(first.Properties, static p => p.Key == "Height above the floor" &&
                                                      p.Value.StartsWith("64 (the floor here is 0: 6r51.app's floor at a point",
                                                          StringComparison.Ordinal));
        Assert.Contains(Property("Sprite", "global.spr slot 3 (the call's first frame; which slot the effect holds " +
                                           "right after creation is not read), 16 x 64 pixels; frames 3 to 5 (3)"),
            first.Properties);
        Assert.Contains(Property("Size", "512 x 1280 zone units (2 x 5 tiles): half width (s16(256 x 16) x 16) >> 8 = " +
                                         "256, height 2 x ((s16(40 x 64) x 64) >> 8) = 1280; top at 1344"),
            first.Properties);
        Assert.Contains(Property("Facing", ShadowkeyWorldInspection.EffectFacing), first.Properties);
        Assert.Contains(Property("Blend", "50% in the game (mode 1, level 128: (128 + 31) >> 6 = 2: half the " +
                                          "sprite's color code plus half the code behind it); drawn here as a 50% " +
                                          "alpha blend in linear light, which is brighter here than in the game"),
            first.Properties);
        Assert.Contains(Property("Light", "none: the sprite's own colors, unlit and unfogged"), first.Properties);
        Assert.Contains(Property("Animation", "3 frames, looping, one frame every 34.133 dt units (a tick adds " +
                                              "(dt x 15 x 128) >> 8 to the 8.8 frame); the time unit of dt is not " +
                                              "read, so the first frame is shown"), first.Properties);
        Assert.Contains(Property("Lifetime", "none: life 0 makes the effect immortal"), first.Properties);
        Assert.Contains(Property("Drawn", "yes"), first.Properties);
        Assert.Contains(Property("Source", "alpha.s line 16 (effect 1 of 3)"), first.Properties);
        Assert.Contains(Property("Element ID", "0x0500000000000000"), first.Properties);
        Assert.DoesNotContain(first.Properties, static p => p.Key == "Extra arguments");

        var second = Describe(presentation, elements, 1);
        Assert.Contains(Property("Drawn", "no: alpha_sprites.txt does not list slot 1, so the game has not loaded it " +
                                          "when the effect is created and never draws the effect (whether a slot an " +
                                          "earlier zone or the menu loaded stays loaded is not read)"), second.Properties);
        Assert.Contains(Property("Animation", "one frame"), second.Properties);
        // A blended effect the game does not draw keeps the game's words alone (catches "drawn here" on every blend).
        Assert.Contains(Property("Blend", "50% in the game (mode 1, level 128: (128 + 31) >> 6 = 2: half the " +
                                          "sprite's color code plus half the code behind it)"), second.Properties);
        var third = Describe(presentation, elements, 2);
        Assert.Contains(Property("Drawn", "no: mode 2 is neither 0 (opaque) nor 1 (blend); the game draws nothing for " +
                                          "any other mode"), third.Properties);
        Assert.Contains(Property("Blend", "mode 2 is neither 0 (opaque) nor 1 (blend); the game draws nothing for " +
                                          "any other mode"), third.Properties);
    }

    /// <summary>
    ///     A call whose first argument is Random(1, 2) and whose x and y are literals has a marker labeled by its line, never
    ///     "(sprite 0)" for an unknown slot; it is not drawn.
    /// </summary>
    [Fact]
    public async Task ALabelWithoutLiteralFrames_NamesTheLine()
    {
        using var install = EffectsInstall("Level.CreateEffect(Random(1, 2), 5, 1, 384, 640, 64, 128, 0, 256, 40);");
        var (map, _) = await AlphaMapAsync(install);

        var marker = Assert.Single(map.Document.Layers[7].Markers);
        Assert.Equal("Effect 1 (line 16)", marker.Label);
        Assert.NotEqual("Effect 1 (sprite 0)", marker.Label);
        Assert.Equal(MapMarkerStates.Disabled, marker.Flags);
    }

    /// <summary>
    ///     A call whose mode, height and life are variables: its rows give no Blend, Animation, Lifetime or height above
    ///     the floor, and the Position and Tile position rows say what the zeros are. Catches "opaque (mode 0)" and "life
    ///     0 makes the effect immortal" stated for values the script does not hold; the drawn call beside it keeps the
    ///     rows.
    /// </summary>
    [Fact]
    public async Task ACallWithUnknownValues_StatesNothingDerivedFromThem()
    {
        using var install = EffectsInstall("Level.CreateEffect(3, 5, m, 384, 640, h, 128, n, 256, 40);", DrawnCall);
        var (map, entry) = await AlphaMapAsync(install);
        var presentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var unknown = Describe(presentation, elements, 0);
        Assert.Contains(Property("Position (x, y, height)",
            "384, 640, 0 (zone units, 256 a tile: the picture's bottom center; a billboard has no 64-unit drop; a " +
            "value that is missing or not read as a decimal integer is shown as 0)"), unknown.Properties);
        Assert.Contains(Property("Tile position (x, y, height)",
            "1.5, 2.5, 0 (a value that is missing or not read as a decimal integer is shown as 0)"), unknown.Properties);
        Assert.DoesNotContain(unknown.Properties,
            static p => p.Key is "Blend" or "Animation" or "Lifetime" or "Height above the floor");
        Assert.Contains(Property("Drawn", "no: argument 3 of ten (m) is not a decimal integer literal or a sum or " +
                                          "difference of them; its value is not known"), unknown.Properties);
        var known = Describe(presentation, elements, 1);
        Assert.Contains(known.Properties, static p => p.Key == "Blend");
        Assert.Contains(known.Properties, static p => p.Key == "Lifetime");
    }

    /// <summary>
    ///     A call whose x is a variable has no place: no marker and, being the zone's only call, no layer; the geometry
    ///     row names it with its line and reason. Catches a marker at (0, -y) and a call dropped silently.
    /// </summary>
    [Fact]
    public async Task ACallWithoutAPlace_HasNoMarker_AndIsNamed()
    {
        using var install = EffectsInstall("Level.CreateEffect(3, 5, 1, px, 640, 64, 128, 0, 256, 40);");
        var (map, _) = await AlphaMapAsync(install);

        Assert.DoesNotContain(map.Document.Layers, static layer => layer.Id == ShadowkeyWorldMapBuilder.EffectsLayerId);
        var effects = await GeometryEffectsAsync(install);
        Assert.StartsWith("1 created at load by alpha.s Init (Level.CreateEffect): 0 shown as markers on the 2D map; " +
                          "1 is not drawn by the game or not read: line 16: argument 4 of ten (px) is not a decimal " +
                          "integer literal or a sum or difference of them; its value is not known; ", effects,
            StringComparison.Ordinal);
        Assert.DoesNotContain("separate instance", effects, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The geometry element names the three calls, the one drawn, and why the other two are not (catches calls counted
    ///     as drawn), the one separate 3D instance and how this view mixes it, then what the game creates only in play;
    ///     the 2D-only clause is gone (catches the effects drawn in 3D but described as not drawn).
    /// </summary>
    [Fact]
    public async Task TheGeometryElement_NamesTheEffects()
    {
        using var install = EffectsInstall(DrawnCall, UnlistedCall, ModeTwoCall);

        var effects = await GeometryEffectsAsync(install);

        Assert.StartsWith("3 created at load by alpha.s Init (Level.CreateEffect): 1 shown as markers on the 2D map; " +
                          "1 is a separate instance (click one to inspect it) in the layer 'Effects at load', each at " +
                          "its first frame; " + ShadowkeyBillboardDocuments.MixApproximation + "; 2 are not drawn by " +
                          "the game or not read: line 17: alpha_sprites.txt does not list slot 1", effects,
            StringComparison.Ordinal);
        Assert.DoesNotContain("does not draw effects yet", effects, StringComparison.Ordinal);
        Assert.Contains("; line 18: mode 2 is neither 0 (opaque) nor 1 (blend)", effects, StringComparison.Ordinal);
        Assert.EndsWith("; " + ShadowkeyWorldInspection.RuntimeBillboards, effects, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The unchanged install's alpha.s has no Init: "none: alpha.s has no Init member, ..." (catches "none read" for a
    ///     script that was read); the next test's text differs.
    /// </summary>
    [Fact]
    public async Task AZoneWithoutInit_SaysNone()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();

        var effects = await GeometryEffectsAsync(install);

        Assert.Equal("none: alpha.s has no Init member, so it runs nothing when the zone opens (the game creates " +
                     "billboards at load only in Init); " + ShadowkeyWorldInspection.RuntimeBillboards, effects);
    }

    /// <summary>An alpha.s with an empty Init: "none: alpha.s Init calls no Level.CreateEffect ..." (the two cases apart).</summary>
    [Fact]
    public async Task AZoneWithAnEmptyInit_SaysNone()
    {
        using var install = EffectsInstall();

        var effects = await GeometryEffectsAsync(install);

        Assert.Equal("none: alpha.s Init calls no Level.CreateEffect (the game creates billboards at load only " +
                     "there); " + ShadowkeyWorldInspection.RuntimeBillboards, effects);
    }

    /// <summary>
    ///     A zone without a call never asks for global.spr: the unchanged install with a three-byte global.spr builds its
    ///     map and its row says "none", and the source has not read the pack (catches the pack read for every zone). With
    ///     one call that runs, the same file is read and gives NoSpritePack with its message.
    /// </summary>
    [Fact]
    public async Task ThePackIsNotReadWithoutACall()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        install.Write("global.spr", NotAPack);
        using var called = ShadowkeyWorldTestData.CreateInstall();
        called.Write("global.spr", NotAPack);
        called.Write("alpha.s", Script(DrawnCall));
        var token = TestContext.Current.CancellationToken;

        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.False(source.SpritePackRead);
        Assert.StartsWith("none: ", ShadowkeyWorldInspection.EffectsText(map.State, drawnIn3D: false),
            StringComparison.Ordinal);

        await using var calledSource = ShadowkeyWorldSource.Open(called.Root);
        var calledCatalog = await calledSource.LoadCatalogAsync(token);
        Assert.True(calledCatalog.TryGetEntry("shadowkey/zone/alpha", out var calledEntry));
        var calledMap = await calledSource.LoadMapAsync(calledEntry, token);
        Assert.NotNull(calledMap);
        Assert.True(calledSource.SpritePackRead);
        var billboard = Assert.Single(calledMap.State.Billboards);
        Assert.Equal(ShadowkeyBillboardStatus.NoSpritePack, billboard.Status);
        Assert.StartsWith("global.spr does not read: ", billboard.Reason, StringComparison.Ordinal);
    }

    /// <summary>Family 5 round-trips; family 6 is refused and does not decode (catches the family range left at 4).</summary>
    [Fact]
    public void ElementIdentities_RoundTrip()
    {
        var element = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 3);

        Assert.True(ShadowkeyWorldLegend.TryDecode(element, out var family, out var ordinal));
        Assert.Equal((5, 3L), (family, ordinal));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyWorldLegend.Element(6, 0));
        Assert.False(ShadowkeyWorldLegend.TryDecode(6UL << 56, out _, out _));
    }

    /// <summary>The fixture install with global.spr and an alpha.s whose Init holds <paramref name="initLines" />.</summary>
    internal static ShadowkeyWorldTestData.Install EffectsInstall(params string[] initLines)
    {
        var install = ShadowkeyWorldTestData.CreateInstall();
        install.Write("global.spr", ShadowkeySpriteTestData.EffectPack());
        install.Write("alpha.s", Script(initLines));
        return install;
    }

    /// <summary>The level script: the fixture's EnterZone (lines 1 to 13), then Init (14), its body from line 16.</summary>
    private static byte[] Script(params string[] initLines)
    {
        var lines = new List<string>(EnterZoneLines) { "\tInit[ ()", "\t{" };
        lines.AddRange(initLines.Select(static line => "\t\t" + line));
        lines.Add("\t} ]");
        lines.Add("}");
        return Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n");
    }

    /// <summary>alpha's map and its entry, from a source over the install.</summary>
    private static async Task<(ShadowkeyWorldMapResult Map, WorldEntry Entry)> AlphaMapAsync(
        ShadowkeyWorldTestData.Install install)
    {
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return (map, entry);
    }

    /// <summary>The "Effects" row of alpha's geometry element.</summary>
    private static async Task<string> GeometryEffectsAsync(ShadowkeyWorldTestData.Install install)
    {
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var details = ShadowkeyWorldInspection.ScenePresentation(entry, scene)
            .DescribeElement!(ShadowkeyWorldLegend.GeometryElement);
        Assert.NotNull(details);
        return Assert.Single(details.Properties, static property => property.Key == "Effects").Value;
    }

    private static MapInspectionDetails Describe(WorldMapPresentation presentation, IWorldElementTargets elements,
        int ordinal)
    {
        Assert.True(elements.TryGetTarget(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, ordinal),
            out var target));
        return presentation.Describe!(target);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
