using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>The world document one level read builds (<see cref="BosLevelSceneWorld.Build" />) and what went into it.</summary>
internal sealed class BosLevelSceneWorldResult
{
    /// <summary>The world document: one scene, rooted at node 0.</summary>
    public required ModelDocument Document { get; init; }

    /// <summary>Per world element, in array order, what it became.</summary>
    public required IReadOnlyList<BosLevelSceneElementOutcome> Elements { get; init; }

    /// <summary>PS2: every distinct packet the drawable elements name, by offset, decoded once (Xbox: empty).</summary>
    public required IReadOnlyDictionary<int, BosLevelScenePacket> Packets { get; init; }

    /// <summary>Xbox: every distinct mesh record the drawable elements name, by offset, decoded once (PS2: empty).</summary>
    public required IReadOnlyDictionary<int, BosLevelSceneMeshRecord> MeshRecords { get; init; }

    /// <summary>Every distinct mesh array built, by (packet or record offset, texture width, texture height).</summary>
    public required IReadOnlyDictionary<(int Offset, int Width, int Height), BosLevelScenePacketMesh> Arrays { get; init; }

    /// <summary>The <c>markers</c> node, parent of every marker node: the member of <c>scene.markers</c>.</summary>
    public required int MarkersNode { get; init; }

    /// <summary>Per placement index, its marker node, for the placements that are positions.</summary>
    public required IReadOnlyDictionary<int, int> PlacementNodes { get; init; }

    /// <summary>The images and palettes, with the water image's outcome.</summary>
    public required BosLevelSceneTextures Textures { get; init; }

    /// <summary>The level's vertex lighting (slice S11): the light set, its grid and the census.</summary>
    public required BosLevelSceneLighting Lighting { get; init; }

    /// <summary>The water material's image, or null.</summary>
    public int? WaterImage { get; init; }

    /// <summary>Why the water material has no image, or null.</summary>
    public string? WaterReason { get; init; }
}
