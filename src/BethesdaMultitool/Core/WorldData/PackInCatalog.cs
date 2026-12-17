using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The objects of Starfield's pack-ins. A cell lists such a group as one reference without a model; the 3D map
///     takes the group's objects from its storage cell and stands them where the reference is. They are found anew for
///     each cell that is drawn, so the 98,000 placed groups cost nothing until then.
/// </summary>
internal sealed class PackInCatalog
{
    // Starfield.esm nests pack-ins a few deep. The limit only ends a group that holds itself.
    private const int DeepestNesting = 8;

    private const string PivotModel = "StaticCollectionPivotDummy.nif";

    private readonly Dictionary<uint, CellRecord> _storageCells;

    private PackInCatalog(Dictionary<uint, CellRecord> storageCells)
    {
        _storageCells = storageCells;
    }

    /// <summary>The pack-ins of a load, or null when it has none.</summary>
    /// <param name="records">The records of the load.</param>
    internal static PackInCatalog? Build(RecordCollection records)
    {
        if (records.PackInCellFormIds.Count == 0)
        {
            return null;
        }

        var cells = new Dictionary<uint, CellRecord>();
        foreach (var cell in records.Cells)
        {
            cells.TryAdd(cell.FormId, cell);
        }

        var storageCells = new Dictionary<uint, CellRecord>();
        foreach (var (packIn, cellFormId) in records.PackInCellFormIds)
        {
            if (cells.TryGetValue(cellFormId, out var cell))
            {
                storageCells.Add(packIn, cell);
            }
        }

        return storageCells.Count > 0 ? new PackInCatalog(storageCells) : null;
    }

    /// <summary>
    ///     Everything that stands in a cell: its references, with each pack-in replaced by the objects it holds.
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="packIns">The pack-ins of the load, or null when it has none.</param>
    /// <param name="disabled">The references that start disabled through their enable parent, or null.</param>
    /// <returns>Each reference, with its group when it comes from a pack-in.</returns>
    internal static IEnumerable<(PlacedReference Reference, PackInGroup? Group)> Pieces(
        CellRecord cell, PackInCatalog? packIns, IReadOnlyCollection<uint>? disabled)
    {
        return packIns is null
            ? cell.AllPlacements().Select(static reference => (reference, (PackInGroup?)null))
            : packIns.Expand(cell, null, disabled, 0);
    }

    private IEnumerable<(PlacedReference Reference, PackInGroup? Group)> Expand(
        CellRecord cell, PackInGroup? group, IReadOnlyCollection<uint>? disabled, int depth)
    {
        foreach (var reference in cell.AllPlacements())
        {
            if (!_storageCells.TryGetValue(reference.BaseFormId, out var storage))
            {
                if (group is null || reference.ModelPath?.EndsWith(PivotModel, StringComparison.OrdinalIgnoreCase) != true)
                {
                    yield return (reference, group);
                }
            }
            else if (depth < DeepestNesting)
            {
                foreach (var piece in Expand(storage, Place(reference, group, disabled), disabled, depth + 1))
                {
                    yield return piece;
                }
            }
        }
    }

    private static PackInGroup Place(
        PlacedReference reference, PackInGroup? parent, IReadOnlyCollection<uint>? disabled)
    {
        var world = PlacedReferenceTransform.ComposeWorldMatrix(reference.X, reference.Y, reference.Z,
            reference.RotX, reference.RotY, reference.RotZ, reference.DrawnScale);
        var scale = reference.DrawnScale > 0f ? reference.DrawnScale : 1f;
        var isDisabled = reference.IsInitiallyDisabled || disabled?.Contains(reference.FormId) == true;
        return parent is null
            ? new PackInGroup(reference, world, scale, isDisabled)
            : new PackInGroup(parent.Reference, world * parent.World, scale * parent.Scale,
                isDisabled || parent.IsInitiallyDisabled);
    }
}
