using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker categories of the Daggerfall world map, one per MAPTABLE location type, and the element identities its
///     location markers carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in the type's own order (the legend ordinal is the type's value, bits 25 to 29 of the MAPTABLE entry,
///         <see cref="DaggerfallLocationType" />): cities, hamlets, villages, farms, labyrinths, temples, taverns, keeps,
///         wealthy homes, cults, ruins, poor homes, graveyards, covens and the player's ships. The three home types (4,398
///         retail locations) are off by default; the rest are on. Swatches follow the World tab's category palette: OKLCH
///         lightness 0.72 and chroma 0.22 on spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identity (<see cref="MapMarker.Id" />): the location's <c>DLOC</c> FormID, domain 0x11 with the region in
///         bits 16 to 23 and the MAPNAMES index below (<see cref="DaggerfallRecordSource.LocationIndex" />), the record
///         Explore's records list shows for the same location.
///     </para>
/// </remarks>
internal static class DaggerfallWorldLegend
{
    /// <summary>The legend: one category per location type.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("daggerfall.location.city", "Cities", Swatch(25)),
        new MapCategory("daggerfall.location.hamlet", "Hamlets", Swatch(55)),
        new MapCategory("daggerfall.location.village", "Villages", Swatch(85)),
        new MapCategory("daggerfall.location.farm", "Farms", Swatch(115), visibleByDefault: false),
        new MapCategory("daggerfall.location.labyrinth", "Labyrinths", Swatch(0)),
        new MapCategory("daggerfall.location.temple", "Temples", Swatch(200)),
        new MapCategory("daggerfall.location.tavern", "Taverns", Swatch(145)),
        new MapCategory("daggerfall.location.keep", "Keeps", Swatch(330)),
        new MapCategory("daggerfall.location.wealthy-home", "Wealthy homes", Swatch(170), visibleByDefault: false),
        new MapCategory("daggerfall.location.cult", "Cults", Swatch(230)),
        new MapCategory("daggerfall.location.ruin", "Ruins", Swatch(300)),
        new MapCategory("daggerfall.location.poor-home", "Poor homes", Swatch(100), visibleByDefault: false),
        new MapCategory("daggerfall.location.graveyard", "Graveyards", Swatch(270)),
        new MapCategory("daggerfall.location.coven", "Covens", Swatch(250)),
        new MapCategory("daggerfall.location.ship", "Your ships", Swatch(185))
    ]);

    /// <summary>The legend ordinal of a location type, or -1 for a value the legend does not name.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The ordinal.</returns>
    public static int Category(DaggerfallLocationType type)
    {
        var value = (int)type;
        return value < Legend.Categories.Count ? value : -1;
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
}
