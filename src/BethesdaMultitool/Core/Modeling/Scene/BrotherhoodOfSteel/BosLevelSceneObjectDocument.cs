using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One distinct (mesh tag, texture tag, animation tag) triple of a level's placed objects (BoS level plan, slices S9
///     and S9c): the mesh and texture sections it was built from and the placement document every placement of it shares,
///     or why it is not drawn. The animation tag is 0 for an object and for an actor drawn in its bind pose, else the rest
///     animation whose frame 0 the document's vertices are skinned to.
/// </summary>
internal sealed class BosLevelSceneObjectDocument
{
    /// <summary>Its index among the level's object documents, in first-use order.</summary>
    public required int Index { get; init; }

    /// <summary>The mesh tag.</summary>
    public required uint MeshTag { get; init; }

    /// <summary>The texture tag, or 0.</summary>
    public required uint TextureTag { get; init; }

    /// <summary>The rest animation the document is posed by (slice S9c), or 0 for the stored (bind) pose.</summary>
    public uint AnimationTag { get; init; }

    /// <summary>The highest palette bone the posed document's drawn vertices name, or null when not posed.</summary>
    public int? HighestBone { get; init; }

    /// <summary>The mesh's own <c>+0x13</c> (a held weapon's hardpoint index into its wearer's table; 0xFF for none).</summary>
    public byte? HardpointIndex { get; init; }

    /// <summary>Where the mesh section was found, or null.</summary>
    public BosLevelSceneObjectHome? MeshHome { get; init; }

    /// <summary>Where the texture section was found, or null.</summary>
    public BosLevelSceneObjectHome? TextureHome { get; init; }

    /// <summary>The mesh section's submesh (PS2 span, Xbox segment) count, or 0.</summary>
    public int Submeshes { get; init; }

    /// <summary>The mesh's u64 at <c>+0x08</c>, the default hidden-submesh mask.</summary>
    public ulong HiddenMask { get; init; }

    /// <summary>The submeshes drawn: default-visible and keeping a triangle, as a mask.</summary>
    public ulong DrawnMask { get; init; }

    /// <summary>The drawn submeshes' arrays, in submesh order (empty when not drawn).</summary>
    public IReadOnlyList<BosMeshPart> Parts { get; init; } = [];

    /// <summary>The texture binding, or null when the document is not drawn.</summary>
    public BosLevelSceneObjectTexture? Texture { get; init; }

    /// <summary>The placement document, or null when not drawn.</summary>
    public ModelDocument? Document { get; init; }

    /// <summary>Why it is not drawn (<see cref="BosLevelSceneObjectKind" /> other than Placed), or Placed.</summary>
    public required BosLevelSceneObjectKind Kind { get; init; }

    /// <summary>Why it is not drawn, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The placements composed with it (objects, actors and held weapons).</summary>
    public int Placements { get; set; }

    /// <summary>
    ///     The placements composed with it whose record sets <c>+0x08</c> bit 4, which the game draws without a depth write
    ///     (<see cref="BethesdaMultitool.Core.Formats.BrotherhoodOfSteel.BosObjectAlpha.NoDepthWriteRecordFlag" />);
    ///     glTF cannot say so, so the rows count them.
    /// </summary>
    public int NoDepthWritePlacements { get; set; }

    /// <summary>Kept triangles over the drawn submeshes.</summary>
    public long Triangles => Parts.Sum(static part => (long)part.Triangles);

    /// <summary>Vertices over the drawn submeshes.</summary>
    public long Vertices => Parts.Sum(static part => (long)part.Vertices.Length);

    /// <summary>The orientation and normal counts over the drawn submeshes.</summary>
    public BosMeshGeometryCounts Counts => BosMeshModelDocument.Total(Parts);
}
