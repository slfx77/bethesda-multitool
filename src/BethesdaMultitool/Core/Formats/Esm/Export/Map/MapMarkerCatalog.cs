using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>
///     Presentation for one map-marker type: its display name, an <see cref="IconKey" /> an icon set
///     may resolve to authentic art, and a glyph/color <see cref="Fallback" /> drawn when no art is
///     available for the type.
/// </summary>
public sealed record MapMarkerEntry(int RawValue, string DisplayName, string IconKey, MapMarkerFallback Fallback)
{
    internal string? MovieSymbol { get; init; }

    // Missing and unrecognized New Vegas types share the generic square while keeping their inspection labels.
    internal int BitmapKey(BethesdaGame game) =>
        game == BethesdaGame.FalloutNewVegas && IconKey.Length == 0 ? (int)MapMarkerType.None : RawValue;
}

/// <summary>Segoe MDL2 glyph + RGB used to draw the marker dot when an icon set has no art.</summary>
public readonly record struct MapMarkerFallback(string Glyph, byte R, byte G, byte B);

/// <summary>
///     Resolves a raw <c>TNAM</c> marker value to its per-game presentation. The raw value is parsed
///     identically for every game (a 2-byte <c>itU8 Type + unused</c> struct, see
///     <c>EsmWorldExtractor</c>), but the same number means different things per game — so the FO3/FNV
///     <see cref="MapMarkerType" /> enum cannot be used as a cross-game lookup. Each game owns a dense
///     table (index == raw value); unknown values / games without a table degrade to a deterministic,
///     type-distinct fallback rather than a wrong icon, except Morrowind, which has no marker records: every
///     value resolves to its one "Place" entry. Pure data: no XAML/GPU dependency, fully unit
///     testable. Authentic per-game icon art is layered on top by <c>IMapMarkerIconSet</c>.
/// </summary>
public static class MapMarkerCatalog
{
    private static readonly IReadOnlyList<MapMarkerEntry> Empty = [];
    private static readonly MapMarkerEntry[] FalloutTable = BuildFalloutTable();
    private static readonly MapMarkerEntry[] OblivionTable = BuildOblivionTable();
    private static readonly MapMarkerEntry[] SkyrimTable = BuildSkyrimTable();
    private static readonly MapMarkerEntry[] Fallout4Table = BuildFallout4Table();
    private static readonly MapMarkerEntry[] Fallout76Table = BuildFallout76Table();

