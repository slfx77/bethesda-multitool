using BethesdaMultitool.Core.Worlds.Fallout;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     A placed critter or item that "Floor and objects" draws but covers keeps its dot in the always-visible objects
///     layer (<see cref="FalloutWorldMarkers.PictureShows" />). The map is COVER.MAP (version 19, elevation 0 only),
///     written into the synthetic Fallout 1 install (<see cref="FalloutWorldTestData" />) with art of its own:
///     <c>CRITTERS.LST</c> "pole" (<c>poleaa.frm</c>, 1 x 40 of index 10, red), <c>ITEMS.LST</c> "box.frm" (1 x 40,
///     red), <c>WALLS.LST</c> wall42, wall43 and wall60 (80 wide, 42, 43 and 60 tall, index 20, green) and empty (4 x 4,
///     every pixel index 0, transparent), and the install's own rock (4 x 4, index 30, blue). No floor tile, so the
///     picture shows only the objects.
/// </summary>
/// <remarks>
///     <para>
///         Each scene is a hex row: an object on column 21 and a wall on column 22. The wall's hex comes later, so it is
///         drawn after the object, and its anchor is 16 pixels left of and 12 below the object's. The anchors are worked
///         out by hand from <c>tile_coord</c> plus (16, 8), as <c>FalloutMapLevel2DSource</c>'s remarks state the frame. A
///         1 x 40 sprite stands on its anchor, rows anchor - 39 to anchor. An 80 x H wall covers the rows from its own
///         anchor - H + 1 down, so it covers H - 12 of the object's rows and the top 52 - H show.
///     </para>
///     <list type="bullet">
///         <item>Row 40: critter 0 on hex 8021, anchor (4928, -580), behind wall60 1: 0 of 40 show. Critter 2 on hex 8023,
///         anchor (4880, -568), stands in front of the same wall (drawn after it, overlapping it): 40 of 40.</item>
///         <item>Row 50: critter 3 on hex 10021, anchor (5088, -460), behind wall42 4: 10 of 40, exactly a quarter.</item>
///         <item>Row 60: critter 5 on hex 12021, anchor (5248, -340), behind wall43 6: 9 of 40, one row less.</item>
///         <item>Row 70: item 7 (the ammo box) on hex 14021, anchor (5408, -220), behind wall60 8: 0 of 40.</item>
///         <item>Row 80: scenery 9 (the rock) on hex 16021, anchor (5568, -100), 4 x 4, behind wall60 10: 0 of 16.</item>
///         <item>Row 90: wall 11 on hex 18021, anchor (5728, 20), the empty frame: drawn, nothing covers it, no opaque
///         pixel (as the maps' invisible blockers are).</item>
///     </list>
///     <para>
///         Rows lie 160 pixels apart across, more than a wall's width, so no scene overlaps another. The picture's own
///         pixels are counted in every test. They come from the blit, not from the measure, so the expected cover is
///         checked against what the picture shows.
///     </para>
/// </remarks>
public sealed class FalloutMapCoveredDotsTests
{
    private const int PoleHeight = 40;

    private const int BehindCritter = 0;
    private const int FrontCritter = 2;
    private const int QuarterCritter = 3;
    private const int BelowQuarterCritter = 5;
    private const int CoveredItem = 7;
    private const int CoveredRock = 9;
    private const int EmptyWall = 11;

    private const uint Wall42 = 0x03000000;
    private const uint Wall43 = 0x03000001;
    private const uint Wall60 = 0x03000002;
    private const uint WallEmpty = 0x03000003;

    private static readonly (int R, int G, int B, int A) Red = (255, 0, 0, 255);
    private static readonly (int R, int G, int B, int A) Blue = (0, 0, 255, 255);
    private static readonly (int R, int G, int B, int A) Nothing = (0, 0, 0, 0);

    private static readonly MapPoint BehindAnchor = new(4928, -580);
    private static readonly MapPoint FrontAnchor = new(4880, -568);
    private static readonly MapPoint QuarterAnchor = new(5088, -460);
    private static readonly MapPoint BelowQuarterAnchor = new(5248, -340);
    private static readonly MapPoint ItemAnchor = new(5408, -220);
    private static readonly MapPoint RockAnchor = new(5568, -100);
    private static readonly MapPoint EmptyWallAnchor = new(5728, 20);

