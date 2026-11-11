// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Projects selected physical placements into bounded renderer cells without changing their source ownership.</summary>
internal static class WorldReferenceCaptureCells
{
    /// <summary>Includes persistent and cross-cell placements by world position; never imports another world or a context halo.</summary>
    internal static Dictionary<(int X, int Y), CellRecord> Select(WorldspaceRecord world, int x, int y,
        int size, CancellationToken token)
    {
        WorldPreviewCommand.ValidateRegion(x, y, size);
        token.ThrowIfCancellationRequested();
        var cells = new Dictionary<(int X, int Y), CellRecord>();
        foreach (var cell in world.Cells)
        {
            token.ThrowIfCancellationRequested();
            if (cell.IsInterior || cell.IsPersistentCell || cell.GridX is not { } gx || cell.GridY is not { } gy ||
                gx < x || gy < y || (long)gx >= (long)x + size || (long)gy >= (long)y + size) { continue; }
            if (!cells.TryAdd((gx, gy), cell with { PlacedObjects = [] }))
            {
                throw new InvalidDataException($"Ambiguous selected object cells at ({gx}, {gy}).");
            }
        }
        var seen = new Dictionary<uint, PlacedReference>();
        foreach (var source in world.Cells)
        {
            token.ThrowIfCancellationRequested();
            if (source.IsInterior) { continue; }
            CellRecord? combinedOwner = null;
            HashSet<uint>? combinedReferences = null;
            if (!source.IsVirtual && !source.IsPersistentCell && source.PlacedObjects.Count != 0 &&
                source.CombinedReferenceFormIds is { Length: > 0 } combinedIds &&
                source.GridX is { } sourceX && source.GridY is { } sourceY &&
                cells.TryGetValue((sourceX, sourceY), out var selectedOwner) && selectedOwner.FormId == source.FormId)
            {
                combinedOwner = selectedOwner;
                combinedReferences = new(combinedIds);
            }
            foreach (var placement in source.PlacedObjects)
            {
                token.ThrowIfCancellationRequested();
                if (!float.IsFinite(placement.X) || !float.IsFinite(placement.Y)) { continue; }
                var gx = Math.Floor((double)placement.X / 4096);
                var gy = Math.Floor((double)placement.Y / 4096);
                if (gx < x || gy < y || gx >= (long)x + size || gy >= (long)y + size) { continue; }
                if (seen.TryGetValue(placement.FormId, out var existing))
                {
                    if (existing != placement) { throw new InvalidDataException($"Conflicting selected placement 0x{placement.FormId:X8}."); }
                    continue;
                }
                seen.Add(placement.FormId, placement);
                // XCRI names art owned by this physical cell. Keep its listed nonpersistent references with
                // that selected owner, after the same position gate; never import an outside owner's art.
                if (!placement.IsPersistent && combinedReferences?.Contains(placement.FormId) == true)
                {
                    combinedOwner!.PlacedObjects.Add(placement);
                    continue;
                }
                var key = ((int)gx, (int)gy);
                if (!cells.TryGetValue(key, out var target))
                {
                    // This is only a render bucket. The original physical reference and source cell stay untouched.
                    target = new CellRecord
                    {
                        FormId = source.FormId, WorldspaceFormId = world.FormId,
                        GridX = key.Item1, GridY = key.Item2, IsVirtual = true, PlacedObjects = []
                    };
                    cells.Add(key, target);
                }
                target.PlacedObjects.Add(placement);
            }
        }
        return cells;
    }
}
