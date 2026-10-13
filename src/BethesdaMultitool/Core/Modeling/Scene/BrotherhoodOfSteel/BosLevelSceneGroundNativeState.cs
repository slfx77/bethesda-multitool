using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The collision layer's native rows (BoS level plan, slice S7, "highest-match semantics kept in native rows"), added
///     after the object rows only when the level has a ground record: <see cref="GroundKind" />, the rules, the ground cell
///     grid and its lists, every patch with its terraces and composed mesh, and the totals; <see cref="RecordsKind" />,
///     every ground record with its stored fields, outcome and composed node, paged; <see cref="PlacementsKind" />, the
///     point query's answer under every placement and every record it matched there, so the highest-match choice the
///     geometry cannot show stays inspectable, paged. Node, mesh and material indices are the composed document's. No raw
///     bytes: the ground tables lie in the world section, which the world row retains with full native detail.
/// </summary>
internal static class BosLevelSceneGroundNativeState
{
    /// <summary>The ground row: rules, grid, cell lists, patches, materials and totals.</summary>
    public const string GroundKind = "bmt.bos.level.ground";

    /// <summary>The ground record rows, paged.</summary>
    public const string RecordsKind = "bmt.bos.level.ground-records";

    /// <summary>The placements' ground rows, paged.</summary>
    public const string PlacementsKind = "bmt.bos.level.ground-placements";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Records per record row.</summary>
    public const int RecordPage = 1024;

    /// <summary>Placements per placement row.</summary>
    public const int PlacementPage = 512;

    private static readonly string[] PatchColumns =
    [
        "offset", "x0", "y0", "width", "height", "word10", "word12", "lowest", "highest", "walkableSamples",
        "obstructionSamples", "floorSearchSkipSamples", "bothFlagBits", "rectangles", "vertices", "triangles", "mesh",
        "drawnBy", "problem"
    ];

    private static readonly string[] RecordColumns =
    [
        "index", "outcome", "node", "patch", "flags", "rectangle", "origin", "base", "cosineSine", "determinant",
        "frameScale", "lists", "extentPastRectangle", "samplesOutsideRectangle", "reason"
    ];

    private static readonly string[] PlacementColumns =
        ["placement", "name", "position", "cell", "ground", "groundToNearest", "matches"];

    /// <summary>The rows, or none when the level has no ground record.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="ground">The collision layer's build.</param>
    /// <param name="composed">The composition (its ground map gives the composed indices).</param>
    /// <param name="cancellationToken">Cancels the point queries.</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> All(BosLevelSceneInputs inputs, BosLevelSceneGroundResult ground,
        ModelCompositionResult composed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(composed);
        var rows = new List<SceneNativeState>();
        if (ground.IsEmpty)
        {
            return rows;
        }

