namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>A source replacement decision without owning a filesystem, load order or saved workspace.</summary>
/// <param name="Plan">The next resolved source, with a still-valid explicit primary retained on reload.</param>
/// <param name="PreserveLoadOrder">Whether the existing in-session supplementary selection belongs to this source.</param>
/// <param name="IsInitialSource">Whether this is the first source in the current workspace.</param>
internal sealed record ExploreSourceTransition(ExploreSourcePlan Plan, bool PreserveLoadOrder, bool IsInitialSource);
