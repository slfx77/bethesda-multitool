// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Immutable structural storage. Original bytes retain padding and unknown objects; this is not a validated animation/rig binding.</summary>
/// <param name="SourceBytes">Owned copy of the complete source bytes.</param>
/// <param name="Sections">Validated sections in their original table order.</param>
/// <param name="PointerFixups">Validated local/global pointer relationships.</param>
/// <param name="Objects">All virtual object identities, including uninterpreted classes.</param>
/// <param name="Root">Declared root object address.</param>
/// <param name="NamedVariants">Stored root variants.</param>
/// <param name="AnimationContainers">Decoded animation containers.</param>
/// <param name="SplineAnimations">Decoded spline storage objects.</param>
/// <param name="AnimationBindings">Decoded raw binding objects.</param>
/// <param name="Skeletons">Stored skeletons in source order.</param>
internal sealed record Havok2010Packfile(
    ImmutableArray<byte> SourceBytes,
    ImmutableArray<Havok2010Section> Sections,
    ImmutableArray<Havok2010PointerFixup> PointerFixups,
    ImmutableArray<Havok2010Object> Objects,
    Havok2010Address Root,
    ImmutableArray<Havok2010NamedVariant> NamedVariants,
    ImmutableArray<Havok2010AnimationContainer> AnimationContainers,
    ImmutableArray<Havok2010SplineAnimation> SplineAnimations,
    ImmutableArray<Havok2010AnimationBinding> AnimationBindings,
    ImmutableArray<Havok2010Skeleton> Skeletons)
{
    /// <summary>Authored behavior projects, retained independently of animation sampling.</summary>
    public ImmutableArray<Havok2010ProjectData> Projects { get; init; } = [];

    /// <summary>Project strings whose signatures and complete fixed layouts were validated.</summary>
    public ImmutableArray<Havok2010ProjectStringData> ProjectStrings { get; init; } = [];

    /// <summary>Authored character data, including the exact string-data pointer.</summary>
    public ImmutableArray<Havok2010CharacterData> Characters { get; init; } = [];

    /// <summary>Character asset references in original array order; these do not establish a neutral pose.</summary>
    public ImmutableArray<Havok2010CharacterStringData> CharacterStrings { get; init; } = [];

    /// <summary>Ordered child relationships and authored blender options, without pose evaluation.</summary>
    public ImmutableArray<Havok2010BlenderGenerator> BlenderGenerators { get; init; } = [];

    /// <summary>Authored generator, mask and variable-binding relationships for each child.</summary>
    public ImmutableArray<Havok2010BlenderGeneratorChild> BlenderChildren { get; init; } = [];

    /// <summary>Unmodified bone masks in their stored index order.</summary>
    public ImmutableArray<Havok2010BoneWeightArray> BoneWeightArrays { get; init; } = [];

    /// <summary>Clip references and raw authored timing, independent of animation sampling.</summary>
    public ImmutableArray<Havok2010ClipGenerator> ClipGenerators { get; init; } = [];

    /// <summary>Graph names retaining the indices used by authored bindings.</summary>
    public ImmutableArray<Havok2010BehaviorGraphStringData> BehaviorGraphStrings { get; init; } = [];

    /// <summary>Modifier-before-generator relationships, including uninterpreted child identities.</summary>
    public ImmutableArray<Havok2010ModifierGenerator> ModifierGenerators { get; init; } = [];

    /// <summary>Expression modifiers with their exact expression-array references.</summary>
    public ImmutableArray<Havok2010EvaluateExpressionModifier> ExpressionModifiers { get; init; } = [];

    /// <summary>Owned expression records; no expression is executed by the reader.</summary>
    public ImmutableArray<Havok2010ExpressionDataArray> ExpressionArrays { get; init; } = [];

    /// <summary>Authored references to other graph files; the reader performs no additional source reads.</summary>
    public ImmutableArray<Havok2010BehaviorReferenceGenerator> BehaviorReferences { get; init; } = [];

    /// <summary>Ordered raw bindings retaining variable indices and signed bit/type fields.</summary>
    public ImmutableArray<Havok2010VariableBindingSet> VariableBindingSets { get; init; } = [];
}
