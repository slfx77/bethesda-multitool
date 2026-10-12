using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     What one drawable element's texture resolved to (<see cref="BosLevelSceneTextures.Bind" />): its image, or why it
///     is drawn untextured, and the size its UVs are normalized by.
/// </summary>
internal sealed class BosLevelSceneTextureBinding
{
    /// <summary>The document image, or null for an untextured element.</summary>
    public int? ImageIndex { get; init; }

    /// <summary>The document palette of the image, or null.</summary>
    public int? PaletteIndex { get; init; }

    /// <summary>The descriptor's width, or 0 when the element names no descriptor (UVs then in texel units).</summary>
    public int Width { get; init; }

    /// <summary>The descriptor's height, or 0 when the element names no descriptor.</summary>
    public int Height { get; init; }

    /// <summary>The descriptor's chunk, or null.</summary>
    public BosWorldTextureChunk? Chunk { get; init; }

    /// <summary>The descriptor, or null.</summary>
    public BosWorldTextureDescriptor? Descriptor { get; init; }

    /// <summary>Why the element is drawn untextured, or null when it is textured.</summary>
    public string? UntexturedReason { get; init; }

    /// <summary>True when the element names texture cell 0 (it never had a texture).</summary>
    public bool CellZero { get; init; }

    /// <summary>Grid blocks the descriptor's groups omit (index 0 and never sampled, spec 9.4).</summary>
    public int MissingBlocks => Descriptor?.MissingBlocks ?? 0;
}
