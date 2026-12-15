namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>
///     The place block a changed reference starts with, when it was created, moved or changed its cell.
/// </summary>
public sealed class InitialData
{
    /// <summary>The engine's type of the block: 4 moved, 5 created, 6 cell changed.</summary>
    public int DataType { get; init; }

    /// <summary>The worldspace the reference is in now, or its cell where there is none.</summary>
    public SaveRefId CellRefId { get; init; }

    /// <summary>World position X.</summary>
    public float PosX { get; init; }

    /// <summary>World position Y.</summary>
    public float PosY { get; init; }

    /// <summary>World position Z.</summary>
    public float PosZ { get; init; }

    /// <summary>Rotation X (radians).</summary>
    public float RotX { get; init; }

    /// <summary>Rotation Y (radians).</summary>
    public float RotY { get; init; }

    /// <summary>Rotation Z (radians).</summary>
    public float RotZ { get; init; }

    /// <summary>The worldspace or cell the master file put the reference in (type 6).</summary>
    public SaveRefId? OriginalCellRefId { get; init; }

    /// <summary>X of the exterior cell the master file put the reference in (type 6).</summary>
    public short? OriginalGridX { get; init; }

    /// <summary>Y of the exterior cell the master file put the reference in (type 6).</summary>
    public short? OriginalGridY { get; init; }

    /// <summary>Base form RefID (for type 5 = created forms).</summary>
    public SaveRefId? BaseFormRefId { get; init; }
}
