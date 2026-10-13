using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One distinct Xbox world mesh record (BoS level plan, slice S5), decoded once
///     (<see cref="BosLevelSceneGeometry.Decode(ReadOnlySpan{byte}, BosXboxWorldMeshRecord)" />) and shared by every
///     element that names it: the Xbox counterpart of <see cref="BosLevelScenePacket" />. The stored local positions are
///     kept; the element position enters through the node transform, as on the PS2.
/// </summary>
internal sealed class BosLevelSceneMeshRecord
{
    /// <summary>Byte offset of the record in the world section (element <c>+0x00</c>).</summary>
    public required int Offset { get; init; }

    /// <summary>The record's extents.</summary>
    public required BosXboxWorldMeshRecord Record { get; init; }

    /// <summary>The decoded geometry, or null when it does not decode (<see cref="Problem" />).</summary>
    public BosXboxWorldMesh? Mesh { get; init; }

    /// <summary>Why the record does not decode, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>Strip triangles drawn over the whole index count.</summary>
    public int DrawnTriangles => Mesh?.DrawnTriangles ?? 0;

    /// <summary>Drawn triangles that repeat an index (strip stitches).</summary>
    public int StitchTriangles => Mesh?.StitchTriangles ?? 0;

    /// <summary>Kept triangles (three different indices).</summary>
    public int KeptTriangles => Mesh?.Triangles.Count ?? 0;
}