    /// <summary>
    ///     The regression: critter 0, drawn and then wholly covered by the wall after it (the picture shows none of its
    ///     red), keeps its dot in the always-visible objects layer, and Shared's draw plan draws that dot while "Floor and
    ///     objects" shows. Critter 2, in front of the same wall (all 40 of its pixels show), keeps its dot in the drawn
    ///     layer, which that picture supersedes, so no dot is drawn for it. Fails on the base: every drawn critter's dot was
    ///     superseded, critter 0's too. Near misses: keeping every critter's dot (critter 2 would get one), and counting
    ///     objects drawn BEFORE as cover (critter 2 overlaps the wall drawn before it and would get a dot, while critter 0
    ///     would lose its own).
    /// </summary>
    [Fact]
    public async Task ACritterBehindAWall_KeepsItsDot_OneInFrontOfTheWallDoesNot()
    {
        var document = await LoadCoverAsync();
        var objects = Layer(document, FalloutWorldMapBuilder.ObjectsLayerId);
        var drawn = Layer(document, FalloutWorldMapBuilder.DrawnObjectsLayerId);
        var shown = Shown(document);

        Assert.Equal(0, PictureColumn(document, BehindAnchor, Red));
        Assert.Equal(PoleHeight, PictureColumn(document, FrontAnchor, Red));
        var behind = Assert.Single(objects.Markers, static marker => marker.Id == Element(BehindCritter));
        var inFront = Assert.Single(drawn.Markers, static marker => marker.Id == Element(FrontCritter));
        Assert.Equal((FalloutWorldLegend.Critter, BehindAnchor), (behind.CategoryIndex, behind.Position));
        Assert.Equal((FalloutWorldLegend.Critter, FrontAnchor), (inFront.CategoryIndex, inFront.Position));
        Assert.DoesNotContain(drawn.Markers, static marker => marker.Id == Element(BehindCritter));
        Assert.Contains(FalloutWorldMapBuilder.ObjectsPictureLayerId, shown);
        Assert.True(IsDrawn(document, behind, shown));
        Assert.False(IsDrawn(document, inFront, shown));
    }

    /// <summary>
    ///     The threshold, a quarter of the opaque pixels, inclusive (<see cref="FalloutWorldMarkers.LeastVisibleShare" />):
    ///     the picture shows exactly 10 of critter 3's 40 red pixels and 9 of critter 5's. Critter 3's sprite stands in for
    ///     its dot (drawn layer), and critter 5 keeps its dot. Fails on the base (critter 5 in the drawn layer). Near
    ///     misses: a 10 % threshold (critter 5 would lose its dot), 50 % (critter 3 would keep one), "more than a quarter"
    ///     (critter 3 would keep one), and a measure one row off.
    /// </summary>
    [Fact]
    public async Task AQuarterShowing_HidesTheDot_OneRowLessKeepsIt()
    {
        var document = await LoadCoverAsync();

        Assert.Equal(10, PictureColumn(document, QuarterAnchor, Red));
        Assert.Equal(9, PictureColumn(document, BelowQuarterAnchor, Red));
        Assert.Contains(Element(QuarterCritter), Ids(document, FalloutWorldMapBuilder.DrawnObjectsLayerId));
        Assert.Contains(Element(BelowQuarterCritter), Ids(document, FalloutWorldMapBuilder.ObjectsLayerId));
        Assert.DoesNotContain(Element(BelowQuarterCritter), Ids(document, FalloutWorldMapBuilder.DrawnObjectsLayerId));
    }

