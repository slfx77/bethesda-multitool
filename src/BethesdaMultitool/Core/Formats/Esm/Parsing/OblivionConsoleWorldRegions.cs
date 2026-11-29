using System.Buffers.Binary;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Utilities;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     An empty TOFT record outside TOFT data, as <see cref="EsmTes4RecordWalker" /> passes over it: the record's file
///     offset and the FormID word it stores.
/// </summary>
internal readonly record struct ToftMarker(long Offset, uint Target);

/// <summary>
///     The Oblivion Xbox 360 master's exterior blocks, tied back to their worldspaces. The console master (2006-2-13,
///     little-endian, 20-byte headers) moved every exterior block (type 4) out of its world's World Children group
///     (type 1) to the TOP LEVEL of the file, after the last type-0 group, and left an EMPTY TOFT record where the
///     moved content was; that record's FormID word is the file offset of the first top-level group moved. No
///     subrecord of CELL, LAND or REFR names the world, and a block's label is a grid, so only this pointer ties a
///     block to its world.
///     <para>
///         Measured 2026-11-29 on the console master (SHA-256 ecaa3ad3...) against the Steam master (a26e21ea...)
///         by read-only scripts (TestOutput/matrix-plan-20261116/OB-X360-TOFT/measure and tools): 16,027 TOFT
///         records, 2 at the top level (one holding 6,005 INFO response halves, one empty end marker) and 16,025
///         inside a group, every one of those empty. 14,397 sit in topic groups and point at an INFO, never a group;
///         the other 1,628 each point at a top-level GRUP (1,628 of 1,628): 1,571 in an interior cell's children
///         (their regions are that cell's moved type-9 and type-10 groups), 52 in a world's persistent cell children
///         and 5 directly in a world's children. A world region is one to twenty-two type-4 blocks, twice after the
///         persistent cell's own type-9 group. Linked this way, all 28,570 exterior cells and 27,316 LAND take the
///         world Steam gives the same FormID (0 disagree), and each of the 57 console worlds holds exactly Steam's
///         exterior CELL and LAND counts. Near misses: the previous or the next marker's world agree on 0 cells,
///         Tamriel for every block on 14,686.
///     </para>
///     <para>
///         The rule (Oblivion only): a boundary is an empty TOFT record inside a top-level group whose FormID word
///         is the offset of a TOP-LEVEL group. Sorted by target (a repeated target keeps the first), boundary k
///         covers the top-level groups from its target to the next boundary's target, or to the end of the last
///         top-level group. When the marker lies inside a type-1 group and those groups are contiguous and every one
///         is of type 4, 6, 8, 9 or 10, the region is that world's children: a synthetic type-1 interval labelled with
///         the world, exactly as if it sat inside the World Children group, where Steam stores it. Anything else (a
///         topic marker, a pointer into a group or to a nested group, a region holding a type 0, 1, 2, 3, 5 or 7
///         group, an interior cell's marker) is no region, and its cells read as before. The regions are whole
///         top-level groups of cell types, so they never overlap a real World Children group. New Vegas, Fallout 3
///         and Skyrim console masters move whole type-1 groups, whose own label already names the world.
///     </para>
/// </summary>
internal static class OblivionConsoleWorldRegions
{
    /// <summary>
    ///     The World Children regions of an Oblivion plugin's moved top-level blocks (the class summary gives the
    ///     rule), each a synthetic type-1 <see cref="GrupHeaderInfo" /> whose label is its world's FormID; empty for
    ///     every other game and for a plugin without such a marker (every PC master).
    /// </summary>
    internal static IReadOnlyList<GrupHeaderInfo> Build(IReadOnlyList<ToftMarker> markers,
        IReadOnlyList<GrupHeaderInfo> groups, BethesdaGame game)
    {
        if (game != BethesdaGame.Oblivion || markers.Count == 0 || groups.Count == 0)
        {
            return [];
        }

        var topLevel = TopLevelGroups(groups);
        var topLevelIndex = new Dictionary<long, int>(topLevel.Count);
        for (var i = 0; i < topLevel.Count; i++)
        {
            topLevelIndex.TryAdd(topLevel[i].Offset, i);
        }

        var topLevelMap = new SortedIntervalMap([.. topLevel]);
        var worldMap = new SortedIntervalMap(groups.Where(g => g.GroupType == 1).ToList());
        var boundaries = new List<ToftMarker>();
        var notTopLevelGroup = 0;
        var outsideEveryGroup = 0;
        foreach (var marker in markers)
        {
            if (!topLevelIndex.ContainsKey(marker.Target))
            {
                notTopLevelGroup++;
            }
            else if (topLevelMap.FindContainingInterval(marker.Offset) < 0)
            {
                outsideEveryGroup++;
            }
            else
            {
                boundaries.Add(marker);
            }
        }

        var ordered = boundaries.OrderBy(b => b.Target).ThenBy(b => b.Offset).ToList();
        var regions = new List<GrupHeaderInfo>();
        var repeatedTarget = 0;
        var outsideWorld = 0;
        var shapeOrGap = 0;
        for (var k = 0; k < ordered.Count; k++)
        {
            var marker = ordered[k];
            if (k > 0 && ordered[k - 1].Target == marker.Target)
            {
                repeatedTarget++;
                continue;
            }

            var next = k + 1;
            while (next < ordered.Count && ordered[next].Target == marker.Target)
            {
                next++;
            }

            var stop = next < ordered.Count ? ordered[next].Target : long.MaxValue;
            var world = worldMap.FindContainingInterval(marker.Offset);
            if (world < 0)
            {
                outsideWorld++;
                continue;
            }

            if (RegionEnd(topLevel, topLevelIndex[marker.Target], stop) is not { } end ||
                end - marker.Target > uint.MaxValue)
            {
                shapeOrGap++;
                continue;
            }

            var label = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(label, worldMap.GetLabelAsFormId(world));
            regions.Add(new GrupHeaderInfo
            {
                Offset = marker.Target,
                GroupSize = (uint)(end - marker.Target),
                GroupType = 1,
                Label = label
            });
        }

        Logger.Instance.Debug($"[ESM] Oblivion console world regions: {markers.Count:N0} empty TOFT records, " +
                              $"{ordered.Count - repeatedTarget:N0} boundaries, {regions.Count:N0} world regions; " +
                              $"not a top-level group {notTopLevelGroup:N0}, outside every group " +
                              $"{outsideEveryGroup:N0}, repeated target {repeatedTarget:N0}, outside a world " +
                              $"{outsideWorld:N0}, wrong shape or a gap {shapeOrGap:N0}");
        return regions;
    }