        var map = composed.Placements.FirstOrDefault(static candidate =>
            string.Equals(candidate.Placement.Identity, BosLevelSceneComposition.GroundIdentity, StringComparison.Ordinal));
        rows.Add(Ground(inputs, ground, map));
        for (var first = 0; first < ground.Records.Count; first += RecordPage)
        {
            var entries = new JsonArray();
            var last = Math.Min(ground.Records.Count, first + RecordPage);
            for (var i = first; i < last; i++)
            {
                entries.Add((JsonNode)RecordRow(ground.Records[i], map));
            }

            rows.Add(Row(RecordsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = ground.Records.Count,
                ["columns"] = Columns(RecordColumns),
                ["records"] = entries
            }));
        }

        rows.AddRange(Placements(inputs, cancellationToken));
        return rows;
    }

    private static SceneNativeState Ground(BosLevelSceneInputs inputs, BosLevelSceneGroundResult ground,
        ModelCompositionMap? map)
    {
        var world = inputs.Level.World;
        var header = world.Header;
        var cells = new JsonArray();
        for (var cell = 0; cell < world.Ground.CellLists.Count; cell++)
        {
            var list = world.Ground.CellLists[cell];
            if (list.Count > 0)
            {
                cells.Add((JsonNode)new JsonArray(cell, cell % header.GroundColumns, cell / header.GroundColumns,
                    new JsonArray(list.Select(static index => (JsonNode?)(int)index).ToArray())));
            }
        }

        var patches = new JsonArray();
        foreach (var patch in ground.Patches)
        {
            var stored = patch.Patch;
            patches.Add((JsonNode)new JsonArray(stored.Offset, stored.X0, stored.Y0, stored.Width, stored.Height,
                stored.Word10, stored.Word12, patch.LowestHeight, patch.HighestHeight, patch.Samples[0], patch.Samples[1],
                patch.Samples[2], patch.BothFlagBits,
                new JsonArray(patch.Rectangles.Select(static count => (JsonNode?)count).ToArray()), patch.Vertices,
                patch.Triangles, patch.Mesh is { } mesh && map is not null ? map.MeshOffset + mesh : (int?)null,
                patch.DrawnBy, patch.Problem));
        }

        var materials = new JsonArray();
        for (var i = 0; i < ground.Materials.Count; i++)
        {
            materials.Add((JsonNode)new JsonArray(map is null ? (int?)null : map.MaterialOffset + i,
                ground.Materials[i].ToString(), BosLevelSceneGround.MaterialName(ground.Materials[i])));
        }

        var drawn = ground.Drawn.ToList();
        var kinds = ground.Records.GroupBy(static record => record.Kind)
            .ToDictionary(static group => group.Key.ToString(), static group => group.Count());
        return Row(GroundKind, new JsonObject
        {
            ["ruleId"] = BosLevelSceneFormat.GroundRuleId,
            ["rule"] = BosLevelSceneFormat.GroundRule,
            ["queryRuleId"] = BosLevelSceneFormat.GroundQueryRuleId,
            ["queryRule"] = BosLevelSceneFormat.GroundQueryRule,
            ["extentRuleId"] = BosLevelSceneFormat.GroundExtentRuleId,
            ["extentRule"] = BosLevelSceneFormat.GroundExtentRule,
            ["layer"] = SceneLayerKinds.LayerId(SceneLayerKinds.Collision),
            ["root"] = map?.NodeOffset,
            ["grid"] = new JsonObject
            {
                ["origin"] = new JsonArray(header.GroundOriginX, header.GroundOriginY),
                ["columns"] = header.GroundColumns,
                ["rows"] = header.GroundRows,
                ["cellSize"] = BosGroundQuery.CellSize,
                ["note"] = "cell index row x columns + column; column floor(x x 0.00625f) - origin x, row likewise " +
                           "(the point query); the collision layer draws every record whole, so the grid is not geometry"
            },
            ["cellListColumns"] = Columns("cell", "column", "row", "records"),
            ["cellLists"] = cells,
            ["patchColumns"] = Columns(PatchColumns),
            ["patches"] = patches,
            ["materialColumns"] = Columns("material", "class", "name"),
            ["materials"] = materials,
            ["totals"] = new JsonObject
            {
                ["records"] = ground.Records.Count,
                ["outcomes"] = new JsonObject(kinds.Select(static pair =>
                    new KeyValuePair<string, JsonNode?>(pair.Key, pair.Value))),
                ["mirrored"] = drawn.Count(static record => record.Determinant < 0),
                ["pastRectangle"] = drawn.Count(static record => record.ExtentPastRectangle > 0),
                ["samplesOutsideRectangle"] = drawn.Sum(static record => (long)record.SamplesOutsideRectangle),
                ["patchesBuilt"] = ground.Patches.Count(static patch => patch.Mesh is not null),
                ["rectangles"] = ground.Patches.Where(static patch => patch.Mesh is not null)
                    .Sum(static patch => (long)patch.Rectangles.Sum()),
                ["vertices"] = ground.GroundVertices,
                ["triangles"] = ground.GroundTriangles,
                ["levelVertices"] = ground.Vertices,
                ["note"] = string.Create(CultureInfo.InvariantCulture,
                    $"levelVertices is the world's, the drawn objects' and the built patch meshes' together, charged to " +
                    $"the level's {BosLevelSceneFormat.MaximumVertices}-vertex budget")
            }
        });
    }

    private static JsonArray RecordRow(BosLevelSceneGroundRecord outcome, ModelCompositionMap? map)
    {
        var record = outcome.Record;
        return new JsonArray(
            record.Index,
            outcome.Kind.ToString(),
            outcome.Node is { } node && map is not null ? map.NodeOffset + node : (int?)null,
            record.PatchOffset,
            Hex(record.Flags),
            new JsonArray(record.X0, record.Y0, record.X1, record.Y1),
            new JsonArray(record.OriginX, record.OriginY),
            record.BaseHeight,
            new JsonArray(record.Cosine, record.Sine),
            outcome.Determinant,
            outcome.FrameScale,
            outcome.Lists,
            outcome.ExtentPastRectangle,
            outcome.SamplesOutsideRectangle,
            outcome.Reason);
    }

    private static IEnumerable<SceneNativeState> Placements(BosLevelSceneInputs inputs,
        CancellationToken cancellationToken)
    {
        if (inputs.Placements is not { } list)
        {
            yield break;
        }

        var world = inputs.Level.World;
        var entries = list.Entries;
        for (var first = 0; first < entries.Count; first += PlacementPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(entries.Count, first + PlacementPage);
            for (var i = first; i < last; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add((JsonNode)PlacementRow(world, entries[i]));
            }

            yield return Row(PlacementsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = entries.Count,
                ["columns"] = Columns(PlacementColumns),
                ["note"] = "ground is the point query's answer at the placement's x, y (" +
                           BosLevelSceneFormat.GroundQueryRuleId + ": the highest match, every float32 result rounded " +
                           "toward zero as the EE FPU rounds), null where no record answers (the engine's 0.0); " +
                           "groundToNearest the same query in IEEE rounding to nearest; matches every record of the " +
                           "cell that answers, as [record, height], in the cell list's order; for the three light " +
                           "names x, y, z are a color or a direction, so their ground means nothing",
                ["placements"] = rows
            });
        }
    }

    private static JsonArray PlacementRow(BosWorldFile world, BosPlacement placement)
    {
        var matches = BosGroundQuery.Matches(world, placement.X, placement.Y);
        var cell = BosGroundQuery.TryCell(world.Header, placement.X, placement.Y, BosGroundArithmetic.TowardZero,
            out var column, out var row)
            ? new JsonArray(column, row)
            : null;
        return new JsonArray(
            placement.Index,
            placement.Name,
            new JsonArray(placement.X, placement.Y, placement.Z),
            cell,
            BosGroundQuery.Highest(matches),
            BosGroundQuery.Highest(world, placement.X, placement.Y, BosGroundArithmetic.ToNearest),
            new JsonArray(matches.Select(static match => (JsonNode?)new JsonArray(match.Record, match.Height))
                .ToArray()));
    }

    private static SceneElementRef Document => new(SceneElementKind.Document);

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(Document, kind, PayloadVersion, payload.ToJsonString());
    }

    private static JsonArray Columns(params string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static string Hex(ushort value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X4}");
    }
}
