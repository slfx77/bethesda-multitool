using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>Identifies how the effective head diffuse was produced.</summary>
internal enum NpcHeadTextureSource
{
    /// <summary>The unmodified race/base head diffuse; no FaceGen texture delta was applied.</summary>
    BaseDiffuse,

    /// <summary>
    ///     The shipped per-NPC <c>_0.dds</c> FaceGenMap0 delta was composited: Oblivion's <c>textures\faces</c> file or
    ///     the Fallout 3 and New Vegas <c>textures\characters\facemods</c> file.
    /// </summary>
    AuthoredMap0,

    /// <summary>The delta was regenerated from the base head EGT and FGTS coefficients.</summary>
    GeneratedEgt,

    /// <summary>
    ///     Fallout 3 or New Vegas: the record names a facemod the loaded archives do not hold, so the delta was
    ///     regenerated from the EGT. The engine logs the miss and binds its neutral texture instead; BMT generates by
    ///     the owner's ruling of December 8, 2026, and this value keeps that choice visible in logs and provenance.
    /// </summary>
    GeneratedEgtFaceModMissing
}

/// <summary>Identifies the retail FaceGenMap1 contribution baked into the effective head albedo.</summary>
internal enum NpcFaceGenMap1Source
{
    /// <summary>
    ///     No Map1 term was applied because the game has no FaceGen detail map or the base texture was missing.
    /// </summary>
    None,

    /// <summary>
    ///     The source-proven <c>BSFaceGenManager::DefaultDetailModFaceGenTexture</c> procedural tile
    ///     was used: stock Oblivion does not ship the optional age/sex detail textures, and a Fallout 3 or New Vegas
    ///     head whose race ships none falls back to it too.
    /// </summary>
    DefaultDetailModFaceGenTexture,

    /// <summary>
    ///     Fallout 3 or New Vegas: the age/sex detail texture <c>&lt;head stem&gt;&lt;M|F&gt;&lt;age&gt;.dds</c> found
    ///     by <c>GetAsNearestDetailDDSFile</c> beside the race head texture was used.
    /// </summary>
    AgeDetailTexture
}

/// <summary>
///     The head portion of an NPC composition plan: the base head NIF, its head parts, FaceGen morph data, and tint
///     colors.
/// </summary>
internal sealed class NpcHeadCompositionPlan
{
    public string? BaseHeadNifPath { get; init; }

    public string? FaceGenNifPath { get; init; }

    public float[]? HeadPreSkinMorphDeltas { get; init; }

    /// <summary>Optional geometry-routing proof; the coefficient basis stays unverified and the arithmetic is the legacy pre-skin policy.</summary>
    public NifPreSkinMorphTarget? HeadPreSkinMorphTarget { get; init; }

    public string? EffectiveHeadTexturePath { get; init; }

    public NpcHeadTextureSource EffectiveHeadTextureSource { get; init; }

    public ClassicSkinAuthoredAlbedo? AuthoredSkinAlbedo { get; init; }

    public string? EffectiveEarTexturePath { get; init; }

    public string? HairFilter { get; init; }

    public Dictionary<string, Matrix4x4>? AttachmentBoneTransforms { get; init; }

    public Matrix4x4? BonelessAttachmentTransform { get; init; }

    public IReadOnlyList<string> RaceFacePartPaths { get; init; } = [];

    public string? HairNifPath { get; init; }

    public IReadOnlyList<string> HeadPartNifPaths { get; init; } = [];

    public IReadOnlyList<string> EyeNifPaths { get; init; } = [];

    public IReadOnlyList<EquippedItem> HeadEquipment { get; init; } = [];
}