    /// <summary>
    ///     The World Children intervals of a scan: its type-1 groups and <paramref name="regions" />
    ///     (<see cref="Build" />), in a fresh list (the map sorts its list in place).
    /// </summary>
    internal static SortedIntervalMap WorldChildren(IEnumerable<GrupHeaderInfo> groups,
        IReadOnlyList<GrupHeaderInfo> regions)
    {
        var worlds = groups.Where(g => g.GroupType == 1).ToList();
        worlds.AddRange(regions);
        return new SortedIntervalMap(worlds);
    }

    /// <summary>
    ///     The groups no other group encloses, in offset order: a stack of the open groups' ends over every group
    ///     sorted by offset.
    /// </summary>
    private static List<GrupHeaderInfo> TopLevelGroups(IReadOnlyList<GrupHeaderInfo> groups)
    {
        var topLevel = new List<GrupHeaderInfo>();
        var openEnds = new Stack<long>();
        foreach (var group in groups.OrderBy(g => g.Offset))
        {
            while (openEnds.Count > 0 && openEnds.Peek() <= group.Offset)
            {
                openEnds.Pop();
            }

            if (openEnds.Count == 0)
            {
                topLevel.Add(group);
            }

            openEnds.Push(group.Offset + group.GroupSize);
        }

        return topLevel;
    }

    /// <summary>
    ///     The end of the region that starts at top-level group <paramref name="first" /> and runs to
    ///     <paramref name="stop" />, or null unless its groups are contiguous and each is of a cell's group types
    ///     (4 Exterior Block, 6 Cell Children, 8, 9 and 10 the cell's persistent, temporary and distant children).
    /// </summary>
    private static long? RegionEnd(List<GrupHeaderInfo> topLevel, int first, long stop)
    {
        var end = topLevel[first].Offset;
        for (var i = first; i < topLevel.Count && topLevel[i].Offset < stop; i++)
        {
            var group = topLevel[i];
            if (group.Offset != end || group.GroupType is not (4 or 6 or 8 or 9 or 10))
            {
                return null;
            }

            end = group.Offset + group.GroupSize;
        }

        return end;
    }
}
