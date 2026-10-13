using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The GS draw state in effect at one batch's MSCAL: the last ALPHA_1 and TEST_1 the packet's DIRECT transfers wrote
///     before it (spec 6.2, 17.1), or null where none did or a transfer before it is not PACKED A+D.
/// </summary>
/// <param name="Alpha1">ALPHA_1 (GS register 0x42), raw.</param>
/// <param name="Test1">TEST_1 (GS register 0x47), raw.</param>
internal readonly record struct BosLevelSceneBatchState(ulong? Alpha1, ulong? Test1);

/// <summary>
///     One distinct PS2 world packet, decoded once
///     (<see cref="BosLevelSceneGeometry.Decode(ReadOnlySpan{byte}, BosPs2WorldPacket)" />) and shared by every element
///     that names it: the VIF walk (<see cref="BosVifStream" />), its batches read with the row ZERO (the stored local
///     positions; the element position enters through the node transform), each batch's strip replay
///     (<see cref="BosStripAssembler" />) and the draw state each batch runs under. The Xbox counterpart is
///     <see cref="BosLevelSceneMeshRecord" />.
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

    /// <summary>Per batch, in batch order, the ALPHA_1 and TEST_1 in effect at its MSCAL.</summary>
    public IReadOnlyList<BosLevelSceneBatchState> BatchStates { get; init; } = [];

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

    /// <summary>
    ///     The batches that draw ONE pass under ALPHA_1 = 2, the plain darkening: program 70 with
    ///     <see cref="BosWorldAlpha.DarkeningAlpha1" /> in effect. In a flag-0x10 element these are the batches after the
    ///     mid-packet FLUSH and DIRECT, which draw without the environment pass (V-ALPHA: 1,707 batches in 156 PS2 element
    ///     packets, every one after the FLUSH, S10 census_records.py).
    /// </summary>
    /// <returns>The batch indices, ascending.</returns>
    public List<int> DarkeningBatches()
    {
        var found = new List<int>();
        for (var i = 0; i < Batches.Count && i < BatchStates.Count; i++)
        {
            if (Batches[i].Batch.Program == BosWorldAlpha.SinglePassProgram &&
                BatchStates[i].Alpha1 == BosWorldAlpha.DarkeningAlpha1)
            {
                found.Add(i);
            }
        }

        return found;
    }
}
