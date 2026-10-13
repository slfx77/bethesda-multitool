namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What the world document made of one world element, for the native rows, the coverage and the diagnostics.</summary>
internal sealed class BosLevelSceneElementOutcome
{
    /// <summary>The element's index in the world's element array.</summary>
    public required int Element { get; init; }

    /// <summary>What it became.</summary>
    public required BosLevelSceneElementKind Kind { get; init; }

    /// <summary>Its node in the world document, or null when it is not drawn.</summary>
    public int? Node { get; init; }

    /// <summary>Its mesh in the world document, or null.</summary>
    public int? Mesh { get; init; }

    /// <summary>Its material in the world document, or null.</summary>
    public int? Material { get; init; }

    /// <summary>Why it is untextured or refused, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>The decoded packet of a drawable PS2 element, or null.</summary>
    public BosLevelScenePacket? Packet { get; init; }

    /// <summary>The decoded mesh record of a drawable Xbox element, or null.</summary>
    public BosLevelSceneMeshRecord? MeshRecord { get; init; }

    /// <summary>The mesh arrays a drawn element uses, or null.</summary>
    public BosLevelScenePacketMesh? Arrays { get; init; }

    /// <summary>The texture binding of a drawable element, or null.</summary>
    public BosLevelSceneTextureBinding? Texture { get; init; }

    /// <summary>A drawable element's vertex lighting (slice S11), or null for water and an element that does not decode.</summary>
    public BosLevelSceneElementLight? Light { get; init; }

    /// <summary>How the element's vertex colors are drawn (slice S11): its image's bake, or vertex colors when untextured.</summary>
    public BosLevelSceneLightBakeKind LightBake { get; init; }

    /// <summary>The square of a water element, or null.</summary>
    public BosLevelSceneWaterSquare? Water { get; init; }

    /// <summary>
    ///     PS2 flag-0x10 element: the batches its packet draws under the plain darkening, without the environment pass
    ///     (<see cref="BosLevelScenePacket.DarkeningBatches" />); 0 otherwise.
    /// </summary>
    public int DarkeningBatches { get; init; }

    /// <summary>The kept triangles of <see cref="DarkeningBatches" />.</summary>
    public int DarkeningTriangles { get; init; }

    /// <summary>
    ///     The material of the element's darkening primitive (its second primitive, the darkening image's), or null when
    ///     the element draws as one primitive.
    /// </summary>
    public int? DarkeningMaterial { get; init; }

    /// <summary>
    ///     How darkening batches are drawn when they get no primitive of their own (untextured: the same material, exact;
    ///     the texel budget: by the environment rule, an approximation), or null.
    /// </summary>
    public string? DarkeningNote { get; init; }

    /// <summary>True when the element is drawn (textured, untextured or water).</summary>
    public bool IsDrawn => Kind != BosLevelSceneElementKind.Refused;
}
