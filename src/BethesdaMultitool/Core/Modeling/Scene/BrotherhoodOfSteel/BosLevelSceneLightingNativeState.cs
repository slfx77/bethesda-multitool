using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The vertex lighting rows of a level (slice S11), after the alpha rows: <see cref="LightingKind" /> holds the rules
///     with their provenance, B and A, every constructed light with its disposition, the start-up entries applied and the
///     census; <see cref="LightingElementsKind" /> pages every drawable element's candidates, slots, color range and bake.
/// </summary>
/// <remarks>
///     A light's <c>grid</c> index is its position among the kept lights, the index the element rows' candidates and slots
///     name (the query's list order, <see cref="BosWorldLightGrid" />). The exact per-vertex Cf is not stored: it is
///     reproducible from these rows and the level (the PS2 rule is bit-exact), and Shared's GLB writer carries no source
///     attribute stream (<see cref="BosLevelSceneFormat.LightBakeRuleId" />). An Xbox level's rows state the Xbox's own
///     chain (<see cref="BosLevelSceneFormat.XboxLightingRuleId" />): its rules, B as the unlit color, no A, four slots and
///     the elements listing more than four lights; a PS2 level's rows are as they were.
/// </remarks>
internal static class BosLevelSceneLightingNativeState
{
    /// <summary>The lighting row: rules, B and A, the light set, the start-up entries and the census.</summary>
    public const string LightingKind = "bmt.bos.level.lighting";

    /// <summary>The lighting element rows: every drawable element's candidates, slots, colors and bake, paged.</summary>
    public const string LightingElementsKind = "bmt.bos.level.lighting-elements";

    /// <summary>The payload version of both rows.</summary>
    public const int PayloadVersion = 1;

    private static readonly string[] LightColumns =
    [
        "order", "grid", "placement", "placementName", "callName", "depth", "startScript", "record", "recordIndex",
        "position", "color", "colorB", "radius", "radiusB", "dwellMaximum", "dwellMinimum", "lifetime", "normalClamp",
        "group", "cell", "flicker", "disposition"
    ];

    private const string ElementsNote =
        "drawable elements only (water and refused elements have no lighting); candidates are the " +
        "query's list and slots the lights in slots 3, 2, 1 (grid indices of the lighting row's " +
        "lights); pool, lit, alphaChanged and aboveUnit count pool vertices; color is a constant " +
        "element's one Cf; conflicting counts a truecolor bake's texels on a conversion read";

    private const string XboxElementsNote =
        "drawable elements only (water and refused elements have no lighting); candidates are the query's list and " +
        "slots the Xbox's slots 3, 2, 1, 0: the four nearest lights by the element box's center, the nearest first " +
        "(grid indices of the lighting row's lights); pool, lit, alphaChanged and aboveUnit count the mesh record's " +
        "vertices; color is a constant element's one Cf on the PS2 scale (256 V); conflicting counts a truecolor " +
        "bake's texels on a conversion read";

    private static readonly string[] ElementColumns =
    [
        "index", "flags", "candidates", "slots", "pool", "lit", "alphaChanged", "aboveUnit", "constant", "color",
        "minimum", "maximum", "bake", "conflicting", "note"
    ];

    /// <summary>The rows, in order.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <returns>The lighting row, then the element rows.</returns>
    public static List<SceneNativeState> All(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        var rows = new List<SceneNativeState> { Lighting(inputs, world) };
        rows.AddRange(Elements(inputs, world));
        return rows;
    }

