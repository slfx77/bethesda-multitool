using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The source census of a level (BoS level plan, slice S4, "coverage"), each element classified once: every record of
///     the level <c>.DDF</c>, every region of the world section's region census, every world element, every texture
///     descriptor of the pack and every placement-list entry.
/// </summary>
/// <remarks>
///     <para>
///         Typed: the level record; the world header, the element array, the texture cell table and every PS2 VIF packet,
///         or Xbox mesh record with its vertex block and index buffer, a drawn element uses; every drawn element
///         (textured, untextured or water); every descriptor a drawn element binds
///         to an image; every placement that is a position (a marker node). NativeOnly, with the row that keeps it:
///         every other record (the level row, raw with full native detail); the region at <c>0xB8</c>, the shadow mask,
///         the automap, the neighbour mask and the groups (the world row); the kd-tree (a culling structure, summarized in
///         the world row); the ground tables (walkable heights, re-classified by <see cref="BosLevelSceneGroundCoverage" />,
///         which types the patches and records the collision layer draws); the water
///         records (the water row; the quad comes from the element's bounds); a refused element; a descriptor no drawn
///         element binds; a light, unresolved or unnamed placement. Nothing is Dropped.
///     </para>
///     <para>
///         Measured (scripts/census_coverage.py): the largest PS2 census is LAB_2B's 10,188 elements (Shared admits
///         65,536 per source); over the 54 worlds 40,763 records, 64,266 regions, 81,291 elements, 79,449 descriptors and
///         33,645 placements. An Xbox world adds three regions per distinct mesh record (the record, its vertex block, its
///         index buffer) where a PS2 world has one per packet; the largest Xbox world, MILL_3, has 3,176 elements.
///     </para>
/// </remarks>
internal static class BosLevelSceneCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "the level .DDF's record directory (record:<index>, spec 1); the world section's region census, one region per " +
        "distinct payload, patch and cell list and one per table, empty tables left out (world:<kind>@<offset>, spec " +
        "3.2); the world's element array (element:<index>, spec 4); every descriptor of every texture-pack chunk " +
        "(descriptor:<cell>@<offset>, spec 9.3); every placement-list entry (placement:<index>, spec 14)";

    private const string LevelRow =
        "kept in " + BosLevelSceneNativeState.LevelKind + " (the .DDF's raw bytes with full native detail)";

    private const string WorldRow =
        "kept in " + BosLevelSceneNativeState.WorldKind + " (the world section's raw bytes with full native detail)";

    private const string ElementsRow = "kept in " + BosLevelSceneNativeState.ElementsKind;
    private const string GeometryRow = "kept in " + BosLevelSceneNativeState.GeometryKind;
    private const string TexturesRow = "kept in " + BosLevelSceneNativeState.TexturesKind;
    private const string WaterRow = "kept in " + BosLevelSceneNativeState.WaterKind;
    private const string PlacementsRow = "kept in " + BosLevelSceneNativeState.PlacementsKind;

    /// <summary>Builds the census and its classifications.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage Build(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        var elements = new List<ModelSourceElement>();
        var rows = new List<ModelSourceClassification>();
        Records(inputs, elements, rows, cancellationToken);
        Regions(inputs, world, elements, rows, cancellationToken);
        Elements(inputs, world, elements, rows, cancellationToken);
        Descriptors(inputs, world, elements, rows, cancellationToken);
        Placements(inputs, world, elements, rows, cancellationToken);
        return new ModelSourceCoverage(inputs.Reference, CensusEvidence, elements, rows, cancellationToken);
    }

    private static void Records(BosLevelSceneInputs inputs, List<ModelSourceElement> elements,
        List<ModelSourceClassification> rows, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var named = new Dictionary<int, int>();
        if (inputs.Placements is { } list)
        {
            foreach (var placement in list.Entries)
            {
                if (placement.Record is { } record)
                {
                    named[record.Index] = named.GetValueOrDefault(record.Index) + 1;
                }
            }
        }

        foreach (var record in inputs.DataFile.Records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(culture, $"record:{record.Index}");
            var kind = BosDataFile.DescribeType(record.Type) ?? string.Create(culture, $"class {record.Type}");
            elements.Add(new ModelSourceElement(identity, kind));
            if (record.Type == BosLevelRecord.LevelClass)
            {
                rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed));
                continue;
            }

            var reason = named.TryGetValue(record.Index, out var count)
                ? string.Create(culture,
                    $"a record the scene does not interpret ({kind}); {count} placement(s) name it and are markers; {LevelRow}")
                : string.Create(culture, $"a record the scene does not interpret ({kind}); {LevelRow}");
            rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason));
        }
    }

    private static void Regions(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<ModelSourceElement> elements, List<ModelSourceClassification> rows, CancellationToken cancellationToken)
    {
        var payloads = new PayloadUse();
        foreach (var outcome in world.Elements)
        {
            payloads.Add(outcome);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var region in inputs.Level.World.Census.Regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = Unique(seen,
                string.Create(CultureInfo.InvariantCulture, $"world:{region.Kind}@{region.Start}"));
            elements.Add(new ModelSourceElement(identity, Kind(region.Kind)));
            var reason = RegionReason(region, payloads);
            rows.Add(reason is null
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason));
        }
    }

    /// <summary>Why a region is native only, or null when it is typed.</summary>
    private static string? RegionReason(BosWorldRegion region, PayloadUse payloads)
    {
        var payload = region.Kind switch
        {
            BosWorldRegionKind.Ps2Packet => "a VIF packet",
            BosWorldRegionKind.XboxMeshRecord => "an Xbox mesh record",
            BosWorldRegionKind.XboxVertexBlock => "an Xbox vertex block",
            BosWorldRegionKind.XboxIndexBuffer => "an Xbox index buffer",
            _ => null
        };
        if (payload is not null)
        {
            if (payloads.IsDrawn(region))
            {
                return null;
            }

            var why = payloads.Refusal(region) ?? "named by no drawable element";
            return string.Create(CultureInfo.InvariantCulture, $"{payload} no drawn element uses ({why}); {GeometryRow}");
        }

        return region.Kind switch
        {
            BosWorldRegionKind.Header or BosWorldRegionKind.Elements or BosWorldRegionKind.TextureCellTable => null,
            BosWorldRegionKind.WaterRecord =>
                "a water record (neighbour links, a runtime word, a debug block; spec 10): the quad is built from the " +
                "element's bounds; " + WaterRow,
            BosWorldRegionKind.KdTree => "the culling kd-tree (spec 11): summarized, not drawn; " + WorldRow,
            BosWorldRegionKind.GroundPatch or BosWorldRegionKind.GroundRecords or BosWorldRegionKind.GroundCellList
                or BosWorldRegionKind.GroundCellTable =>
                "walkable height data (spec 12), the collision layer's source, classified by the ground census; " +
                WorldRow,
            BosWorldRegionKind.RegionB8 => "the region at 0xB8 (spec 13.3, not established); " + WorldRow,
            BosWorldRegionKind.ShadowMask => "the shadow mask (spec 13.1); " + WorldRow,
            BosWorldRegionKind.Automap => "the automap texture (spec 13.4, not decoded); " + WorldRow,
            BosWorldRegionKind.NeighbourMask or BosWorldRegionKind.Groups => "a table the scene does not interpret; " +
                WorldRow,
            _ => "a region the scene does not interpret; " + WorldRow
        };
    }

    private static string Kind(BosWorldRegionKind kind)
    {
        return kind switch
        {
            BosWorldRegionKind.Header => "world header",
            BosWorldRegionKind.RegionB8 => "region at 0xB8",
            BosWorldRegionKind.NeighbourMask => "neighbour mask",
            BosWorldRegionKind.ShadowMask => "shadow mask",
            BosWorldRegionKind.Automap => "automap",
            BosWorldRegionKind.GroundPatch => "ground patch",
            BosWorldRegionKind.GroundRecords => "ground records",
            BosWorldRegionKind.GroundCellList => "ground cell list",
            BosWorldRegionKind.GroundCellTable => "ground cell table",
            BosWorldRegionKind.KdTree => "kd-tree",
            BosWorldRegionKind.Elements => "element array",
            BosWorldRegionKind.Groups => "element groups",
            BosWorldRegionKind.Ps2Packet => "PS2 VIF packet",
            BosWorldRegionKind.XboxMeshRecord => "Xbox mesh record",
            BosWorldRegionKind.XboxVertexBlock => "Xbox vertex block",
            BosWorldRegionKind.XboxIndexBuffer => "Xbox index buffer",
            BosWorldRegionKind.WaterRecord => "water record",
            BosWorldRegionKind.TextureCellTable => "texture cell table",
            _ => kind.ToString()
        };
    }

    private static void Elements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<ModelSourceElement> elements, List<ModelSourceClassification> rows, CancellationToken cancellationToken)
    {
        foreach (var element in inputs.Level.World.Elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"element:{element.Index}");
            elements.Add(new ModelSourceElement(identity, element.IsWater ? "water element" : "world element"));
            var outcome = world.Elements[element.Index];
            rows.Add(outcome.IsDrawn
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                    (outcome.Reason ?? "refused") + "; " + ElementsRow));
        }
    }

    private static void Descriptors(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<ModelSourceElement> elements, List<ModelSourceClassification> rows, CancellationToken cancellationToken)
    {
        if (inputs.Pack is not { } pack)
        {
            elements.Add(new ModelSourceElement("pack", "texture pack"));
            rows.Add(new ModelSourceClassification("pack", ModelSourceCoverageKind.NativeOnly,
                "the texture pack is not read (" + (inputs.PackProblem ?? "not located") + "); every element is " +
                "untextured; " + TexturesRow));
            return;
        }

        var bound = new HashSet<(int Cell, int Offset)>();
        var unbound = new Dictionary<(int Cell, int Offset), string>();
        foreach (var outcome in world.Elements)
        {
            if (outcome.Texture is not { Chunk: { } chunk, Descriptor: { } descriptor } texture)
            {
                continue;
            }

            var key = (chunk.CellNumber, descriptor.Offset);
            if (texture.ImageIndex is not null && outcome.IsDrawn)
            {
                bound.Add(key);
            }
            else
            {
                unbound.TryAdd(key, texture.UntexturedReason ?? outcome.Reason ?? "not drawn");
            }
        }

        foreach (var chunk in pack.Chunks)
        {
            foreach (var descriptor in chunk.Descriptors)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = (chunk.CellNumber, descriptor.Offset);
                var identity = string.Create(CultureInfo.InvariantCulture,
                    $"descriptor:{chunk.CellNumber}@{descriptor.Offset}");
                elements.Add(new ModelSourceElement(identity, "texture descriptor"));
                if (bound.Contains(key))
                {
                    rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed));
                    continue;
                }

                var reason = unbound.TryGetValue(key, out var why)
                    ? "named by elements but not bound to an image (" + why + "); " + TexturesRow
                    : "named by no drawn element; " + TexturesRow;
                rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason));
            }
        }
    }

    private static void Placements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        List<ModelSourceElement> elements, List<ModelSourceClassification> rows, CancellationToken cancellationToken)
    {
        if (inputs.Placements is not { } list)
        {
            elements.Add(new ModelSourceElement("placements", "placement list"));
            rows.Add(new ModelSourceClassification("placements", ModelSourceCoverageKind.NativeOnly,
                "the placement list is not read (" + (inputs.PlacementProblem ?? "not located") + "); no markers; " +
                PlacementsRow));
            return;
        }

        foreach (var placement in list.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"placement:{placement.Index}");
            elements.Add(new ModelSourceElement(identity, PlacementKind(placement.Kind)));
            if (world.PlacementNodes.ContainsKey(placement.Index))
            {
                rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed));
                continue;
            }

            var reason = placement.Kind switch
            {
                BosPlacementKind.Light => "a light (" + placement.Name + "): its x, y, z are a color or a direction, " +
                                          "kept native until Shared's SceneLight; " + PlacementsRow,
                BosPlacementKind.Unresolved => "its name ('" + placement.Name + "') hashes to no record of the level " +
                                               ".DDF, so it is no position; " + PlacementsRow,
                BosPlacementKind.Unnamed => "an entry with no name; " + PlacementsRow,
                _ => "not placed; " + PlacementsRow
            };
            rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason));
        }
    }

    private static string PlacementKind(BosPlacementKind kind)
    {
        return kind switch
        {
            BosPlacementKind.Special => "special placement",
            BosPlacementKind.Light => "light placement",
            BosPlacementKind.Record => "record placement",
            BosPlacementKind.Unresolved => "unresolved placement",
            _ => "unnamed placement"
        };
    }

    /// <summary>
    ///     Which payload regions the drawn elements use: by start offset, a PS2 packet or an Xbox mesh record, and an Xbox
    ///     record's vertex block and index buffer; and the first refusal of a payload no drawn element uses.
    /// </summary>
    private sealed class PayloadUse
    {
        private readonly HashSet<(BosWorldRegionKind Kind, int Start)> _drawn = [];
        private readonly Dictionary<(BosWorldRegionKind Kind, int Start), string> _refused = new();

        public void Add(BosLevelSceneElementOutcome outcome)
        {
            if (outcome.Packet is { } packet)
            {
                Note(BosWorldRegionKind.Ps2Packet, packet.Offset, outcome);
            }

            if (outcome.MeshRecord is { } record)
            {
                Note(BosWorldRegionKind.XboxMeshRecord, record.Offset, outcome);
                Note(BosWorldRegionKind.XboxVertexBlock, record.Record.VertexBlockOffset, outcome);
                Note(BosWorldRegionKind.XboxIndexBuffer, record.Record.IndexBufferOffset, outcome);
            }
        }

        public bool IsDrawn(BosWorldRegion region)
        {
            return _drawn.Contains((region.Kind, region.Start));
        }

        public string? Refusal(BosWorldRegion region)
        {
            return _refused.TryGetValue((region.Kind, region.Start), out var reason) ? reason : null;
        }

        private void Note(BosWorldRegionKind kind, int start, BosLevelSceneElementOutcome outcome)
        {
            if (outcome.IsDrawn)
            {
                _drawn.Add((kind, start));
            }
            else
            {
                _refused.TryAdd((kind, start), outcome.Reason ?? "refused");
            }
        }
    }

    /// <summary>An identity not used yet: <paramref name="identity" />, or it with <c>#2</c>, <c>#3</c> and so on.</summary>
    private static string Unique(HashSet<string> seen, string identity)
    {
        if (seen.Add(identity))
        {
            return identity;
        }

        var n = 1;
        string candidate;
        do
        {
            n++;
            candidate = string.Create(CultureInfo.InvariantCulture, $"{identity}#{n}");
        }
        while (!seen.Add(candidate));

        return candidate;
    }
}
