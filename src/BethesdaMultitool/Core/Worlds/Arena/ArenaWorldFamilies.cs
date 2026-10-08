namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>One group of the Arena world catalog.</summary>
/// <param name="Id">The group identity.</param>
/// <param name="Label">The display label.</param>
/// <param name="ParentId">The parent group, or null for a root group.</param>
internal sealed record ArenaWorldGroupDefinition(string Id, string Label, string? ParentId);

/// <summary>
///     The map-file groups of the Arena world catalog, by file family (design section 3, measured by the census of
///     2026-10-07: 550 MIF and 70 RMD): the start map, the 16 numeric main-quest dungeons, RANDOM1, the palaces, the
///     interiors by prefix, the city skeletons, the city blocks by prefix, and the wilderness (WILD.MIF and the RMD chunks).
/// </summary>
/// <remarks>
///     A map's family is the run of ASCII letters its stem opens with (<c>BSBD10A</c> is <c>BSBD</c>, <c>CITYW1</c> is
///     <c>CITYW</c>); an all-digit stem is a main-quest dungeon. A prefix no family names lands in "Other" (retail: BLANK),
///     so a map is never dropped. Labels name only what the prefix spells; <c>BS</c> keeps its bare prefix.
/// </remarks>
internal static class ArenaWorldFamilies
{
    /// <summary>The start map.</summary>
    public const string StartGroup = ArenaWorldIds.MapsGroup + ".start";

    /// <summary>The numeric main-quest dungeons.</summary>
    public const string MainQuestGroup = ArenaWorldIds.MapsGroup + ".main-quest";

    /// <summary>RANDOM1 and its kin.</summary>
    public const string RandomGroup = ArenaWorldIds.MapsGroup + ".random";

    /// <summary>The palaces.</summary>
    public const string PalacesGroup = ArenaWorldIds.MapsGroup + ".palaces";

    /// <summary>The interiors, by prefix.</summary>
    public const string InteriorsGroup = ArenaWorldIds.MapsGroup + ".interiors";

    /// <summary>The city skeletons.</summary>
    public const string CitiesGroup = ArenaWorldIds.MapsGroup + ".cities";

    /// <summary>The city blocks, by prefix.</summary>
    public const string BlocksGroup = ArenaWorldIds.MapsGroup + ".blocks";

    /// <summary>WILD.MIF and the RMD chunks.</summary>
    public const string WildernessGroup = ArenaWorldIds.MapsGroup + ".wilderness";

    /// <summary>Maps of no known family.</summary>
    public const string OtherGroup = ArenaWorldIds.MapsGroup + ".other";

    private static readonly (string Prefix, string GroupId)[] Prefixes =
    [
        ("START", StartGroup),
        ("RANDOM", RandomGroup),
        ("IMPPAL", PalacesGroup),
        ("PALACE", PalacesGroup),
        ("TOWNPAL", PalacesGroup),
        ("VILPAL", PalacesGroup),
        ("TAVERN", InteriorsGroup + ".tavern"),
        ("TEMPLE", InteriorsGroup + ".temple"),
        ("MAGE", InteriorsGroup + ".mage"),
        ("EQUIP", InteriorsGroup + ".equip"),
        ("NOBLE", InteriorsGroup + ".noble"),
        ("TOWER", InteriorsGroup + ".tower"),
        ("WCRYPT", InteriorsGroup + ".wcrypt"),
        ("BS", InteriorsGroup + ".bs"),
        ("CITY", CitiesGroup),
        ("TOWN", CitiesGroup),
        ("VILLAGE", CitiesGroup),
        ("CITYW", CitiesGroup),
        ("TOWNW", CitiesGroup),
        ("VILLAGW", CitiesGroup),
        ("IMPERIAL", CitiesGroup),
        ("BSBD", BlocksGroup + ".bsbd"),
        ("MGBD", BlocksGroup + ".mgbd"),
        ("TVBD", BlocksGroup + ".tvbd"),
        ("EQBD", BlocksGroup + ".eqbd"),
        ("NBBD", BlocksGroup + ".nbbd"),
        ("TPBD", BlocksGroup + ".tpbd"),
        ("TSBD", BlocksGroup + ".tsbd"),
        ("WILD", WildernessGroup)
    ];

    /// <summary>Every map-file group, in display order; the catalog keeps those that end up holding an entry.</summary>
    public static IReadOnlyList<ArenaWorldGroupDefinition> MapGroups { get; } =
    [
        new(ArenaWorldIds.MapsGroup, "Maps", null),
        new(StartGroup, "Start", ArenaWorldIds.MapsGroup),
        new(MainQuestGroup, "Main quest dungeons", ArenaWorldIds.MapsGroup),
        new(RandomGroup, "Random dungeons", ArenaWorldIds.MapsGroup),
        new(PalacesGroup, "Palaces", ArenaWorldIds.MapsGroup),
        new(InteriorsGroup, "Interiors", ArenaWorldIds.MapsGroup),
        new(InteriorsGroup + ".tavern", "Taverns (TAVERN)", InteriorsGroup),
        new(InteriorsGroup + ".temple", "Temples (TEMPLE)", InteriorsGroup),
        new(InteriorsGroup + ".mage", "Mages guilds (MAGE)", InteriorsGroup),
        new(InteriorsGroup + ".equip", "Equipment stores (EQUIP)", InteriorsGroup),
        new(InteriorsGroup + ".noble", "Noble houses (NOBLE)", InteriorsGroup),
        new(InteriorsGroup + ".tower", "Towers (TOWER)", InteriorsGroup),
        new(InteriorsGroup + ".wcrypt", "Crypts (WCRYPT)", InteriorsGroup),
        new(InteriorsGroup + ".bs", "BS", InteriorsGroup),
        new(CitiesGroup, "City skeletons", ArenaWorldIds.MapsGroup),
        new(BlocksGroup, "City blocks", ArenaWorldIds.MapsGroup),
        new(BlocksGroup + ".bsbd", "BSBD", BlocksGroup),
        new(BlocksGroup + ".mgbd", "MGBD", BlocksGroup),
        new(BlocksGroup + ".tvbd", "TVBD", BlocksGroup),
        new(BlocksGroup + ".eqbd", "EQBD", BlocksGroup),
        new(BlocksGroup + ".nbbd", "NBBD", BlocksGroup),
        new(BlocksGroup + ".tpbd", "TPBD", BlocksGroup),
        new(BlocksGroup + ".tsbd", "TSBD", BlocksGroup),
        new(WildernessGroup, "Wilderness", ArenaWorldIds.MapsGroup),
        new(OtherGroup, "Other", ArenaWorldIds.MapsGroup)
    ];

    /// <summary>The group a map or chunk file belongs to.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The group identity.</returns>
    public static string GroupOf(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (fileName.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase))
        {
            return WildernessGroup;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
        var letters = Letters(stem);
        if (letters.Length == 0)
        {
            return stem.Length > 0 && stem.All(char.IsAsciiDigit) ? MainQuestGroup : OtherGroup;
        }

        foreach (var (prefix, groupId) in Prefixes)
        {
            if (string.Equals(prefix, letters, StringComparison.Ordinal))
            {
                return groupId;
            }
        }

        return OtherGroup;
    }

    /// <summary>The run of ASCII letters a stem opens with.</summary>
    /// <param name="stem">The upper-case stem.</param>
    /// <returns>The letters, possibly empty.</returns>
    public static string Letters(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        var length = 0;
        while (length < stem.Length && char.IsAsciiLetter(stem[length]))
        {
            length++;
        }

        return stem[..length];
    }
}