    private static SceneNativeState Lighting(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        var lighting = world.Lighting;
        var set = lighting.Set;
        var xbox = lighting.Chain == BosLevelSceneLightChain.Xbox;
        var rules = xbox
            ? new JsonArray(
                Rule(BosLevelSceneFormat.XboxLightingRuleId, BosLevelSceneFormat.XboxLightingRule, false),
                Rule(BosLevelSceneFormat.XboxLightingPrecisionRuleId, BosLevelSceneFormat.XboxLightingPrecisionRule,
                    true),
                Rule(BosLevelSceneFormat.LightSetRuleId, BosLevelSceneFormat.LightSetRule, false),
                Rule(BosLevelSceneFormat.LightBakeRuleId, BosLevelSceneFormat.LightBakeRule, false),
                Rule(BosLevelSceneFormat.LightingRuleId, BosLevelSceneFormat.LightingRule, true))
            : new JsonArray(
                Rule(BosLevelSceneFormat.VertexLightRuleId, BosLevelSceneFormat.VertexLightRule, false),
                Rule(BosLevelSceneFormat.LightSetRuleId, BosLevelSceneFormat.LightSetRule, false),
                Rule(BosLevelSceneFormat.LightBakeRuleId, BosLevelSceneFormat.LightBakeRule, false),
                Rule(BosLevelSceneFormat.LightingRuleId, BosLevelSceneFormat.LightingRule, true));

        var grid = new Dictionary<int, int>();
        for (var i = 0; i < set.Kept.Count; i++)
        {
            grid[set.Kept[i].Order] = i;
        }

        var lights = new JsonArray();
        foreach (var light in set.Lights)
        {
            lights.Add((JsonNode)LightRow(light, grid.TryGetValue(light.Order, out var index) ? index : null));
        }

        var dispositions = new JsonObject();
        foreach (var disposition in Enum.GetValues<BosWorldLightDisposition>())
        {
            dispositions[disposition.ToString()] = set.Lights.Count(light => light.Disposition == disposition);
        }

        var payload = new JsonObject
        {
            ["platform"] = inputs.Level.Platform.ToString(),
            ["rules"] = rules,
            ["base"] = Color(lighting.Base),
            ["baseNote"] = "B: the first-visit start state's R, G, B and the level's Af (" +
                           BosLevelSceneFormat.AmbientRuleId + ")",
            ["ambient"] = new JsonArray(lighting.Ambient.Red, lighting.Ambient.Green, lighting.Ambient.Blue),
            ["ambientNote"] = xbox
                ? "A: the level record's +0xC0..+0xC2; the Xbox chain has no ambient slot (builder 0x00074DE0), so A " +
                  "reaches no Xbox vertex"
                : "A: the level record's +0xC0..+0xC2, the world ambient slot charDirectional_LightD writes " +
                  "(0x001511B0..0x00151238), alpha 0",
            ["unlit"] = Color(lighting.Unlit),
            ["arithmetic"] = lighting.Arithmetic.ToString(),
            ["arithmeticNote"] = xbox
                ? "the Xbox's query, frame and world.xvu in float32 rounding to nearest (x86 and NV2A; Assumed, " +
                  BosLevelSceneFormat.XboxLightingPrecisionRuleId + ")"
                : "the EE half (the query's p + r and p - r, the builder's L', R'^2 and k); VU1 always " +
                  "rounds toward zero",
            ["lightColumns"] = Columns(LightColumns),
            ["lights"] = lights,
            ["dispositions"] = dispositions,
            ["misses"] = set.Misses,
            ["specials"] = set.Specials,
            ["shortRecords"] = set.ShortRecords,
            ["tooDeep"] = set.TooDeep,
            ["startLight"] = set.StartLight is { } start
                ? new JsonObject
                {
                    ["longName"] = start.LongName,
                    ["record"] = start.RecordName,
                    ["x"] = start.X,
                    ["y"] = start.Y,
                    ["groundOffset"] = start.GroundOffset,
                    ["ground"] = set.StartGround,
                    ["evidence"] = start.Evidence
                }
                : null,
            ["startHide"] = set.StartHide is { } hide
                ? new JsonObject
                {
                    ["longName"] = hide.LongName,
                    ["callNames"] = Columns([.. hide.CallNames]),
                    ["evidence"] = hide.Evidence
                }
                : null,
            ["census"] = Census(lighting, xbox),
            ["bake"] = Bake(world)
        };
        return Row(LightingKind, payload);
    }

    private static JsonArray LightRow(BosWorldLight light, int? grid)
    {
        var origin = light.Origin;
        return new JsonArray(
            light.Order,
            grid,
            origin.Placement,
            origin.PlacementName,
            origin.CallName,
            origin.Depth,
            origin.StartScript,
            Hex(light.RecordKey),
            origin.RecordIndex,
            new JsonArray(light.X, light.Y, light.Z),
            new JsonArray(light.Red, light.Green, light.Blue, light.Alpha),
            new JsonArray((byte)light.ColorB, (byte)(light.ColorB >> 8), (byte)(light.ColorB >> 16),
                (byte)(light.ColorB >> 24)),
            light.Radius,
            light.RadiusB,
            light.DwellMaximum,
            light.DwellMinimum,
            light.Lifetime,
            light.NormalClamp,
            (int)light.Group,
            light.Cell is { } cell ? new JsonArray(cell.X, cell.Y) : null,
            light.Flicker.ToString(),
            light.Disposition.ToString());
    }

