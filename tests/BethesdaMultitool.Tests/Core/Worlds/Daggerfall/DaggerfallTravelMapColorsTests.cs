using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     FALL.EXE's travel-map dots (<see cref="DaggerfallTravelMapColors" />), FMAP_PAL.COL as its DAC shows it
///     (<see cref="DaggerfallTravelMapPalette" />) and the world map legend built from them
///     (<see cref="DaggerfallWorldLegend.Create" />), pinned against the two tables as the map-marker investigation read them
///     from FALL.EXE 1.07 (TestOutput/owner-notes-20261021/daggerfall-markers, REPORT section 2, receipt
///     out/s08_travel_dot_colors.json) and against the synthetic FMAP_PAL.COL of <see cref="DaggerfallWorldTestData.FmapPal" />,
///     whose shown colors are worked out by hand (<see cref="DaggerfallWorldTestData.FmapPalShown" />).
/// </summary>
public sealed class DaggerfallTravelMapColorsTests
{
    /// <summary>The table at 0x188774: each type's dot, an FMAP_PAL.COL entry, for types 0 to 13.</summary>
    private static readonly byte[] DotIndices =
        [0x31, 0x33, 0x35, 0x25, 0xED, 0x60, 0x37, 0xF0, 0x23, 0x65, 0xF3, 0x27, 0xF6, 0x00];

    /// <summary>The table at 0x188782: each type's filter bit (0 dungeons, 1 homes, 2 temples, 3 towns), types 0 to 13.</summary>
    private static readonly int[] FilterBits = [3, 3, 3, 1, 0, 2, 3, 0, 1, 2, 0, 1, 0, 0];

    /// <summary>
    ///     Daggerfall Unity's indices for the same types (DaggerfallTravelMapWindow.cs, MIT, read for orientation by the
    ///     investigation's verifier, verify/v14_colors.py): the towns' and the homes' rows swapped, cities 0x21.
    /// </summary>
    private static readonly byte[] UnityIndices = [33, 35, 37, 53, 237, 96, 39, 240, 51, 101, 243, 55, 246, 0];

    /// <summary>Type values past the tables: the ships' 14 and two the 5-bit field can hold.</summary>
    private static readonly int[] PastTheTables = [14, 15, 31];

    /// <summary>The filter groups in the buttons' order.</summary>
    private static readonly DaggerfallTravelMapGroup[] ButtonOrder =
    [
        DaggerfallTravelMapGroup.Dungeons, DaggerfallTravelMapGroup.Homes, DaggerfallTravelMapGroup.Temples,
        DaggerfallTravelMapGroup.Towns
    ];

    /// <summary>The legend's category identities in order: dungeons, homes, temples and towns, then the ships.</summary>
    private static readonly string[] LegendIds =
    [
        "daggerfall.location.labyrinth", "daggerfall.location.keep", "daggerfall.location.ruin",
        "daggerfall.location.graveyard", "daggerfall.location.coven", "daggerfall.location.farm",
        "daggerfall.location.wealthy-home", "daggerfall.location.poor-home", "daggerfall.location.temple",
        "daggerfall.location.cult", "daggerfall.location.city", "daggerfall.location.hamlet",
        "daggerfall.location.village", "daggerfall.location.tavern", "daggerfall.location.ship"
    ];

    /// <summary>The legend's hidden categories under filter mask 0x0D: the three home types, then the ships.</summary>
    private static readonly string[] HiddenWithoutHomes =
    [
        "daggerfall.location.farm", "daggerfall.location.wealthy-home", "daggerfall.location.poor-home",
        "daggerfall.location.ship"
    ];

    /// <summary>The legend's labels in order, each type under its filter group.</summary>
    private static readonly string[] LegendLabels =
    [
        "Dungeons: labyrinths", "Dungeons: keeps", "Dungeons: ruins", "Dungeons: graveyards", "Dungeons: covens",
        "Homes: farms", "Homes: wealthy homes", "Homes: poor homes", "Temples: temples", "Temples: cults",
        "Towns: cities", "Towns: hamlets", "Towns: villages", "Towns: taverns", "Your ships (never drawn by the game)"
    ];

    /// <summary>The location type of each legend ordinal.</summary>
    private static readonly int[] LegendTypes = [4, 7, 10, 12, 13, 3, 8, 11, 5, 9, 0, 1, 2, 6, 14];

    /// <summary>BMT's hue of each type, by type value: the legend's colors without FMAP_PAL.COL.</summary>
    private static readonly double[] Hues = [25, 55, 85, 115, 0, 200, 145, 330, 170, 230, 300, 100, 270, 250, 185];

