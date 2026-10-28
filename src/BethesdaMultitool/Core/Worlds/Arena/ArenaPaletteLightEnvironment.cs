using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The exterior light state of an Arena world view, taken from the sky it shows (palette light adoption 7.2; the Arena
///     sky lane, docs/formats/arena-acd-exe-exterior-sky-20261026.md, and docs/formats/arena-light-and-walk-20261010.md
///     section 1.7): the same <see cref="ArenaSkyState" />, the same light row (<see cref="ArenaSkyRenderer.LightRow" />,
///     <see cref="ArenaSkyRules.LightRow" />) and the same palette entries (<see cref="ArenaSkyRenderer.Colors" />), so the
///     background and the lit scene share one clock.
/// </summary>
/// <remarks>
///     <para>
///         <b>States</b> (READ and EMULATED, section 1.7): full day (CCFE 0x110 to 0x2F0) without fog draws every texel
///         raw (C398 bit 0x8000 follows the fog flag F81 alone); fog by day FOG.LGT, fog color 0x64, C8E7 14, C8E9 13, the
///         player's light 640 and no other light; night (CCFE below 0x100 or above 0x300) NORMAL.LGT, 14 / 13, the player's
///         light 320, the S: flats and the lit city lamps (0x380, 560 after the shrink), the water through row 10; dawn
///         (0x100 to 0x10F) and dusk (0x2F1 to 0x300) the ramp's n = <see cref="ArenaSkyTables.LightRamp" />, C8E7 = n +
///         max(n / 2 - 1, 0), C8E9 = max(C8E7 - 1, 0), the lamps lit, the water through row n. BB02 is 2 outdoors. Outside
///         full day the flats' table is the rebuilt one (2294:0B8A reloads NORMAL.LGT once the clock leaves full day).
///     </para>
///     <para>
///         <b>Palette entries</b>: 0x71 and 1 to 8 as the sky renderer's <see cref="ArenaSkyRenderer.Colors" /> holds them
///         (the window color promoted by bit replication, the strip's entries k to k + 7 as stored), applied after the row
///         table as the game's DAC applies them.
///     </para>
/// </remarks>
internal static class ArenaPaletteLightEnvironment
{
    /// <summary>Why an exterior opened by file draws no lighting: it has no location, so no moment.</summary>
    public const string NoMomentReason =
        "a map level or wilderness chunk opened by file carries no location record, so it has no clock: ACD.EXE lights " +
        "an exterior by the moment its sky shows (open the city or its wilderness under World)";

    /// <summary>The exterior light state of a sky (see the type remarks).</summary>
    /// <param name="sky">The exterior's sky renderer, at the moment the scene shows.</param>
    /// <returns>The state.</returns>
    /// <exception cref="InvalidOperationException">A state outside full day carries no light row (never, for a valid renderer).</exception>
    public static ArenaSceneLightMoment Moment(ArenaSkyRenderer sky)
    {
        ArgumentNullException.ThrowIfNull(sky);
        var culture = CultureInfo.InvariantCulture;
        var state = sky.State;
        var ccfe = state.Ccfe;
        var overrides = new SortedDictionary<int, ScenePaletteEntry>();
        for (var entry = ArenaSkyRules.FirstSkyEntry; entry < ArenaSkyRules.FirstSkyEntry + ArenaSkyRules.SkyEntries;
             entry++)
        {
            overrides[entry] = Unpack(sky.Colors[entry]);
        }

        overrides[ArenaSkyRules.WindowColorIndex] = Unpack(sky.Colors[ArenaSkyRules.WindowColorIndex]);
        var moment = state.Describe();
        if (ArenaSkyRules.IsFullDay(ccfe))
        {
            if (!state.Fog)
            {
                return new ArenaSceneLightMoment("clear-day", false, false, 0, 0, ArenaScenePaletteLight.ExteriorPenalty,
                    ArenaScenePaletteLight.PlayerRadius, ArenaScenePaletteLight.PlayerRadius, false, false, null, false,
                    overrides,
                    "an exterior by full day without fog (" + moment + "): every texel raw (C398 bit 0x8000), palette " +
                    "entries 0x71 and 1 to 8 as the sky's");
            }

            return new ArenaSceneLightMoment("fog-day", true, true, ArenaScenePaletteLight.ShadedThreshold,
                ArenaScenePaletteLight.ShadedUnlit, ArenaScenePaletteLight.ExteriorPenalty,
                ArenaScenePaletteLight.FogPlayerRadius, ArenaScenePaletteLight.FogPlayerRadius, false, false, null, true,
                overrides,
                "an exterior in fog by day (" + moment + "): FOG.LGT, fog color 0x64, C8E7 14, C8E9 13, BB02 2, the " +
                "player's light 640, no other light; palette entries 0x71 and 1 to 8 as the sky's");
        }

        var row = sky.LightRow ?? throw new InvalidOperationException(
            "An Arena sky outside full day carries a light row (ArenaSkyRules.LightRow).");
        if (ccfe is < 0x100 or > 0x300)
        {
            return new ArenaSceneLightMoment("night", true, false, ArenaScenePaletteLight.ShadedThreshold,
                ArenaScenePaletteLight.ShadedUnlit, ArenaScenePaletteLight.ExteriorPenalty,
                ArenaScenePaletteLight.PlayerRadius, ArenaScenePaletteLight.PlayerRadius, true, true, row, true,
                overrides,
                string.Create(culture,
                    $"an exterior at night ({moment}): NORMAL.LGT, fog color 0x70, C8E7 14, C8E9 13, BB02 2, the " +
                    $"player's light 320, the S: flats and the lit city lamps (0x380 at each lamp's voxel center), " +
                    $"the water and lava through row {row}; palette entries 0x71 and 1 to 8 as the sky's"));
        }

        var threshold = row + Math.Max(row / 2 - 1, 0);
        var unlit = Math.Max(threshold - 1, 0);
        var dawn = ccfe < 0x200;
        var step = dawn ? ccfe - 0x100 : 0x300 - ccfe;
        return new ArenaSceneLightMoment(string.Create(culture, $"{(dawn ? "dawn" : "dusk")}-{step}"), true, false,
            threshold, unlit, ArenaScenePaletteLight.ExteriorPenalty, ArenaScenePaletteLight.PlayerRadius,
            ArenaScenePaletteLight.PlayerRadius, true, true, row, true, overrides,
            string.Create(culture,
                $"an exterior at {(dawn ? "dawn" : "dusk")} ({moment}), ramp step {step}: n = {row}, C8E7 " +
                $"{threshold}, C8E9 {unlit}, BB02 2, NORMAL.LGT, the player's light 320, the S: flats and the lit city " +
                $"lamps, the water and lava through row {row}; palette entries 0x71 and 1 to 8 as the sky's"));
    }

    /// <summary>The Inspection's prefix of a document whose lighting is drawn.</summary>
    public const string DrawnPrefix = "ACD.EXE's, by Shared palette light programs: ";

    /// <summary>The Inspection's prefix of a document whose lighting is not drawn.</summary>
    public const string NotDrawnPrefix = "not drawn, the faces keep the viewer's light: ";

    /// <summary>The Inspection's prefix while a scene's model is not read yet.</summary>
    public const string ExpectedPrefix = "the model is not read yet; expected: ";

    /// <summary>
    ///     What a model's lighting is, read from the document the scene reader returned (review A2-B2): its
    ///     <see cref="ArenaScenePaletteLight.RowKind" /> row's moment when the programs are drawn, the row's reason when
    ///     the read fell back unlit (no light table, no PAL.COL, a budget, a failing check) or had no moment.
    /// </summary>
    /// <param name="model">The model the source's content provider returned.</param>
    /// <returns>The description.</returns>
    public static string Describe(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var row = model.NativeStates.FirstOrDefault(static state =>
            string.Equals(state.Kind, ArenaScenePaletteLight.RowKind, StringComparison.Ordinal));
        if (row is null)
        {
            return NotDrawnPrefix + "the model read carried no palette light request";
        }

        JsonNode? payload;
        try
        {
            payload = JsonNode.Parse(row.PayloadJson);
        }
        catch (JsonException error)
        {
            return NotDrawnPrefix + "the model's palette light row does not parse: " + error.Message;
        }

        if (payload is not null && payload["drawn"]?.GetValue<bool>() == true)
        {
            return DrawnPrefix + (payload["moment"]?.GetValue<string>() ?? "the row names no moment");
        }

        return NotDrawnPrefix + (payload?["reason"]?.GetValue<string>() ?? "the row names no reason");
    }

    /// <summary>
    ///     What a world scene's lighting is expected to be before its model is read (the Inspection prefixes it with
    ///     <see cref="ExpectedPrefix" /> until the read, <see cref="Describe(ModelDocument)" />, says what was drawn).
    /// </summary>
    /// <param name="attached">Whether the source draws palette light programs (a registry is attached).</param>
    /// <param name="exterior">Whether the level is an exterior.</param>
    /// <param name="fogInterior">Whether an interior is a fog interior.</param>
    /// <param name="sky">The exterior's sky, or null.</param>
    /// <param name="skyReason">Why an exterior has no sky, or null.</param>
    /// <returns>The description.</returns>
    public static string Describe(bool attached, bool exterior, bool fogInterior, ArenaSkyRenderer? sky,
        string? skyReason)
    {
        if (!attached)
        {
            return "not drawn: no palette light registry is attached (the faces keep the viewer's light)";
        }

        if (!exterior)
        {
            return DrawnPrefix + ArenaSceneLightMoment.Interior(fogInterior).Description;
        }

        return sky is { } shown
            ? DrawnPrefix + Moment(shown).Description
            : NotDrawnPrefix + (skyReason ?? NoMomentReason);
    }

    /// <summary>A packed sky color (<c>ScreenBackgroundPixels.Pack</c>: red low) as a display palette entry.</summary>
    private static ScenePaletteEntry Unpack(uint color)
    {
        return new ScenePaletteEntry((byte)(color & 0xFF), (byte)((color >> 8) & 0xFF), (byte)((color >> 16) & 0xFF), 255);
    }
}
