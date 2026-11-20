namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Which stored record answers one ACBS template group of a Fallout 3 or New Vegas speaker at a new game, as
///     Core/Actors/ActorTemplateResolver walks the chain: "Authored" (the speaker's own record), "Inherited" with
///     <see cref="Actor" /> the FormID of the actor whose flag for the group is clear, or no record, with the
///     resolver's reason: "LeveledTemplate" (the chain reaches an LVLN or LVLC, whose actor the game picks when one is
///     placed), "TemplateCycle", "TemplateMissing", "TemplateFlagsMissing", "TemplateWrongType", "Truncated" and the
///     like. The status is for a log or a test; no screen shows it.
/// </summary>
internal sealed record ActorGroupSource(string Status, uint? Actor)
{
    /// <summary>The speaker's own record answers the group.</summary>
    internal static ActorGroupSource Own { get; } = new("Authored", null);

    /// <summary>Whether the speaker's own record answers the group.</summary>
    internal bool IsOwn => Status == "Authored";
}
