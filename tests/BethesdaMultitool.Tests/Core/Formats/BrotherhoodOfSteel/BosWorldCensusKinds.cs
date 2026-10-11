using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The order of a world's regions as docs/formats/bos-level-worlds.md section 3.2 states it per console, written
///     out from the spec (not from the code under test), and the run-collapsed kind sequence of a census to compare
///     with it. Payloads (packets, mesh records and water records interleave) collapse to <c>Payload</c>, the Xbox
///     index and vertex buffers to <c>XboxBuffer</c>.
/// </summary>
internal static class BosWorldCensusKinds
{
    /// <summary>
    ///     PS2: header, the region at 0xB8, shadow mask, minimap (the automap), ground patches, ground records, cell
    ///     lists, cell table, kd-tree, element array, (empty) groups, VIF packets with the water records interleaved,
    ///     texture cell table.
    /// </summary>
    public const string Ps2Order =
        "Header RegionB8 ShadowMask Automap GroundPatch GroundRecords GroundCellList GroundCellTable KdTree Elements Payload TextureCellTable";

    /// <summary>
    ///     Xbox: header, the region at 0xB8, shadow mask, ground patches, collision records, cell lists, cell table,
    ///     kd-tree, elements, groups, mesh records with water records among them, texture cell table, automap, index and
    ///     vertex buffers.
    /// </summary>
    public const string XboxOrder =
        "Header RegionB8 ShadowMask GroundPatch GroundRecords GroundCellList GroundCellTable KdTree Elements Payload TextureCellTable Automap XboxBuffer";

    /// <summary>The census's region kinds in file order, runs collapsed, space-separated.</summary>
    public static string Collapse(BosWorldRegionCensus census)
    {
        ArgumentNullException.ThrowIfNull(census);
        var labels = new List<string>();
        foreach (var region in census.Regions)
        {
            var label = region.Kind switch
            {
                BosWorldRegionKind.Ps2Packet or BosWorldRegionKind.WaterRecord or BosWorldRegionKind.XboxMeshRecord =>
                    "Payload",
                BosWorldRegionKind.XboxIndexBuffer or BosWorldRegionKind.XboxVertexBlock => "XboxBuffer",
                _ => region.Kind.ToString()
            };

            if (labels.Count == 0 || labels[^1] != label)
            {
                labels.Add(label);
            }
        }

        return string.Join(' ', labels);
    }
}
