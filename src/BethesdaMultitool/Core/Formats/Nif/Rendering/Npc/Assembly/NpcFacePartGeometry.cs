using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>A race face part, numbered by its Fallout 3 and New Vegas RACE head-part INDX.</summary>
internal enum NpcFacePartKind
{
    /// <summary>The ears, INDX 1.</summary>
    Ears = 1,

    /// <summary>The mouth, INDX 2.</summary>
    Mouth = 2,

    /// <summary>The lower teeth, INDX 3.</summary>
    LowerTeeth = 3,

    /// <summary>The upper teeth, INDX 4.</summary>
    UpperTeeth = 4,

    /// <summary>The tongue, INDX 5.</summary>
    Tongue = 5
}

/// <summary>Why a race face part was or was not built.</summary>
internal enum NpcFacePartBuildStatus
{
    /// <summary>The part was extracted, morphed, placed and textured.</summary>
    Built,

    /// <summary>The part's NIF is not in the loaded mesh archives or failed to parse.</summary>
    NifUnavailable,

    /// <summary>The part's NIF holds no renderable geometry.</summary>
    NoGeometry,

    /// <summary>
    ///     Fallout 3 or New Vegas: the RACE names no texture (ICON) for the part, ears included, so the engine does not
    ///     build it (facegen_shader_binding_decompiled_pdb_xenon.txt:2271-2295).
    /// </summary>
    NoRaceTexture
}

/// <summary>
///     A race face part the actor names: its slot, its mesh and, for Fallout 3 and New Vegas, its RACE texture.
/// </summary>
/// <param name="Kind">The face part slot.</param>
/// <param name="NifPath">The <c>meshes\</c> rooted NIF path.</param>
/// <param name="RaceTexturePath">
///     The <c>textures\</c> rooted RACE ICON of the part for Fallout 3 and New Vegas ears, mouth, teeth and tongue;
///     null for every other game. CreateFaceGenHead gates and textures all eight parts this way, the ears included
///     (facegen_shader_binding_decompiled_pdb_xenon.txt:2271-2295, 2447-2458).
/// </param>
internal readonly record struct NpcFacePartSource(NpcFacePartKind Kind, string NifPath, string? RaceTexturePath);

/// <summary>One race face part's assembled geometry and the transforms that placed it, in order.</summary>
internal sealed class NpcFacePartGeometry
{
    /// <summary>The part this result is for.</summary>
    public required NpcFacePartSource Source { get; init; }

    /// <summary>Whether the part was built, and why not when it was not.</summary>
    public required NpcFacePartBuildStatus Status { get; init; }

    /// <summary>The raw NIF bytes the model was extracted from; set when <see cref="IsBuilt" />.</summary>
    public byte[]? NifData { get; init; }

    /// <summary>The parsed NIF the model was extracted from; set when <see cref="IsBuilt" />.</summary>
    public NifInfo? NifInfo { get; init; }

    /// <summary>The morphed, placed and textured model; set when <see cref="IsBuilt" />.</summary>
    public NifRenderableModel? Model { get; init; }

    /// <summary>
    ///     Every transform applied to the extracted geometry, in order: the inverse root rotation, then the head
    ///     attachment. ActorSpeechSceneCapture.CaptureRigid replays them after the NIF's own world transform.
    /// </summary>
    public IReadOnlyList<Matrix4x4> AppliedTransforms { get; init; } = [];

    /// <summary>True when the part was built and its data, NIF and model are set.</summary>
    [MemberNotNullWhen(true, nameof(NifData), nameof(NifInfo), nameof(Model))]
    public bool IsBuilt => Status == NpcFacePartBuildStatus.Built && NifData != null && NifInfo != null &&
                           Model != null;
}
