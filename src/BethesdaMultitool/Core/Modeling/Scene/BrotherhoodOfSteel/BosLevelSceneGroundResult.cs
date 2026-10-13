using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What the collision-layer pass of one level read built (<see cref="BosLevelSceneGround.Build" />).</summary>
internal sealed class BosLevelSceneGroundResult
{
    /// <summary>
    ///     The ground document (the <c>collision</c> root and one node per drawn record), or null when no record is drawn:
    ///     the composition then places nothing and <c>scene.collision</c> stays empty.
    /// </summary>
    public ModelDocument? Document { get; init; }

    /// <summary>Every ground record, in record order.</summary>
    public required IReadOnlyList<BosLevelSceneGroundRecord> Records { get; init; }

    /// <summary>Every patch, in offset order, built or not.</summary>
    public required IReadOnlyList<BosLevelSceneGroundPatch> Patches { get; init; }

    /// <summary>The sample class each of the ground document's materials draws, in material order.</summary>
    public required IReadOnlyList<BosLevelSceneGroundClass> Materials { get; init; }

    /// <summary>The level's vertices after the ground: the world's, the objects' and every built patch mesh's.</summary>
    public required long Vertices { get; init; }

    /// <summary>True when the level has no ground record: the reader then adds no ground row.</summary>
    public bool IsEmpty => Records.Count == 0;

    /// <summary>The drawn records.</summary>
    public IEnumerable<BosLevelSceneGroundRecord> Drawn => Records.Where(static record => record.IsDrawn);

    /// <summary>The vertices the built patch meshes hold.</summary>
    public long GroundVertices => Patches.Sum(static patch => (long)patch.Vertices);

    /// <summary>The triangles the built patch meshes hold.</summary>
    public long GroundTriangles => Patches.Sum(static patch => (long)patch.Triangles);
}
