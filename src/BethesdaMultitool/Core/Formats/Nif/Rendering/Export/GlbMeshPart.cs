using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>One mesh primitive in a GLB scene: a renderable submesh attached to a node, optionally skinned.</summary>
internal sealed class GlbMeshPart
{
    public required string Name { get; init; }

    public int? NodeIndex { get; init; }

    public required RenderableSubmesh Submesh { get; init; }

    public GlbSkinBinding? Skin { get; init; }

    /// <summary>
    ///     The skeleton bone an NPC assembler placed this rigid part on. Assembly metadata for an animated
    ///     preview only: no GLB writer serializes it.
    /// </summary>
    public string? FollowBoneName { get; init; }

    /// <summary>Alternate pose of an Oblivion blade for an animated preview. Its stored vertices are sheathed.</summary>
    public OblivionWeaponStorageBinding? OblivionWeaponStorage { get; init; }
}

/// <summary>Transforms stored actor-space vertices to the drawn bone's local frame before applying its sampled world.</summary>
internal sealed record OblivionWeaponStorageBinding(string DrawnBoneName, Matrix4x4 StoredToDrawnBone);