    /// <summary>
    ///     The full dense marker table for <paramref name="game" /> (index == raw value), or an
    ///     empty list for games whose table isn't wired yet (Starfield/Unknown) or that have no markers
    ///     (Morrowind: the places BMT names from its exterior cells resolve to one entry, see
    ///     <see cref="Resolve(BethesdaGame, int)" />).
    /// </summary>
    public static IReadOnlyList<MapMarkerEntry> For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => FalloutTable,
            BethesdaGame.Oblivion => OblivionTable,
            BethesdaGame.Skyrim => SkyrimTable,
            BethesdaGame.Fallout4 => Fallout4Table,
            BethesdaGame.Fallout76 => Fallout76Table,
            _ => Empty
        };
    }

    private static readonly MapMarkerEntry MissingType = new(-1, "Unknown", "", new MapMarkerFallback("\uE81D", 200, 200, 200));

    // Morrowind has no marker records: every marker is a place BMT names from its exterior cells
    // (Tes3LocationMarkers), drawn with the settlement glyph and color.
    private static readonly MapMarkerEntry MorrowindPlace = BuildMorrowindPlace();

    /// <summary>A missing TNAM has no per-game icon. An explicit zero can name a real marker such as Cave.</summary>
    public static MapMarkerEntry Resolve(BethesdaGame game, int? rawValue) =>
        rawValue is { } value ? Resolve(game, value) : MissingType;

    /// <summary>True when a named per-type table exists for <paramref name="game" />.</summary>
    public static bool HasMarkers(BethesdaGame game)
    {
        return For(game).Count > 0;
    }

    /// <summary>
    ///     Resolves <paramref name="rawValue" /> for <paramref name="game" />; never null. Out-of-range
    ///     values and games without a table return a deterministic type-distinct fallback entry; every
    ///     Morrowind value is its one "Place" entry (the game has no marker records).
    /// </summary>
    public static MapMarkerEntry Resolve(BethesdaGame game, int rawValue)
    {
        if (game == BethesdaGame.Morrowind)
        {
            return MorrowindPlace;
        }

        var table = For(game);
        return rawValue >= 0 && rawValue < table.Count ? table[rawValue] : UnknownEntry(rawValue);
    }

    private static MapMarkerEntry BuildMorrowindPlace()
    {
        var (r, g, b) = MapExportLayoutEngine.GetMarkerColor(MapMarkerType.Settlement);
        return new MapMarkerEntry((int)MapMarkerType.Settlement, "Place", "",
            new MapMarkerFallback(MapExportLayoutEngine.GetMarkerGlyph(MapMarkerType.Settlement), r, g, b));
    }

    // FO3 / FNV (0..14). Reuses the existing glyph/color source so the drawn dot is identical to today.
    private static MapMarkerEntry[] BuildFalloutTable()
    {
        (MapMarkerType Type, string Name)[] rows =
        [
            (MapMarkerType.None, "None"),
            (MapMarkerType.City, "City"),
            (MapMarkerType.Settlement, "Settlement"),
            (MapMarkerType.Encampment, "Encampment"),
            (MapMarkerType.NaturalLandmark, "Natural Landmark"),
            (MapMarkerType.Cave, "Cave"),
            (MapMarkerType.Factory, "Factory"),
            (MapMarkerType.Monument, "Monument"),
            (MapMarkerType.Military, "Military"),
            (MapMarkerType.Office, "Office"),
            (MapMarkerType.RuinsTown, "Town Ruins"),
            (MapMarkerType.RuinsUrban, "Urban Ruins"),
            (MapMarkerType.RuinsSewer, "Sewer Ruins"),
            (MapMarkerType.Metro, "Metro"),
            (MapMarkerType.Vault, "Vault")
        ];

        var entries = new MapMarkerEntry[rows.Length];
        for (var raw = 0; raw < rows.Length; raw++)
        {
            var (type, name) = rows[raw];
            var (r, g, b) = MapExportLayoutEngine.GetMarkerColor(type);
            var iconKey = type == MapMarkerType.None ? "" : EmbeddedIconStem(type);
            entries[raw] = new MapMarkerEntry(
                raw, name, iconKey,
                new MapMarkerFallback(MapExportLayoutEngine.GetMarkerGlyph(type), r, g, b));
        }

        return entries;
    }

    // Oblivion (0..12) uses xEdit's wbDefinitionsTES4.pas names. The archive provider reads the
    // parchment DDS tiles in textures\menus\map\world and the map preserves their colors.
    // The shrine, gate and door filenames need special handling because of their artwork.
    //   10 Daedric Shrine = world_map_daedric_shrine_icon.dds (the Daedric symbol)
    //   11 Oblivion Gate  = world_map_icon_daedric_shrine.dds (the Oblivion "eye"/portal — NOT a shrine)
    //   12 Door           = world_map_icon_door.dds is a goblet dup of Tavern (wrong) → no icon, dot fallback
    // Icons exist for types 1..11; None (0) and Door (12) fall to the glyph/color dot in each row.
    private static MapMarkerEntry[] BuildOblivionTable()
    {
        (string Name, string IconKey, string Glyph, byte R, byte G, byte B)[] rows =
        [
            ("None", "", "", 200, 200, 200),
            ("Camp", "camp", "", 180, 140, 60),
            ("Cave", "cave", "", 120, 100, 80),
            ("City", "city", "", 255, 215, 0),
            ("Elven Ruin", "elven_ruin", "", 130, 200, 170),
            ("Fort Ruin", "fort_ruin", "", 170, 140, 110),
            ("Mine", "mine", "", 150, 140, 120),
            ("Landmark", "landmark", "", 160, 180, 120),
            ("Tavern", "tavern", "", 210, 160, 90),
            ("Settlement", "settlement", "", 200, 170, 80),
            ("Daedric Shrine", "daedric_shrine", "", 170, 70, 190),
            ("Oblivion Gate", "oblivion_gate", "", 220, 70, 40),
            ("Door", "door", "", 150, 150, 170)
        ];

        var entries = new MapMarkerEntry[rows.Length];
        for (var raw = 0; raw < rows.Length; raw++)
        {
            var (name, _, glyph, r, g, b) = rows[raw];
            // Icons exist for types 1..11 (Camp..Oblivion Gate); None (0) and Door (12, goblet dup) fall to a dot.
            var iconKey = raw is >= 1 and <= 11 ? $"oblivion_marker_{raw:D2}" : "";
            entries[raw] = new MapMarkerEntry(raw, name, iconKey, new MapMarkerFallback(glyph, r, g, b));
        }

        return entries;
    }

    // Skyrim (0..59) uses the xEdit TES5 marker names. Types 1..52 name discovered sprites in
    // interface\map.swf. The map preserves their authored colors. None and the seven Solstheim
    // types have catalog labels and fallback dots.
    private static MapMarkerEntry[] BuildSkyrimTable()
    {
        string[] names =
        [
            "None", "City", "Town", "Settlement", "Cave", "Camp", "Fort", "Nordic Ruins", "Dwemer Ruin",
            "Shipwreck", "Grove", "Landmark", "Dragon Lair", "Farm", "Wood Mill", "Mine", "Imperial Camp",
            "Stormcloak Camp", "Doomstone", "Wheat Mill", "Smelter", "Stable", "Imperial Tower", "Clearing",
            "Pass", "Altar", "Rock", "Lighthouse", "Orc Stronghold", "Giant Camp", "Shack", "Nordic Tower",
            "Nordic Dwelling", "Docks", "Shrine", "Riften Castle", "Riften Capitol", "Windhelm Castle",
            "Windhelm Capitol", "Whiterun Castle", "Whiterun Capitol", "Solitude Castle", "Solitude Capitol",
            "Markarth Castle", "Markarth Capitol", "Winterhold Castle", "Winterhold Capitol", "Morthal Castle",
            "Morthal Capitol", "Falkreath Castle", "Falkreath Capitol", "Dawnstar Castle", "Dawnstar Capitol",
            "Temple of Miraak", "Raven Rock", "Beast Stone", "Tel Mithryn", "To Skyrim", "To Solstheim",
            "Castle Karstaag"
        ];

        string[] symbols =
        [
            "CityMarker", "TownMarker", "SettlementMarker", "CaveMarker", "CampMarker",
            "FortMarker", "NordicRuinMarker", "DwemerMarker", "ShipwreckMarker", "GroveMarker",
            "LandmarkMarker", "DragonlairMarker", "FarmMarker", "WoodMillMarker", "MineMarker",
            "ImperialCampMarker", "StormcloakCampMarker", "DoomstoneMarker", "WheatMillMarker", "SmelterMarker",
            "StableMarker", "ImperialTowerMarker", "ClearingMarker", "PassMarker", "AltarMarker",
            "RockMarker", "LighthouseMarker", "OrcStrongholdMarker", "GiantCampMarker", "ShackMarker",
            "NordicTowerMarker", "NordicDwellingMarker", "DocksMarker", "ShrineMarker", "RiftenCastleMarker",
            "RiftenCapitolMarker", "WindhelmCastleMarker", "WindhelmCapitolMarker", "WhiterunCastleMarker", "WhiterunCapitolMarker",
            "SolitudeCastleMarker", "SolitudeCapitolMarker", "MarkarthCastleMarker", "MarkarthCapitolMarker", "WinterholdCastleMarker",
            "WinterholdCapitolMarker", "MorthalCastleMarker", "MorthalCapitolMarker", "FalkreathCastleMarker", "FalkreathCapitolMarker",
            "DawnstarCastleMarker", "DawnstarCapitolMarker"
        ];
        var entries = new MapMarkerEntry[names.Length];
        for (var raw = 0; raw < names.Length; raw++)
        {
            var iconKey = raw is >= 1 and <= 52 ? $"skyrim_marker_{raw:D2}" : "";
            var (r, g, b) = HsvToRgb(raw * 137.508 % 360.0, 0.45, 0.85);
            entries[raw] = new MapMarkerEntry(raw, names[raw], iconKey, new MapMarkerFallback("", r, g, b))
            {
                MovieSymbol = raw is >= 1 and <= 52 ? symbols[raw - 1] : null
            };
        }

        return entries;
    }

    // Fallout 4 (0..80) uses xEdit's wbDefinitionsFO4.pas names. Each two-digit catalog key
    // has a separate movie symbol. The provider tries Interface\Pipboy_MapPage.swf for all 81
    // discovered symbols, then Interface\MapMarkers.swf for any it can supply. The map tints the
    // white artwork to its color scheme. Type 0 is Cave.
    private static MapMarkerEntry[] BuildFallout4Table()
    {
        string[] names =
        [
            "Cave", "City", "Diamond City", "Encampment", "Factory / Industrial Site",
            "Gov't Building / Monument", "Metro Station", "Military Base", "Natural Landmark",
            "Office / Civic Building", "Ruins - Town", "Ruins - Urban", "Sanctuary", "Settlement",
            "Sewer / Utility Tunnels", "Vault", "Airfield", "Bunker Hill", "Camper", "Car", "Church",
            "Country Club", "Custom House", "Drive-In", "Elevated Highway", "Faneuil Hall", "Farm",
            "Filling Station", "Forested", "Goodneighbor", "Graveyard", "Hospital", "Industrial Dome",
            "Industrial Stacks", "Institute", "Irish Pride", "Junkyard", "Observatory", "Pier", "Pond / Lake",
            "Quarry", "Radioactive Area", "Radio Tower", "Salem", "School", "Shipwreck", "Submarine",
            "Swan Pond", "Synth Head", "Town", "Brotherhood of Steel", "Brownstone Townhouse", "Bunker",
            "Castle", "Skyscraper", "Libertalia", "Low-Rise Building", "Minutemen", "Police Station", "Prydwen",
            "Railroad - Faction", "Railroad", "Satellite", "Sentinel", "USS Constitution", "Mechanist Lair",
            "Raider settlement", "Vassal settlement", "Potential Vassal settlement", "Bottling Plant",
            "Galactic", "HUB", "Kiddie Kingdom", "Monorail", "Rides", "Safari", "Wild West", "POI",
            "Disciples", "Operators", "Pack"
        ];

        string[] symbols =
        [
            "CaveMarker", "CityMarker", "DiamondCityMarker", "EncampmentMarker", "FactoryMarker",
            "MonumentMarker", "MetroMarker", "MilitaryBaseMarker", "LandmarkMarker", "OfficeMarker",
            "TownRuinsMarker", "UrbanRuinsMarker", "SancHillsMarker", "SettlementMarker", "SewerMarker",
            "VaultMarker", "AirfieldMarker", "BunkerHillMarker", "CamperMarker", "CarMarker",
            "ChurchMarker", "CountryClubMarker", "CustomHouseMarker", "DriveInMarker", "ElevatedHighwayMarker",
            "FaneuilHallMarker", "FarmMarker", "FillingStationMarker", "ForestedMarker", "GoodneighborMarker",
            "GraveyardMarker", "HospitalMarker", "IndustrialDomeMarker", "IndustrialStacksMarker", "InstituteMarker",
            "IrishPrideMarker", "JunkyardMarker", "ObservatoryMarker", "PierMarker", "PondLakeMarker",
            "QuarryMarker", "RadioactiveAreaMarker", "RadioTowerMarker", "SalemMarker", "SchoolMarker",
            "ShipwreckMarker", "SubmarineMarker", "SwanPondMarker", "SynthHeadMarker", "TownMarker",
            "BoSMarker", "BrownstoneMarker", "BunkerMarker", "CastleMarker", "SkyscraperMarker",
            "LibertaliaMarker", "LowRiseMarker", "MinutemenMarker", "PoliceStationMarker", "PrydwenMarker",
            "RailroadFactionMarker", "RailroadMarker", "SatelliteMarker", "SentinelMarker", "USSConstitutionMarker",
            "MechanistMarker", "RaiderSettlementMarker", "VassalSettlementMarker", "PotentialVassalSettlementMarker", "BottlingPlantMarker",
            "GalacticMarker", "HubMarker", "KiddieKingdomMarker", "MonorailMarker", "RidesMarker",
            "SafariMarker", "WildWestMarker", "POIMarker", "DisciplesMarker", "OperatorsMarker",
            "PackMarker"
        ];
        var entries = new MapMarkerEntry[names.Length];
        for (var raw = 0; raw < names.Length; raw++)
        {
            var (r, g, b) = HsvToRgb(raw * 137.508 % 360.0, 0.45, 0.85);
            entries[raw] = new MapMarkerEntry(
                raw, names[raw], $"fo4_marker_{raw:D2}", new MapMarkerFallback("", r, g, b))
            {
                MovieSymbol = symbols[raw]
            };
        }

        return entries;
    }

    // Fallout 76 (0..113) uses the class names in xEdit's wbDefinitionsFO76.pas. Of the first
    // 100 types, 96 have a three-digit catalog key and a named sprite in interface\mapmarkerslibrary.swf.
    // The map preserves each sprite's authored colors. Types 40, 53, 59 and 62 have no mapped sprite.
    // Types 100..113 describe runtime markers and carry display names only.
    private static MapMarkerEntry[] BuildFallout76Table()
    {
        string[] classes =
        [
            "CaveMarker", "CityMarker", "EncampmentMarker", "FactoryMarker", "MonumentMarker", "MetroMarker",
            "MilitaryBaseMarker", "LandmarkMarker", "OfficeMarker", "TownRuinsMarker", "UrbanRuinsMarker",
            "SancHillsMarker", "SettlementMarker", "SewerMarker", "VaultMarker", "AirfieldMarker",
            "CamperMarker", "CarMarker", "ChurchMarker", "CountryClubMarker", "CustomHouseMarker",
            "DriveInMarker", "ElevatedHighwayMarker", "FarmMarker", "FillingStationMarker", "ForestedMarker",
            "GoodneighborMarker", "GraveyardMarker", "HospitalMarker", "IndustrialDomeMarker",
            "IndustrialStacksMarker", "InstituteMarker", "IrishPrideMarker", "JunkyardMarker",
            "ObservatoryMarker", "PierMarker", "PondLakeMarker", "QuarryMarker", "RadioactiveAreaMarker",
            "RadioTowerMarker", "SalemMarker", "SchoolMarker", "ShipwreckMarker", "SubmarineMarker",
            "SwanPondMarker", "TownMarker", "BoSMarker", "BrownstoneMarker", "BunkerMarker", "CastleMarker",
            "SkyscraperMarker", "LibertaliaMarker", "LowRiseMarker", "MinutemenMarker", "PoliceStationMarker",
            "RailroadFactionMarker", "RailroadMarker", "SatelliteMarker", "SentinelMarker",
            "USSConstitutionMarker", "MechanistMarker", "RaiderSettlementMarker", "VassalSettlementMarker",
            "PotentialVassalSettlementMarker", "TrainStationMarker", "ElectricalSubstationMarker",
            "FissureMarker", "Vault63Marker", "Vault76Marker", "Vault94Marker", "Vault96Marker",
            "AmusementParkMarker", "MansionMarker", "ArktosPharmaMarker", "PowerPlantMarker", "SkiResortMarker",
            "AppalachianAntiquesMarker", "TeapotMarker", "AgriculturalCenterMarker", "WoodShackMarker",
            "HouseTrailerMarker", "LookoutTowerMarker", "OverlookMarker", "PumpkinMarker",
            "CowSpotsCreameryMarker", "CabinMarker", "TrainTrackMark", "CapitalBuildingMarker",
            "HighTechBuildingMarker", "LighthouseMarker", "ExcavatorMarker", "SpaceStationMarker",
            "PalaceWindingPathMarker", "TopOfTheWorldMarker", "DamMarker", "MonorailMarker",
            "WhitespringResort", "NukaColaQuantumPlant", "MysteriousGuidestoneMarker", "PublicWorkshopMarker",
            "DoorMarker", "QuestMarker", "DoorMarker", "QuestMarker", "PlayerSetMarker", "PlayerLocMarker",
            "PowerArmorLocMarker", "TeammateMarker", "LastCorpseMarker", "YourCampMarker", "InWorldEventMarker",
            "MasterFissureMarker", "NukedZoneMarker", "WaypointMarker"
        ];

        // FO4-enum leftovers with no sprite in mapmarkerslibrary.swf, and runtime markers (>=100) that
        // never appear as ESM XMRK markers — both get a labeled distinct dot instead of an icon.
        var noIcon = new HashSet<int> { 40, 53, 59, 62 };

        var entries = new MapMarkerEntry[classes.Length];
        for (var raw = 0; raw < classes.Length; raw++)
        {
            var iconKey = raw < 100 && !noIcon.Contains(raw) ? $"fo76_marker_{raw:D3}" : "";
            var (r, g, b) = HsvToRgb(raw * 137.508 % 360.0, 0.45, 0.85);
            entries[raw] = new MapMarkerEntry(raw, Humanize(classes[raw]), iconKey, new MapMarkerFallback("", r, g, b))
            {
                MovieSymbol = iconKey.Length > 0 ? classes[raw] : null
            };
        }

        return entries;
    }

    // Turn an AS3 marker class name into a readable type label: drop a trailing "Marker", then break
    // camelCase + letter/digit runs (e.g. "Vault63Marker" → "Vault 63", "ArktosPharmaMarker" → "Arktos Pharma").
    private static string Humanize(string className)
    {
        var s = className.EndsWith("Marker", StringComparison.Ordinal)
            ? className[..^"Marker".Length]
            : className;
        if (s.Length == 0) return className;

        var sb = new StringBuilder(s.Length + 8);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (i > 0)
            {
                var p = s[i - 1];
                var boundary = (char.IsUpper(c) && char.IsLower(p))
                               || (char.IsDigit(c) && char.IsLetter(p))
                               || (char.IsLetter(c) && char.IsDigit(p));
                if (boundary) sb.Append(' ');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static string EmbeddedIconStem(MapMarkerType type)
    {
        return type switch
        {
            MapMarkerType.City => "icon_map_city",
            MapMarkerType.Settlement => "icon_map_settlement",
            MapMarkerType.Encampment => "icon_map_encampment",
            MapMarkerType.NaturalLandmark => "icon_map_natural_landmark",
            MapMarkerType.Cave => "icon_map_cave",
            MapMarkerType.Factory => "icon_map_factory",
            MapMarkerType.Monument => "icon_map_monument",
            MapMarkerType.Military => "icon_map_military",
            MapMarkerType.Office => "icon_map_office",
            MapMarkerType.RuinsTown => "icon_map_ruins_town",
            MapMarkerType.RuinsUrban => "icon_map_ruins_urban",
            MapMarkerType.RuinsSewer => "icon_map_ruins_sewer",
            MapMarkerType.Metro => "icon_map_metro",
            MapMarkerType.Vault => "icon_map_vault",
            _ => ""
        };
    }

    // A golden-angle hue gives adjacent out-of-range values distinct fallback colors.
    private static MapMarkerEntry UnknownEntry(int rawValue)
    {
        var hue = rawValue * 137.508 % 360.0;
        if (hue < 0) hue += 360.0;
        var (r, g, b) = HsvToRgb(hue, 0.55, 0.85);
        return new MapMarkerEntry(rawValue, $"Type {rawValue}", "", new MapMarkerFallback("", r, g, b));
    }

    private static (byte R, byte G, byte B) HsvToRgb(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60.0 % 2 - 1));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
