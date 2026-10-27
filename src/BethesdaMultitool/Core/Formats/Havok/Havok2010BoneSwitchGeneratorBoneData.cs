// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One authored bone-switch child and its possibly bound mask reference.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Generator">Generator supplying replacement translation and rotation lanes.</param>
/// <param name="BoneWeights">Stored bone mask before character-property binding.</param>
internal sealed record Havok2010BoneSwitchGeneratorBoneData(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    Havok2010Address? Generator,
    Havok2010Address? BoneWeights);
