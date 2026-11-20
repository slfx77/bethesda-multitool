using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One rule of a game's dialogue system as the app applies it: the game, the rule's number in its verifier's list
///     (never renumbered), how it is known, the program it was read in (a <c>Dialogue_Program_*</c> string key, or null
///     for a rule of ours), and its parts, each with its own evidence. <see cref="Evidence" /> is the WEAKEST of the
///     parts (DIALOGUE-SYSTEM-RE design A.1, fix list S11): New Vegas rule 1 is read by one reader overall because
///     "the sort runs at load" is read by one, although the sort itself is confirmed by a second reader. Make one
///     through <see cref="Of" />, which computes it.
/// </summary>
internal sealed record DialogueRuleRef(
    BethesdaGame Game,
    int Number,
    RuleEvidence Evidence,
    string? ProgramKey,
    IReadOnlyList<(string PartKey, RuleEvidence Evidence)> Parts)
{
    /// <summary>A rule whose evidence is the weakest of its parts (at least one part).</summary>
    internal static DialogueRuleRef Of(BethesdaGame game, int number, string? programKey,
        params (string PartKey, RuleEvidence Evidence)[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Length == 0)
        {
            throw new ArgumentException("A rule has at least one part.", nameof(parts));
        }

        var weakest = parts.Max(part => part.Evidence);
        return new DialogueRuleRef(game, number, weakest, programKey, parts);
    }

    /// <summary>
    ///     The rule's provenance in one or two sentences: "New Vegas rule 2: read in {program} and confirmed by a
    ///     second reader." A tooltip never claims more than the weakest part (only ReadByBoth says "confirmed by a
    ///     second reader"); when the parts differ, a second sentence names each part with its own evidence.
    /// </summary>
    internal string Tooltip(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var program = ProgramKey is null ? "" : strings.GetString(ProgramKey);
        var evidence = Evidence switch
        {
            RuleEvidence.ReadByBoth => strings.Format("Dialogue_Rule_Evidence_ReadByBoth", program),
            RuleEvidence.ReadByOne => strings.Format("Dialogue_Rule_Evidence_ReadByOne", program),
            RuleEvidence.Inferred => strings.Format("Dialogue_Rule_Evidence_Inferred", program),
            _ => strings.GetString("Dialogue_Rule_Evidence_Ours")
        };
        var sentence = strings.Format("Dialogue_Rule_Sentence", GameName(strings),
            Number.ToString(strings.Culture), evidence);
        if (Parts.All(part => part.Evidence == Evidence))
        {
            return sentence;
        }

        var parts = string.Join("; ", Parts.Select(part => strings.Format("Dialogue_Rule_Part",
            strings.GetString(part.PartKey), PartEvidence(part.Evidence, strings))));
        return sentence + " " + strings.Format("Dialogue_Rule_Parts", parts);
    }

    private string GameName(IStringCatalog strings) => Game switch
    {
        BethesdaGame.FalloutNewVegas => strings.GetString("Dialogue_Rule_Game_FalloutNewVegas"),
        _ => Game.ToString()
    };

    private static string PartEvidence(RuleEvidence evidence, IStringCatalog strings) => evidence switch
    {
        RuleEvidence.ReadByBoth => strings.GetString("Dialogue_Rule_PartEvidence_ReadByBoth"),
        RuleEvidence.ReadByOne => strings.GetString("Dialogue_Rule_PartEvidence_ReadByOne"),
        RuleEvidence.Inferred => strings.GetString("Dialogue_Rule_PartEvidence_Inferred"),
        _ => strings.GetString("Dialogue_Rule_Evidence_Ours")
    };
}