    /// <summary>
    ///     Types 0 to 13 take the two tables' bytes, the dot's palette entry and its filter group, and the filter mask starts
    ///     at 0x0F, every group shown; the ships' type 14 and the values past it have neither (they read past the tables),
    ///     and the Inspection text says what the game draws, why it draws nothing, or that the type is not modeled (the game
    ///     would plot the odd types past the tables and type 30).
    /// </summary>
    [Fact]
    public void Tables_AreFallExesBytes()
    {
        Assert.Equal(14, DaggerfallTravelMapColors.TableLength);
        Assert.Equal((byte)0x0F, DaggerfallTravelMapColors.InitialFilterMask);
        Assert.Equal(ButtonOrder, DaggerfallTravelMapColors.GroupOrder);
        Assert.All(ButtonOrder, static group =>
            Assert.True(DaggerfallTravelMapColors.IsShown(group, DaggerfallTravelMapColors.InitialFilterMask)));
        for (var value = 0; value < DotIndices.Length; value++)
        {
            var type = (DaggerfallLocationType)value;
            Assert.True(DaggerfallTravelMapColors.IsInTables(type));
            Assert.Equal((value, (byte?)DotIndices[value]), (value, DaggerfallTravelMapColors.PaletteIndex(type)));
            Assert.Equal((value, (int?)FilterBits[value]), (value, (int?)DaggerfallTravelMapColors.Group(type)));
        }

        foreach (var value in PastTheTables)
        {
            var type = (DaggerfallLocationType)value;
            Assert.False(DaggerfallTravelMapColors.IsInTables(type));
            Assert.Null(DaggerfallTravelMapColors.PaletteIndex(type));
            Assert.Null(DaggerfallTravelMapColors.Group(type));
        }

        Assert.Equal(
            "a dot of FMAP_PAL.COL entry 0x23 under the Homes filter (FALL.EXE's tables at 0x188774 and 0x188782)",
            DaggerfallTravelMapColors.Describe(DaggerfallLocationType.HomeWealthy));
        Assert.Equal(
            "never drawn: a ship's filter byte reads past FALL.EXE's 14-entry tables (0x32 at 0x188790), which selects mask bit 18, a bit the byte-wide filter mask never holds",
            DaggerfallTravelMapColors.Describe(DaggerfallLocationType.HomeYourShips));
        Assert.Equal(
            "not modeled: type 15 reads past FALL.EXE's 14-entry tables into the filter buttons' tables, where the game would plot the odd types and type 30 and never the other even ones; no retail location holds one",
            DaggerfallTravelMapColors.Describe((DaggerfallLocationType)15));
        Assert.Equal("Temples", DaggerfallTravelMapColors.GroupLabel(DaggerfallTravelMapGroup.Temples));
    }

    /// <summary>
    ///     FMAP_PAL.COL as the DAC shows it: every entry of the synthetic palette is its stored components shifted right by 2
    ///     and promoted, as worked out by hand, and each type's legend color is its dot's entry. Near misses: the stored 8-bit
    ///     components (the file read as an ordinary COL palette) differ on all 14 types; Daggerfall Unity's indices give 7
    ///     of the 14 types another color.
    /// </summary>
    [Fact]
    public void Legend_TakesEachDotColorAsTheDacShowsIt()
    {
        var shown = DaggerfallTravelMapPalette.Parse(DaggerfallWorldTestData.FmapPal());
        var legend = DaggerfallWorldLegend.Create(shown);

        for (var index = 0; index < 256; index++)
        {
            var (red, green, blue, alpha) = shown.GetEntry(index);
            Assert.Equal((index, DaggerfallWorldTestData.FmapPalShown(index)), (index, (red, green, blue)));
            Assert.Equal(byte.MaxValue, alpha);
        }

        var unity = 0;
        for (var value = 0; value < DotIndices.Length; value++)
        {
            var color = legend.Categories[DaggerfallWorldLegend.Category((DaggerfallLocationType)value)].Color;
            Assert.Equal((value, Swatch(DaggerfallWorldTestData.FmapPalShown(DotIndices[value]))), (value, color));
            Assert.NotEqual(Swatch(DaggerfallWorldTestData.FmapPalStored(DotIndices[value])), color);
            unity += Swatch(DaggerfallWorldTestData.FmapPalShown(UnityIndices[value])) == color ? 0 : 1;
        }

        Assert.Equal(7, unity);
    }

