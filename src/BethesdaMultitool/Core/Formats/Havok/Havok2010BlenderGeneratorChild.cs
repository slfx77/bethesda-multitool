// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One authored blender child; its mask and clip binding retain separate identities.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Generator">Exact source generator reference.</param>
/// <param name="BoneWeights">Optional source bone-weight-array reference.</param>
/// <param name="Weight">Stored child weight before variable binding.</param>
/// <param name="WorldFromModelWeight">Stored world-from-model weight.</param>
internal sealed record Havok2010BlenderGeneratorChild(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    Havok2010Address? Generator,
    Havok2010Address? BoneWeights,
    float Weight,
    float WorldFromModelWeight);

