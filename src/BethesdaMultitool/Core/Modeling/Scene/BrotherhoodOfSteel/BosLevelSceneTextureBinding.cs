using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A decoded world texture's texel counts under the alpha rules (<see cref="BosWorldAlpha" />), over its COVERED
///     texels (the listed blocks inside width x height, <see cref="BosWorldTextureImage.IsCovered" />), with the level's
///     Af. Each figure is computed for every class; the rows report the ones the element's class draws by.
/// </summary>
/// <param name="Covered">Covered texels.</param>
/// <param name="Kept">Covered texels a cutout keeps (As below 0x2F).</param>
/// <param name="Darkening">The sum over covered texels of 128 - min(128, As), 128 x the darkening factor.</param>
/// <param name="Changed">Covered texels whose R, G or B the plain darkening changes.</param>
internal sealed record BosLevelSceneAlphaStatistics(long Covered, long Kept, long Darkening, long Changed);

/// <summary>
///     The counts of a lit element's truecolor bakes (slice S11, <see cref="BosLevelSceneLightBake.Texels" />), summed over
///     its images: how each texel got its color.
/// </summary>
internal sealed class BosLevelSceneBakeStatistics
{
    /// <summary>Truecolor images baked.</summary>
    public int Images { get; private set; }

    /// <summary>Texels whose center lies inside a kept triangle.</summary>
    public long Inside { get; private set; }

    /// <summary>Texels within one texel of a triangle, inside none.</summary>
    public long Extended { get; private set; }

    /// <summary>Texels no triangle reaches.</summary>
    public long Unreached { get; private set; }

    /// <summary>Inside texels two triangles color differently (UV reuse).</summary>
    public long Conflicting { get; private set; }

    /// <summary>Kept triangles of zero area in texture space.</summary>
    public int DegenerateTriangles { get; private set; }

    /// <summary>Adds one image's counts.</summary>
    /// <param name="image">The bake.</param>
    public void Add(BosLevelSceneBakedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Images++;
        Inside += image.Inside;
        Extended += image.Extended;
        Unreached += image.Unreached;
        Conflicting += image.Conflicting;
        DegenerateTriangles += image.DegenerateTriangles;
    }
}

/// <summary>
///     What one drawable element's texture resolved to (<see cref="BosLevelSceneTextures.Bind" />): its image, or why it
///     is drawn untextured, the size its UVs are normalized by, and how its alpha is drawn.
/// </summary>
internal sealed class BosLevelSceneTextureBinding
{
    /// <summary>The document image, or null for an untextured element.</summary>
    public int? ImageIndex { get; init; }

    /// <summary>
    ///     A flag-0x10 element's second image, its texture under the plain darkening, for the batches that draw without
    ///     the environment pass (<see cref="BosLevelScenePacket.DarkeningBatches" />); null when there is none.
    /// </summary>
    public int? DarkeningImageIndex { get; init; }

    /// <summary>Why a requested darkening image was not made (the element then draws whole by its class), or null.</summary>
    public string? DarkeningProblem { get; init; }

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

    /// <summary>The element's alpha class (its flags, <see cref="BosWorldAlpha.Classify" />).</summary>
    public BosWorldAlphaClass AlphaClass { get; init; }

    /// <summary>
    ///     Palette entries the rule acts on, of 256: a cutout's kept entries, a plain element's entries whose color the
    ///     darkening changes; null for the other classes and an untextured element.
    /// </summary>
    public int? RuleEntries { get; init; }

    /// <summary>The texel counts (a conversion read of a textured element), or null.</summary>
    public BosLevelSceneAlphaStatistics? Statistics { get; init; }

    /// <summary>
    ///     How the element's vertex colors reach its images (slice S11): a palette bake, a truecolor bake, or None for an
    ///     untextured element.
    /// </summary>
    public BosLevelSceneLightBakeKind Bake { get; init; }

    /// <summary>A lit element's truecolor bake counts (conversion read), or null.</summary>
    public BosLevelSceneBakeStatistics? BakeStatistics { get; init; }

    /// <summary>Grid blocks the descriptor's groups omit (index 0 and never sampled, spec 9.4).</summary>
    public int MissingBlocks => Descriptor?.MissingBlocks ?? 0;
}
