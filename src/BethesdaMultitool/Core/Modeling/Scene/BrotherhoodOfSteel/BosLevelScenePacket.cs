using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One distinct PS2 world packet, decoded once
///     (<see cref="BosLevelSceneGeometry.Decode(ReadOnlySpan{byte}, BosPs2WorldPacket)" />) and shared by every element
///     that names it: the VIF walk (<see cref="BosVifStream" />), its batches read with the row ZERO (the stored local
///     positions; the element position enters through the node transform) and each batch's strip replay
///     (<see cref="BosStripAssembler" />). The Xbox counterpart is <see cref="BosLevelSceneMeshRecord" />.
/// </summary>
internal sealed class BosLevelScenePacket
{
    /// <summary>Byte offset of the packet in the world section.</summary>
    public required int Offset { get; init; }

    /// <summary>The packet's length in qwords (element <c>+0x08</c>).</summary>
    public required int Qwords { get; init; }

    /// <summary>Why the packet does not decode, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The DIRECT transfers of the walk (render state, kept raw for the passes row).</summary>
    public IReadOnlyList<BosVifDirect> Directs { get; init; } = [];

    /// <summary>The batches, each with its strip replay.</summary>
    public IReadOnlyList<(BosVifBatch Batch, BosStripAssembly Strip)> Batches { get; init; } = [];

    /// <summary>Output slots over every batch (NLOOP summed).</summary>
    public int Slots => Batches.Sum(static entry => entry.Batch.LoopCount);

    /// <summary>Triangles drawn by the slot flags over every batch.</summary>
    public int DrawnTriangles => Batches.Sum(static entry => entry.Strip.DrawnTriangles);

    /// <summary>Drawn triangles that repeat a pool vertex (strip stitches) over every batch.</summary>
    public int IndexRepeatTriangles => Batches.Sum(static entry => entry.Strip.IndexRepeatTriangles);

    /// <summary>Kept triangles (three defined slots holding three different pool vertices) over every batch.</summary>
    public int KeptTriangles => Batches.Sum(static entry => entry.Strip.Triangles.Count);

    /// <summary>Slots without a UV over every batch (0 on retail).</summary>
    public int SlotsWithoutUv => Batches.Sum(static entry => entry.Strip.SlotsWithoutUv);

    /// <summary>Batches of program 70 (one GIF tag) and of program 72 (two tags, flag-0x10 elements only).</summary>
    public (int Program70, int Program72) Programs =>
        (Batches.Count(static entry => entry.Batch.Program == 70), Batches.Count(static entry => entry.Batch.Program == 72));
}