    private static JsonObject Census(BosLevelSceneLighting lighting)
    {
        return new JsonObject
        {
            ["elements"] = lighting.Elements,
            ["poolVertices"] = lighting.PoolVertices,
            ["litVertices"] = lighting.LitVertices,
            ["aboveUnitVertices"] = lighting.AboveUnitVertices,
            ["alphaVertices"] = lighting.AlphaVertices,
            ["candidateElements"] = lighting.CandidateElements,
            ["litElements"] = lighting.LitElements,
            ["constantElements"] = lighting.ConstantElements,
            ["moreThanThree"] = lighting.MoreThanThree,
            ["maximumCandidates"] = lighting.MaximumCandidates,
            ["endedByNormalClamp"] = lighting.EndedByNormalClamp,
            ["unlightable"] = lighting.Unlightable,
            ["note"] = "over the drawable elements' pool vertices (every position a batch or mesh record holds, used or " +
                       "not): lit = not the unlit color; constant = every pool vertex one color (palette bake)"
        };
    }

    /// <summary>The census, with the Xbox chain's count of elements listing more than its four slots.</summary>
    private static JsonObject Census(BosLevelSceneLighting lighting, bool xbox)
    {
        var census = Census(lighting);
        if (xbox)
        {
            census["moreThanFour"] = lighting.MoreThanFour;
        }

        return census;
    }

    private static JsonObject Bake(BosLevelSceneWorldResult world)
    {
        var kinds = new JsonObject();
        foreach (var kind in Enum.GetValues<BosLevelSceneLightBakeKind>())
        {
            if (kind != BosLevelSceneLightBakeKind.None)
            {
                kinds[kind.ToString()] = world.Elements.Count(outcome => outcome.IsDrawn && outcome.LightBake == kind);
            }
        }

        var statistics = world.Elements.Select(static outcome => outcome.Texture?.BakeStatistics)
            .Where(static bake => bake is { Images: > 0 }).Select(static bake => bake!).ToList();
        kinds["texelImages"] = statistics.Sum(static bake => bake.Images);
        kinds["inside"] = statistics.Sum(static bake => bake.Inside);
        kinds["extended"] = statistics.Sum(static bake => bake.Extended);
        kinds["unreached"] = statistics.Sum(static bake => bake.Unreached);
        kinds["conflicting"] = statistics.Sum(static bake => bake.Conflicting);
        kinds["degenerateTriangles"] = statistics.Sum(static bake => bake.DegenerateTriangles);
        kinds["note"] = "drawn elements per bake; the texel counts are a conversion read's truecolor bakes (an " +
                        "inspection read bakes nothing): inside a triangle, extended from one within a texel, unreached " +
                        "(the unlit color), conflicting (two triangles, two colors; the first kept)";
        return kinds;
    }

    private static IEnumerable<SceneNativeState> Elements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        var elements = inputs.Level.World.Elements;
        for (var first = 0; first < elements.Count || first == 0; first += BosLevelSceneNativeState.ElementPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(elements.Count, first + BosLevelSceneNativeState.ElementPage);
            for (var i = first; i < last; i++)
            {
                if (world.Elements[i].Light is { } light)
                {
                    rows.Add((JsonNode)ElementRow(elements[i], world.Elements[i], light));
                }
            }

            yield return Row(LightingElementsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = elements.Count,
                ["columns"] = Columns(ElementColumns),
                ["note"] = world.Lighting.Chain == BosLevelSceneLightChain.Xbox ? XboxElementsNote : ElementsNote,
                ["elements"] = rows
            });
        }
    }

    private static JsonArray ElementRow(BosWorldElement element, BosLevelSceneElementOutcome outcome,
        BosLevelSceneElementLight light)
    {
        var slots = new JsonArray();
        foreach (var slot in light.Slots)
        {
            slots.Add((JsonNode?)slot);
        }

        return new JsonArray(
            element.Index,
            Hex(element.Flags),
            new JsonArray(light.Candidates.Select(static index => (JsonNode?)index).ToArray()),
            slots,
            light.Colors.Length,
            light.Lit,
            light.AlphaChanged,
            light.AboveUnit,
            light.IsConstant,
            light.IsConstant ? Color(light.Constant) : null,
            Color(light.Minimum),
            Color(light.Maximum),
            outcome.LightBake.ToString(),
            outcome.Texture?.BakeStatistics is { Images: > 0 } bake ? bake.Conflicting : null,
            light.Note);
    }

    private static JsonObject Rule(string id, string text, bool assumed)
    {
        return new JsonObject
        {
            ["id"] = id,
            ["provenance"] = assumed
                ? nameof(SceneValueProvenance.Assumed)
                : nameof(SceneValueProvenance.ReverseEngineered),
            ["text"] = text
        };
    }

    private static JsonArray Color(BosWorldVertexColor color)
    {
        return new JsonArray(color.Red, color.Green, color.Blue, color.Alpha);
    }

    private static JsonArray Columns(string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
            payload.ToJsonString());
    }

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static string Hex(ushort value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X4}");
    }
}
