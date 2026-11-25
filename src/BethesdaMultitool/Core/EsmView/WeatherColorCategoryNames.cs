using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The name of a weather's NAM0 color category (an item of WeatherRecord.Colors) by its position, for the game the
///     record was read from (WEATHER-LABELS-1). The names are xEdit's, read from its one definition for every game,
///     wbWeatherColors in Sample/Reference_Code/TES5Edit/Core/wbDefinitionsCommon.pas:7609-7657 (xEdit commit
///     e0e529a2d), used by the WTHR record of each game (wbDefinitionsTES4.pas:3796, FO3:7771, FNV:9041, TES5:10908,
///     FO4:13410, FO76:17528, SF1:20072). The game gates there are read as the predicates in wbInterface.pas:5555-5598
///     and wbDefinitionsCommon.pas:4736-4909 define them:
///     <list type="bullet">
///         <item>Position 1 is 'Fog' before Skyrim (`wbGameMode &lt; gmTES5`: Oblivion, Fallout 3, New Vegas), 'Fog
///         Near' from Skyrim on.</item>
///         <item>Positions 2 and 9 are Oblivion's 'Clouds-Lower' and 'Clouds-Upper' (IsTES4). Elsewhere position 2 is
///         'Unused', and position 9 is 'Clouds (Unused)' for Fallout 3 and New Vegas (IsFO3: wbIsFallout3 is gmFO3 and
///         gmFNV) and 'Effect Lighting' from Skyrim on.</item>
///         <item>Positions 10 to 16 exist only after New Vegas (`wbGameMode &gt; gmFNV`): Skyrim (original and Special
///         Edition, one BethesdaGame), Fallout 4, Fallout 76, Starfield.</item>
///         <item>Positions 17 and 18 exist only for Fallout 4, Fallout 76 and Starfield (IsFO4Plus).</item>
///     </list>
///     A category's form-version gate (wbFromVersion 31, 35, 37, 119) decides only whether a record stores it; the
///     reader reads the categories that fit (MiscEnvironmentHandler.ReadWeatherColors, ReadWeatherColorsModern), in
///     this order, so a stored position always has the name of its position. A position past the game's table, and
///     every position of a game with no WTHR in xEdit's definitions (Morrowind's weathers are synthesized from
///     Morrowind.ini, MorrowindWeatherIni, and never reach the Records panel) or of an unknown game, has no name: its
///     group stays unnamed, as before. These are xEdit's labels; the games' programs were not read for them, except
///     that Oblivion's two cloud positions are the ones its Clouds::Update reads for the two cloud layers
///     (docs/formats/oblivion-sky-hdr-20261028.md C4-C7; MiscEnvironmentHandler's Oblivion cloud colors). The
///     Records model is English throughout, so a name is read from the English catalog, as QuestStageFlagNames does.
/// </summary>
internal static class WeatherColorCategoryNames
{
    private const string KeyPrefix = "Weather_ColorCategory_";

    // Oblivion (TES4): wbDefinitionsCommon.pas:7612-7626, the IsTES4 arms at 7617 and 7626.
    private static readonly string[] Oblivion =
    [
        "SkyUpper", "Fog", "CloudsLower", "Ambient", "Sunlight", "Sun", "Stars", "SkyLower", "Horizon", "CloudsUpper"
    ];

    // Fallout 3 and New Vegas: 7612-7628, 'Unused' at 7618 and IsFO3's 'Clouds (Unused)' at 7628.
    private static readonly string[] Fallout3 =
    [
        "SkyUpper", "Fog", "Unused", "Ambient", "Sunlight", "Sun", "Stars", "SkyLower", "Horizon", "CloudsUnused"
    ];

    // Skyrim: 7612-7650, 'Fog Near' at 7615, 'Effect Lighting' at 7629, then the seven `> gmFNV` positions.
    private static readonly string[] Skyrim =
    [
        "SkyUpper", "FogNear", "Unused", "Ambient", "Sunlight", "Sun", "Stars", "SkyLower", "Horizon",
        "EffectLighting", "CloudLodDiffuse", "CloudLodAmbient", "FogFar", "SkyStatics", "WaterMultiplier", "SunGlare",
        "MoonGlare"
    ];

    // Fallout 4, Fallout 76, Starfield: Skyrim's seventeen, then IsFO4Plus's two at 7652 and 7655.
    private static readonly string[] Fallout4 = [.. Skyrim, "FogNearHigh", "FogFarHigh"];

    private static readonly Lazy<IStringCatalog> RecordModelWords =
        new(() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    /// <summary>
    ///     The resource key of the name of NAM0 position <paramref name="index" /> for <paramref name="game" />; null when
    ///     no definition the repository holds names that position for that game.
    /// </summary>
    internal static string? Key(BethesdaGame game, int index)
    {
        var table = game switch
        {
            BethesdaGame.Oblivion => Oblivion,
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => Fallout3,
            BethesdaGame.Skyrim => Skyrim,
            BethesdaGame.Fallout4 or BethesdaGame.Fallout76 or BethesdaGame.Starfield => Fallout4,
            _ => null
        };
        return table is not null && index >= 0 && index < table.Length ? KeyPrefix + table[index] : null;
    }

    /// <summary>The English name of NAM0 position <paramref name="index" /> for <paramref name="game" />, or null.</summary>
    internal static string? Name(BethesdaGame game, int index)
    {
        return Key(game, index) is { } key ? RecordModelWords.Value.GetString(key) : null;
    }
}
