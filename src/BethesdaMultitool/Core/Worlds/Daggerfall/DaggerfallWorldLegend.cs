using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker categories of the Daggerfall world map, one per MAPTABLE location type, and the element identities its
///     location markers carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories follow FALL.EXE's travel map (<see cref="DaggerfallTravelMapColors" />): its four filter groups in the
///         filter buttons' order, dungeons, homes, temples and towns, each group's types in type order (bits 25 to 29 of the
///         MAPTABLE entry, <see cref="DaggerfallLocationType" />), each labeled with its group: labyrinths, keeps, ruins,
///         graveyards and covens; farms, wealthy homes and poor homes; temples and cults; cities, hamlets, villages and
///         taverns. A group is shown by default when the travel map's filter mask holds its bit
///         (<see cref="DaggerfallTravelMapColors.IsShown" />), and the mask's initial value
///         (<see cref="DaggerfallTravelMapColors.InitialFilterMask" />) holds all four, as the game starts with every filter
///         on. Last come the player's ships, which the game never draws: a category of BMT's own, hidden by default.
///     </para>
///     <para>
///         Colors: a type's dot color as the travel map shows FMAP_PAL.COL (<see cref="DaggerfallTravelMapPalette.Parse" />);
///         without a readable FMAP_PAL.COL, and for the ships, BMT's own hue at the World tab's category lightness and
///         chroma (OKLCH lightness 0.72 and chroma 0.22, <see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identity (<see cref="MapMarker.Id" />): the location's <c>DLOC</c> FormID, domain 0x11 with the region in
///         bits 16 to 23 and the MAPNAMES index below (<see cref="DaggerfallRecordSource.LocationIndex" />), the record
///         Explore's records list shows for the same location.
///     </para>
/// </remarks>
internal static class DaggerfallWorldLegend
{
    /// <summary>The ships' category label: the game draws no ship's dot.</summary>
    public const string ShipsLabel = "Your ships (never drawn by the game)";

    /// <summary>The location types in legend order (see the type remarks), derived from the filter table.</summary>
    private static readonly DaggerfallLocationType[] Order = LegendOrder();

    /// <summary>
    ///     The legend (see the type remarks): one category per location type, in the travel map's colors when FMAP_PAL.COL
    ///     was read, else in BMT's hues, a group's categories shown by default when the filter mask holds its bit.
    /// </summary>
    /// <param name="travelPalette">FMAP_PAL.COL as the travel map shows it (<see cref="DaggerfallTravelMapPalette.Parse" />), or null.</param>
    /// <param name="filterMask">The travel map's filter mask: its initial value unless given.</param>
    /// <returns>The legend.</returns>
    public static MapLegend Create(Palette? travelPalette,
        byte filterMask = DaggerfallTravelMapColors.InitialFilterMask)
    {
        var categories = new MapCategory[Order.Length];
        for (var ordinal = 0; ordinal < Order.Length; ordinal++)
        {
            var type = Order[ordinal];
            var (id, members, hue) = Entry(type);
            var color = travelPalette is not null && DaggerfallTravelMapColors.PaletteIndex(type) is { } index
                ? PaletteSwatch(travelPalette, index)
                : Swatch(hue);
            categories[ordinal] = DaggerfallTravelMapColors.Group(type) is { } group
                ? new MapCategory(id, DaggerfallTravelMapColors.GroupLabel(group) + ": " + members, color,
                    visibleByDefault: DaggerfallTravelMapColors.IsShown(group, filterMask))
                : new MapCategory(id, ShipsLabel, color, visibleByDefault: false);
        }

        return new MapLegend(categories);
    }

    /// <summary>The legend ordinal of a location type (see the type remarks), or -1 for a value the legend does not name.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The ordinal.</returns>
    public static int Category(DaggerfallLocationType type)
    {
        return Array.IndexOf(Order, type);
    }

    /// <summary>A location type's display name: City, Hamlet, Village, Farm, and so on.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string TypeLabel(DaggerfallLocationType type)
    {
        return type switch
        {
            DaggerfallLocationType.TownCity => "City",
            DaggerfallLocationType.TownHamlet => "Hamlet",
            DaggerfallLocationType.TownVillage => "Village",
            DaggerfallLocationType.HomeFarms => "Farm",
            DaggerfallLocationType.DungeonLabyrinth => "Labyrinth",
            DaggerfallLocationType.ReligionTemple => "Temple",
            DaggerfallLocationType.Tavern => "Tavern",
            DaggerfallLocationType.DungeonKeep => "Keep",
            DaggerfallLocationType.HomeWealthy => "Wealthy home",
            DaggerfallLocationType.ReligionCult => "Cult",
            DaggerfallLocationType.DungeonRuin => "Ruin",
            DaggerfallLocationType.HomePoor => "Poor home",
            DaggerfallLocationType.Graveyard => "Graveyard",
            DaggerfallLocationType.Coven => "Coven",
            DaggerfallLocationType.HomeYourShips => "Your ship",
            _ => string.Create(CultureInfo.InvariantCulture, $"Location type {(int)type}")
        };
    }

