namespace BethesdaMultitool;

/// <summary>An explicit actor choice from the current ordered record selection.</summary>
/// <param name="FormId">The selected load-order actor identity.</param>
/// <param name="DisplayName">The actor name and identity shown in the speaker selector.</param>
internal sealed record DialogueSpeakerOption(uint FormId, string DisplayName);