    /// <summary>
    ///     The families: the ammo box, an item drawn and wholly covered (no red in its column), keeps its dot as a critter
    ///     does. The rock, scenery drawn and wholly covered (no blue in its box), does not, and neither does any covered
    ///     wall, the empty wall 11 included (see the next test). The objects layer holds exactly critter 0, critter 5 and
    ///     the item; the drawn layer holds every other object. Fails on the base (the objects layer was empty). Near
    ///     misses: the rule for critters only (the item would lose its dot), and for every family (the rock and wall 11
    ///     would keep one).
    /// </summary>
    [Fact]
    public async Task ACoveredItemKeepsItsDot_CoveredSceneryAndWallsDoNot()
    {
        var document = await LoadCoverAsync();

        Assert.Equal(0, PictureColumn(document, ItemAnchor, Red));
        Assert.Equal(0, PictureBox(document, (int)RockAnchor.X - 2, (int)RockAnchor.Y - 3, 4, 4, Blue));
        Assert.Equal(new[] { BehindCritter, BelowQuarterCritter, CoveredItem }.Select(Element),
            Ids(document, FalloutWorldMapBuilder.ObjectsLayerId));
        Assert.Equal(new[] { 1, FrontCritter, QuarterCritter, 4, 6, 8, CoveredRock, 10, EmptyWall }.Select(Element),
            Ids(document, FalloutWorldMapBuilder.DrawnObjectsLayerId));
    }

    /// <summary>
    ///     A wall with an empty frame gets no dot, as before this rule: wall 11's frame resolves, so the picture draws it,
    ///     but every pixel is transparent and the picture shows nothing in its box. Such frames are the maps' invisible
    ///     blockers (on the Fallout 1 CD, misc 39,049, scenery 14,793 and walls 12,962), so the share rule leaves walls,
    ///     scenery and misc in the drawn layer whatever their pixels. A control: it holds on the base by design. Near miss:
    ///     the empty-frame case extended to every family (build 56: 66,998 dots on the Fallout 1 CD), which would put
    ///     wall 11 in the objects layer.
    /// </summary>
    [Fact]
    public async Task AWallWithAnEmptyFrame_GetsNoDot_AsBefore()
    {
        var document = await LoadCoverAsync();
        var drawn = Layer(document, FalloutWorldMapBuilder.DrawnObjectsLayerId);

        Assert.Equal(16, PictureBox(document, (int)EmptyWallAnchor.X - 2, (int)EmptyWallAnchor.Y - 3, 4, 4, Nothing));
        var wall = Assert.Single(drawn.Markers, static marker => marker.Id == Element(EmptyWall));
        Assert.Equal((FalloutWorldLegend.Wall, EmptyWallAnchor), (wall.CategoryIndex, wall.Position));
        Assert.DoesNotContain(Element(EmptyWall), Ids(document, FalloutWorldMapBuilder.ObjectsLayerId));
    }