    /// <summary>
    ///     The legend holds the travel map's four filter groups in the buttons' order, dungeons, homes, temples and towns,
    ///     each type labeled with its group and shown by default, as the game starts with every filter on (near miss: the
    ///     former type-order legend, which hid the three home types); then the ships, which the game never draws, hidden. A
    ///     type's category is its ordinal in that order (near miss: its own value, 8 for wealthy homes, not 6); a value past
    ///     the ships has none.
    /// </summary>
    [Fact]
    public void Legend_GroupsTheTypesInFilterOrder_EveryGroupShown()
    {
        var legend = DaggerfallWorldLegend.Create(null);

        Assert.Equal(LegendIds, legend.Categories.Select(static category => category.Id));
        Assert.Equal(LegendLabels, legend.Categories.Select(static category => category.Label));
        Assert.All(legend.Categories.Take(14), static category => Assert.True(category.VisibleByDefault, category.Id));
        Assert.False(legend.Categories[14].VisibleByDefault);
        for (var ordinal = 0; ordinal < LegendTypes.Length; ordinal++)
        {
            Assert.Equal((ordinal, ordinal),
                (ordinal, DaggerfallWorldLegend.Category((DaggerfallLocationType)LegendTypes[ordinal])));
        }

        Assert.Equal(6, DaggerfallWorldLegend.Category(DaggerfallLocationType.HomeWealthy));
        Assert.Equal(-1, DaggerfallWorldLegend.Category((DaggerfallLocationType)15));
    }

    /// <summary>
    ///     A group is shown by default exactly when the filter mask holds its bit, the plotter's own test: mask 0x0D, the
    ///     homes' bit 1 cleared, hides the three home categories and nothing else (the ships stay hidden). Near miss: a
    ///     legend that ignores the mask shows them, as the initial mask's legend does.
    /// </summary>
    [Fact]
    public void Legend_ShowsTheGroupsTheFilterMaskHolds()
    {
        var masked = DaggerfallWorldLegend.Create(null, 0x0D);
        var initial = DaggerfallWorldLegend.Create(null);

        Assert.False(DaggerfallTravelMapColors.IsShown(DaggerfallTravelMapGroup.Homes, 0x0D));
        Assert.True(DaggerfallTravelMapColors.IsShown(DaggerfallTravelMapGroup.Dungeons, 0x0D));
        Assert.Equal(HiddenWithoutHomes,
            masked.Categories.Where(static category => !category.VisibleByDefault).Select(static category => category.Id));
        Assert.Equal("daggerfall.location.ship",
            Assert.Single(initial.Categories, static category => !category.VisibleByDefault).Id);
    }

    /// <summary>
    ///     Without FMAP_PAL.COL every type keeps BMT's hue, and the grouping and the visibility are the same; with it the
    ///     ships, which have no dot, still keep theirs.
    /// </summary>
    [Fact]
    public void Legend_WithoutFmapPal_KeepsBmtsHues()
    {
        var plain = DaggerfallWorldLegend.Create(null);
        var shown = DaggerfallWorldLegend.Create(DaggerfallTravelMapPalette.Parse(DaggerfallWorldTestData.FmapPal()));

        for (var value = 0; value < Hues.Length; value++)
        {
            var ordinal = DaggerfallWorldLegend.Category((DaggerfallLocationType)value);
            Assert.Equal((value, DaggerfallWorldLegend.Swatch(Hues[value])), (value, plain.Categories[ordinal].Color));
        }

        Assert.Equal(DaggerfallWorldLegend.Swatch(185), shown.Categories[14].Color);
        Assert.Equal(plain.Categories.Select(static category => category.Id),
            shown.Categories.Select(static category => category.Id));
        Assert.Equal(plain.Categories.Select(static category => category.VisibleByDefault),
            shown.Categories.Select(static category => category.VisibleByDefault));
    }

    /// <summary>A file that is not a COL palette is refused: one byte short, or a header whose magic is not 0xB123.</summary>
    [Fact]
    public void TravelMapPalette_RefusesAFileThatIsNotAColPalette()
    {
        var file = DaggerfallWorldTestData.FmapPal();
        Assert.Throws<InvalidDataException>(() => DaggerfallTravelMapPalette.Parse(file.AsSpan(0, 775)));
        file[4] = 0;
        Assert.Throws<InvalidDataException>(() => DaggerfallTravelMapPalette.Parse(file));
    }

    private static Vector4 Swatch((byte R, byte G, byte B) color)
    {
        return new Vector4(color.R / 255f, color.G / 255f, color.B / 255f, 1f);
    }
}
