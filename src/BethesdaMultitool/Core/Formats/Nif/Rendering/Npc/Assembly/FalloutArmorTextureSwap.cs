using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     How one Fallout 3 / New Vegas worn-armor alternate-texture entry was matched. These classes are OUR rule
///     (<see cref="FalloutArmorAlternateTexturePolicy" />); the engine's routine (TESModelTextureSwap::
///     SwapTexturesRecurse) has not been read.
/// </summary>
internal enum FalloutAlternateTextureMatch
{
    /// <summary>Applied: the index is the depth-first geometry ordinal and that geometry carries the name.</summary>
    IndexAndName,

    /// <summary>Applied: the index names another geometry or none; exactly one geometry carries the name.</summary>
    UniqueName,

    /// <summary>Not applied: two or more geometry carry the name and the index names none of them.</summary>
    AmbiguousName,

    /// <summary>Not applied: a geometry carries the name only once a trailing ":digits" is ignored.</summary>
    NameOnlyWithSplitSuffix,

    /// <summary>Not applied: no geometry carries the name.</summary>
    NoGeometryWithName,

    /// <summary>Not applied: the entry's TXST FormID is 0.</summary>
    TextureSetZero,

    /// <summary>Not applied: the TXST is not among the loaded records.</summary>
    TextureSetUnavailable,

    /// <summary>Not applied: the TXST has neither TX00 nor TX01.</summary>
    TextureSetEmpty,

    /// <summary>Not applied: the model's hierarchy could not be walked.</summary>
    GeometryOrderUnavailable
}

/// <summary>One entry's outcome; <see cref="BlockIndex" /> is the re-textured block, or -1.</summary>
internal readonly record struct FalloutAlternateTextureOutcome(
    AlternateTextureEntry Entry,
    FalloutAlternateTextureMatch Match,
    int BlockIndex)
{
    internal bool Applied =>
        Match is FalloutAlternateTextureMatch.IndexAndName or FalloutAlternateTextureMatch.UniqueName;
}

/// <summary>The swap of one loaded worn model: block index to override, and each entry's outcome in order.</summary>
internal sealed record FalloutArmorTextureSwap(
    IReadOnlyDictionary<int, ShapeTextureOverride> OverridesByBlock,
    IReadOnlyList<FalloutAlternateTextureOutcome> Outcomes)
{
    /// <summary>No list: nothing to apply.</summary>
    internal static FalloutArmorTextureSwap None { get; } =
        new(new Dictionary<int, ShapeTextureOverride>(), []);
}
