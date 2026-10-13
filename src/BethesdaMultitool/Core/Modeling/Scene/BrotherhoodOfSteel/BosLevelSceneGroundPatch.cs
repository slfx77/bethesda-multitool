using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One ground patch's terraced mesh (<see cref="BosLevelSceneGround" />), or the census of a patch no drawable record
///     names.
/// </summary>
internal sealed class BosLevelSceneGroundPatch
{
    /// <summary>The patch, as stored.</summary>
    public required BosGroundPatch Patch { get; init; }

    /// <summary>The patch's mesh in the ground document, or null when it is not built.</summary>
    public int? Mesh { get; init; }

    /// <summary>The terraced rectangles per sample class, in <see cref="BosLevelSceneGroundClass" /> order.</summary>
    public required IReadOnlyList<int> Rectangles { get; init; }

    /// <summary>The samples per sample class, in <see cref="BosLevelSceneGroundClass" /> order.</summary>
    public required IReadOnlyList<int> Samples { get; init; }

    /// <summary>Samples with both flag bits 0 and 1 set (counted as obstructions).</summary>
    public required int BothFlagBits { get; init; }

    /// <summary>The lowest sample height (sample &gt;&gt; 4, no base), or null for an empty patch.</summary>
    public int? LowestHeight { get; init; }

    /// <summary>The highest sample height (sample &gt;&gt; 4, no base), or null for an empty patch.</summary>
    public int? HighestHeight { get; init; }

    /// <summary>The mesh's vertices: four per rectangle (0 when not built).</summary>
    public int Vertices { get; init; }

    /// <summary>The mesh's triangles: two per rectangle (0 when not built).</summary>
    public int Triangles { get; init; }

    /// <summary>The drawn records that place the mesh.</summary>
    public int DrawnBy { get; init; }

    /// <summary>Why the mesh is not built although a drawable record names the patch (the vertex budget), or null.</summary>
    public string? Problem { get; init; }
}