    /// <summary>A dungeon type's display name, the type's name in words (<c>HumanStronghold</c> is "Human stronghold").</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string DungeonTypeLabel(DaggerfallDungeonType type)
    {
        return Enum.IsDefined(type)
            ? Words(type.ToString())
            : string.Create(CultureInfo.InvariantCulture, $"Dungeon type {(int)type}");
    }

    /// <summary>A location's element identity: its DLOC FormID (see the type remarks).</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's MAPNAMES index.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int region, int index)
    {
        return FormId(region, index);
    }

    /// <summary>A location's DLOC FormID.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's MAPNAMES index.</param>
    /// <returns>The FormID.</returns>
    public static uint FormId(int region, int index)
    {
        return ClassicFormIdScheme.Compose(DaggerfallRecordSource.LocationDomain,
            DaggerfallRecordSource.LocationIndex(region, index));
    }

    /// <summary>A region's DREG FormID (domain 0x10, the region index plus one).</summary>
    /// <param name="region">The region index.</param>
    /// <returns>The FormID.</returns>
    public static uint RegionFormId(int region)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(region);
        return ClassicFormIdScheme.Compose(DaggerfallRecordSource.RegionDomain, (uint)region + 1);
    }

    /// <summary>The region and location an identity names, or false for one no location marker carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <returns>True for a DLOC FormID.</returns>
    public static bool TryDecode(ulong elementId, out int region, out int index)
    {
        region = -1;
        index = -1;
        if (elementId > uint.MaxValue ||
            ClassicFormIdScheme.DomainOf((uint)elementId) != DaggerfallRecordSource.LocationDomain)
        {
            return false;
        }

        var stable = ClassicFormIdScheme.IndexOf((uint)elementId);
        region = (int)(stable >> 16);
        index = (int)(stable & 0xFFFF);
        return true;
    }

    /// <summary>A FormID as the records list prints it.</summary>
    /// <param name="formId">The FormID.</param>
    /// <returns><c>0x</c> and eight hexadecimal digits.</returns>
    public static string Hex(uint formId)
    {
        return "0x" + formId.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>A PascalCase name in words, the first capitalized and the rest lower case.</summary>
    private static string Words(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c))
            {
                builder.Append(' ').Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    internal static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }

    /// <summary>A straight-alpha swatch of a palette entry, opaque.</summary>
    internal static Vector4 PaletteSwatch(Palette palette, byte index)
    {
        var (red, green, blue, _) = palette.GetEntry(index);
        return new Vector4(red / 255f, green / 255f, blue / 255f, 1f);
    }

    /// <summary>The filter groups in the buttons' order, each group's types in type order, then the ships.</summary>
    private static DaggerfallLocationType[] LegendOrder()
    {
        var order = new List<DaggerfallLocationType>(DaggerfallTravelMapColors.TableLength + 1);
        foreach (var group in DaggerfallTravelMapColors.GroupOrder)
        {
            for (var value = 0; value < DaggerfallTravelMapColors.TableLength; value++)
            {
                var type = (DaggerfallLocationType)value;
                if (DaggerfallTravelMapColors.Group(type) == group)
                {
                    order.Add(type);
                }
            }
        }

        order.Add(DaggerfallLocationType.HomeYourShips);
        return [.. order];
    }

    /// <summary>A location type's category identity, the words its label names it by, and its BMT hue.</summary>
    private static (string Id, string Members, double Hue) Entry(DaggerfallLocationType type)
    {
        return type switch
        {
            DaggerfallLocationType.TownCity => ("daggerfall.location.city", "cities", 25),
            DaggerfallLocationType.TownHamlet => ("daggerfall.location.hamlet", "hamlets", 55),
            DaggerfallLocationType.TownVillage => ("daggerfall.location.village", "villages", 85),
            DaggerfallLocationType.HomeFarms => ("daggerfall.location.farm", "farms", 115),
            DaggerfallLocationType.DungeonLabyrinth => ("daggerfall.location.labyrinth", "labyrinths", 0),
            DaggerfallLocationType.ReligionTemple => ("daggerfall.location.temple", "temples", 200),
            DaggerfallLocationType.Tavern => ("daggerfall.location.tavern", "taverns", 145),
            DaggerfallLocationType.DungeonKeep => ("daggerfall.location.keep", "keeps", 330),
            DaggerfallLocationType.HomeWealthy => ("daggerfall.location.wealthy-home", "wealthy homes", 170),
            DaggerfallLocationType.ReligionCult => ("daggerfall.location.cult", "cults", 230),
            DaggerfallLocationType.DungeonRuin => ("daggerfall.location.ruin", "ruins", 300),
            DaggerfallLocationType.HomePoor => ("daggerfall.location.poor-home", "poor homes", 100),
            DaggerfallLocationType.Graveyard => ("daggerfall.location.graveyard", "graveyards", 270),
            DaggerfallLocationType.Coven => ("daggerfall.location.coven", "covens", 250),
            _ => ("daggerfall.location.ship", "your ships", 185)
        };
    }
}