    /// <summary>COVER.MAP's elevation 0 as the host loads it (see the type remarks).</summary>
    private static async Task<MapDocument> LoadCoverAsync()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        WriteCover(install);
        await using var source = FalloutWorldDocumentSource.OpenFallout1(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("fallout/map/cover", out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        return presentation.Document;
    }

    /// <summary>Writes COVER.MAP and its art into the install (see the type remarks).</summary>
    private static void WriteCover(FalloutWorldTestData.Install install)
    {
        const string data = "DATA/";
        install.WriteText(data + "ART/CRITTERS/CRITTERS.LST", "pole\r\n");
        install.Write(data + "ART/CRITTERS/poleaa.frm",
            FalloutWorldTestData.Sprite(1, PoleHeight, FalloutWorldTestData.FloorIndex));
        install.WriteText(data + "ART/ITEMS/ITEMS.LST", "box.frm\r\n");
        install.Write(data + "ART/ITEMS/box.frm",
            FalloutWorldTestData.Sprite(1, PoleHeight, FalloutWorldTestData.FloorIndex));
        install.WriteText(data + "ART/WALLS/WALLS.LST", "wall42.frm\r\nwall43.frm\r\nwall60.frm\r\nempty.frm\r\n");
        install.Write(data + "ART/WALLS/wall42.frm", FalloutWorldTestData.Sprite(80, 42, FalloutWorldTestData.RoofIndex));
        install.Write(data + "ART/WALLS/wall43.frm", FalloutWorldTestData.Sprite(80, 43, FalloutWorldTestData.RoofIndex));
        install.Write(data + "ART/WALLS/wall60.frm", FalloutWorldTestData.Sprite(80, 60, FalloutWorldTestData.RoofIndex));
        install.Write(data + "ART/WALLS/empty.frm", FalloutWorldTestData.Sprite(4, 4, 0));

        var map = new FalloutWorldTestData.MapBuilder(19, "COVER.MAP", 0xC, Hex(40, 25), 0, 0);
        map.Objects(0,
            Critter(Hex(40, 21)), Wall(Hex(40, 22), Wall60), Critter(Hex(40, 23)),
            Critter(Hex(50, 21)), Wall(Hex(50, 22), Wall42),
            Critter(Hex(60, 21)), Wall(Hex(60, 22), Wall43),
            FalloutWorldTestData.Placed(Hex(70, 21), 0x00000000, 0x00000001, 0, extra: new byte[8]),
            Wall(Hex(70, 22), Wall60),
            FalloutWorldTestData.Placed(Hex(80, 21), 0x02000000, 0x02000001, 0, extra: new byte[4]),
            Wall(Hex(80, 22), Wall60),
            Wall(Hex(90, 21), WallEmpty));
        install.Write(data + "MAPS/COVER.MAP", map.Build(true));
    }

    private static int Hex(int row, int column)
    {
        return row * 200 + column;
    }

    /// <summary>The rat prototype on the "pole" art, rotation 0.</summary>
    private static byte[] Critter(int hex)
    {
        return FalloutWorldTestData.Placed(hex, 0x01000000, 0x01000001, 0, extra: new byte[44]);
    }

    private static byte[] Wall(int hex, uint frameId)
    {
        return FalloutWorldTestData.Placed(hex, frameId, 0x03000001, 0, extra: new byte[4]);
    }

    private static ulong Element(int ordinal)
    {
        return FalloutWorldLegend.ObjectElement(0, ordinal);
    }

    private static List<ulong> Ids(MapDocument document, string layerId)
    {
        return Layer(document, layerId).Markers.Select(static marker => marker.Id).ToList();
    }

    /// <summary>How many of a 1 x 40 sprite's rows show a color in "Floor and objects": its column above its anchor.</summary>
    private static int PictureColumn(MapDocument document, MapPoint anchor, (int R, int G, int B, int A) color)
    {
        return PictureBox(document, (int)anchor.X, (int)anchor.Y - PoleHeight + 1, 1, PoleHeight, color);
    }

    /// <summary>How many pixels of a frame-space box show a color in "Floor and objects", drawn at full size.</summary>
    private static int PictureBox(MapDocument document, int left, int top, int width, int height,
        (int R, int G, int B, int A) color)
    {
        var raster = Assert.Single(Layer(document, FalloutWorldMapBuilder.ObjectsPictureLayerId).Rasters);
        Assert.Equal(raster.Bounds.Width, raster.Image.Width);
        Assert.Equal(raster.Bounds.Height, raster.Image.Height);
        var pixels = raster.Image.Pixels.Span;
        var count = 0;
        for (var y = top; y < top + height; y++)
        {
            for (var x = left; x < left + width; x++)
            {
                var at = ((y - (int)raster.Bounds.Y) * raster.Image.Width + (x - (int)raster.Bounds.X)) * 4;
                if ((pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) == color)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>The layers the map opens with: those visible by default.</summary>
    private static HashSet<string> Shown(MapDocument document)
    {
        return document.Layers.Where(static layer => layer.Visible).Select(static layer => layer.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Whether Shared's draw plan draws a marker in a view centered on it, every category shown.</summary>
    private static bool IsDrawn(MapDocument document, MapMarker marker, IReadOnlySet<string> visible)
    {
        var items = new List<MapMarkerDrawItem>();
        MapMarkerDrawPlan.Build(document, new MapViewportState(marker.Position, 1, 2000, 2000), visible, null, true,
            items, TestContext.Current.CancellationToken);
        return items.Exists(item => item.Marker.Id == marker.Id);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return Assert.Single(document.Layers, layer => layer.Id == id);
    }
}
