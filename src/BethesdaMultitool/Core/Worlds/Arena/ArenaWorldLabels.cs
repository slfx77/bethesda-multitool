using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The Arena world catalog's wording for what a row would otherwise show as bare numbers: a province's random
///     dungeon by its place among the province's fourteen, and an entry's levels counted as levels, from the
///     application's resources (<see cref="ApplicationStrings" />, the catalog of the GUI's Resources.resw).
/// </summary>
/// <remarks>
///     A province's CITYDATA locations 34 to 47 are its fourteen random dungeons, which the game names only during
///     play (<see cref="ArenaCityDataFile.KindOfSlot" />), so a row names location 34 "Random dungeon 1 of 14". An
///     entry with several levels names their count in its label ("Random dungeon 1 of 14, 2 levels"), in place of
///     the world catalog's content count, whose caption is a bare number after a comma.
/// </remarks>
internal static class ArenaWorldLabels
{
    /// <summary>The first CITYDATA location of a province's random dungeons.</summary>
    public const int FirstRandomDungeonSlot = 34;

    /// <summary>A province's random dungeons: locations 34 to 47.</summary>
    public const int RandomDungeonsPerProvince = ArenaCityDataFile.LocationsPerProvince - FirstRandomDungeonSlot;

    /// <summary>A random dungeon's label: "Random dungeon 1 of 14" for location 34.</summary>
    /// <param name="slot">The CITYDATA location, 34 to 47.</param>
    /// <returns>The label.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The location holds no random dungeon.</exception>
    public static string RandomDungeon(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slot, FirstRandomDungeonSlot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, ArenaCityDataFile.LocationsPerProvince);
        return Text().Format("ClassicMapArena_RandomDungeon", slot - FirstRandomDungeonSlot + 1,
            RandomDungeonsPerProvince);
    }

    /// <summary>An entry's label with its levels counted when it has several: "Fang Lair, 3 levels".</summary>
    /// <param name="label">The entry's own label.</param>
    /// <param name="levels">The entry's level count.</param>
    /// <returns>The label, with its level count when there are two or more levels.</returns>
    /// <exception cref="ArgumentNullException">The label is null.</exception>
    public static string WithLevels(string label, int levels)
    {
        ArgumentNullException.ThrowIfNull(label);
        return levels > 1 ? Text().Format("ClassicMapArena_EntryLevels", label, levels) : label;
    }

    /// <summary>The application's display strings in the current UI culture, with English fallback.</summary>
    /// <returns>The catalog.</returns>
    private static IStringCatalog Text()
    {
        return ApplicationStrings.Create(CultureInfo.CurrentUICulture);
    }
}
