using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     New Vegas's dialogue rules 1 to 15, as the second reader numbered and checked them in the game's Xbox 360
///     MemDebug program of August 22, 2010 (DIALOGUE-SYSTEM-RE L1-NV/A-verify/VERIFY.md, "RULES for the app (New
///     Vegas)"), each with the evidence the verifier states for its parts. The numbers are the verifier's and are never
///     renumbered. Only rules 1 to 3 (the walk order, <see cref="NewVegasWalkOrder" />) are laid out so far, as data
///     no screen shows yet; the others are listed for the packages that apply them.
/// </summary>
internal static class NewVegasRules
{
    /// <summary>The program every New Vegas rule was read in (a string key).</summary>
    internal const string ProgramKey = "Dialogue_Program_NewVegas";

    private const string Whole = "Dialogue_Rule_Part_Whole";

    /// <summary>
    ///     New Vegas rule 1, group order: "A topic's responses are tried quest group by quest group, highest quest
    ///     priority first (QUST DATA byte 1, unsigned; a group without quest counts as -1); ties keep the DIAL's QSTI
    ///     order, then quests met only on INFOs in load order. Read by both readers (the sort); the fact that it runs
    ///     at load: Read by one (this reader)."
    /// </summary>
    internal static DialogueRuleRef GroupOrder { get; } = Rule(1,
        ("Dialogue_Rule_NV1_Sort", RuleEvidence.ReadByBoth), ("Dialogue_Rule_NV1_AtLoad", RuleEvidence.ReadByOne));

    /// <summary>
    ///     New Vegas rule 2, order inside a group: "PC master: file order (no PNAM); console: after the PNAM-named
    ///     previous response (0 = front). Read by both."
    /// </summary>
    internal static DialogueRuleRef OrderInGroup { get; } = Rule(2, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>
    ///     New Vegas rule 3, linked responses: "Each INFC (with its INFX) in the DIAL under a QSTI adds a response from
    ///     another topic into that group's walk at index INFX (negative, missing or past the end = the end); INFCs
    ///     that name no INFO, or an INFO already in the group, are dropped. Read by both (writer, drop, insert); INFX =
    ///     index Read by one."
    /// </summary>
    internal static DialogueRuleRef LinkedResponses { get; } = Rule(3,
        ("Dialogue_Rule_NV3_Links", RuleEvidence.ReadByBoth), ("Dialogue_Rule_NV3_Index", RuleEvidence.ReadByOne));

    /// <summary>New Vegas rule 4, the quest gate. Read by both.</summary>
    internal static DialogueRuleRef QuestGate { get; } = Rule(4, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>New Vegas rule 5, the per-response tests in order. Read by both.</summary>
    internal static DialogueRuleRef ResponseTests { get; } = Rule(5, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>New Vegas rule 6, conditions. Read by both.</summary>
    internal static DialogueRuleRef Conditions { get; } = Rule(6, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>
    ///     New Vegas rule 7, context and history filters: read by one for the link-from details, by both for the
    ///     history.
    /// </summary>
    internal static DialogueRuleRef ContextFilters { get; } = Rule(7,
        ("Dialogue_Rule_NV7_LinkFrom", RuleEvidence.ReadByOne), ("Dialogue_Rule_NV7_History", RuleEvidence.ReadByBoth));

    /// <summary>New Vegas rule 8, the Random pool. Read by both.</summary>
    internal static DialogueRuleRef RandomPool { get; } = Rule(8, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>
    ///     New Vegas rule 9, no passing response: the kept refused response by both, that no refusal topic is
    ///     substituted by one.
    /// </summary>
    internal static DialogueRuleRef NoPassingResponse { get; } = Rule(9,
        ("Dialogue_Rule_NV9_Kept", RuleEvidence.ReadByBoth), ("Dialogue_Rule_NV9_NoSwap", RuleEvidence.ReadByOne));

    /// <summary>New Vegas rule 10, the topic list: the sort and filter by both, the name rule by one.</summary>
    internal static DialogueRuleRef TopicList { get; } = Rule(10,
        ("Dialogue_Rule_NV10_SortFilter", RuleEvidence.ReadByBoth),
        ("Dialogue_Rule_NV10_Names", RuleEvidence.ReadByOne));

    /// <summary>New Vegas rule 11, known topics. Read by both.</summary>
    internal static DialogueRuleRef KnownTopics { get; } = Rule(11, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>New Vegas rule 12, the greeting. Read by both.</summary>
    internal static DialogueRuleRef Greeting { get; } = Rule(12, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>New Vegas rule 13, said once: by both, the ResetQuest link by one.</summary>
    internal static DialogueRuleRef SaidOnce { get; } = Rule(13,
        ("Dialogue_Rule_NV13_Said", RuleEvidence.ReadByBoth), ("Dialogue_Rule_NV13_Reset", RuleEvidence.ReadByOne));

    /// <summary>New Vegas rule 14, the Rumors topic. Read by one.</summary>
    internal static DialogueRuleRef RumorsTopic { get; } = Rule(14, (Whole, RuleEvidence.ReadByOne));

    /// <summary>New Vegas rule 15, the prompt text. Read by both.</summary>
    internal static DialogueRuleRef PromptText { get; } = Rule(15, (Whole, RuleEvidence.ReadByBoth));

    /// <summary>Rules 1 to 15 in order (index n - 1 is rule n).</summary>
    internal static IReadOnlyList<DialogueRuleRef> All { get; } =
    [
        GroupOrder, OrderInGroup, LinkedResponses, QuestGate, ResponseTests, Conditions, ContextFilters, RandomPool,
        NoPassingResponse, TopicList, KnownTopics, Greeting, SaidOnce, RumorsTopic, PromptText
    ];

    /// <summary>The rules the walk order applies (1 to 3).</summary>
    internal static IReadOnlyList<DialogueRuleRef> WalkOrderRules { get; } =
        [GroupOrder, OrderInGroup, LinkedResponses];

    private static DialogueRuleRef Rule(int number, params (string PartKey, RuleEvidence Evidence)[] parts) =>
        DialogueRuleRef.Of(BethesdaGame.FalloutNewVegas, number, ProgramKey, parts);
}
