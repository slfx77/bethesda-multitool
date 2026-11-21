using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     New Vegas's dialogue rule set (DIALOGUE-SYSTEM-RE design A.4.1, A.5, package D.6 NV-CHOOSE-CORE): the walk order
///     of rules 1 to 3 (<see cref="NewVegasWalkOrder" />) walked against a <see cref="NewVegasConversationState" />
///     with three-valued tests, by New Vegas rules 4 to 9 of DIALOGUE-SYSTEM-RE L1-NV/A-verify/VERIFY.md (read in the
///     game's Xbox 360 MemDebug program of August 22, 2010), rule 13 as state. Data for stepping and for Details:
///     nothing here is drawn (the owner's ruling of November 17, 2026: the rows read in story order; the order the game
///     tests them in and its verdict are details).
///     <list type="number">
///         <item>
///             New Vegas rule 4, the quest gate: "A group is tried only while quest flag 0x01 is set (Start Game
///             Enabled at load; set by StartQuest, SetStage unless 0x02 without 0x08; cleared by StopQuest) and the
///             quest's own conditions pass for (speaker, player). Read by both." The gate is the quest of the GROUP the
///             entry is walked in (<see cref="WalkEntry.Quest" />): a linked entry is gated by the group it is inserted
///             into, never by its own QSTI (rules 3 and 4, fix list S1). A group without quest has no gate.
///         </item>
///         <item>
///             New Vegas rule 5, the per-response tests: "Deleted forms skipped; Say Once a Day: skip if this speaker
///             has it in its dated list; CheckCondition: Say Once (0x04) with the said byte set fails; flags-2 0x10
///             needs player Intelligence at or below the threshold, 0x20 fails when at or below it; then the
///             conditions. Read by both." The threshold is the master's GMST iDialogueDummySpeakThisIntOrBelow (3)
///             when the load order holds it, else the program's 4: that a GMST replaces the program's value is
///             inferred (VERIFY Q10-6). The dated list's high-process test and its expiry are not modeled (no time
///             passes between steps: ours). Deleted INFOs are not marked on the model (none in the master).
///         </item>
///         <item>
///             New Vegas rule 6, the conditions: "OR binds an item to the next one; groups ANDed; short-circuit; empty
///             list true; operators 0..5 on the value rounded to single; ... Run On 0 Subject, 1 Target, ... Read by
///             both." Judged by <see cref="NewVegasNewGameConditionRules" /> for the STATE's speaker (Subject) and the
///             player (Target); the game never reads ANAM (VERIFY Q4-1 to Q4-4, confirmed), so neither does this walk.
///         </item>
///         <item>
///             New Vegas rule 7, the context filter, menu kind only (<see cref="NewVegasWalkKind" />): read by one
///             reader for the link-from details. The history filter is the strict callers' (NPC conversations): not
///             modeled.
///         </item>
///         <item>
///             New Vegas rule 8, Random: "Passing Random (0x02) responses join one pool across groups; the first
///             passing non-Random response is returned when the pool is empty, otherwise it ends the walk and is
///             discarded; a passing Random End (0x20) ends the walk ...; the pick is uniform over the pool. Read by
///             both." Three-valued as design A.4.1 lays out (fix list M1): a certain pool, conditional members, and
///             whether an earlier entry may already have ended the walk. CORRECTED here against A.4.1 (review S1): a
///             passing Random entry met after the walk may have ended makes the pool non-empty whenever the walk
///             reaches a later entry, so a later non-Random entry is Not said, as after a certain pool.
///         </item>
///         <item>
///             New Vegas rule 9, no passing response: "Non-strict callers get the LAST response whose condition list
///             failed only on disposition (GetDisposition with &gt; or &gt;=, or HasFriendDisposition), with the
///             refused flag; ... no refusal topic is substituted (GetTopic(6,12) is empty). ... Read by one for the
///             no-substitution (this reader); the rest by both." Both walk kinds are non-strict. A response that fails,
///             or that play decides, only on disposition is the refusal the walk keeps (fix list M5; a list that fails
///             on disposition while another group is undecided is a refusal on some outcomes only, review S2); what the
///             menu then shows (byte +9) is not read. In FalloutNV.esm every one of the 14 GetDisposition tests sits in
///             HELLO 0xD2 or GOODBYE 0xD4 (DIAL type 1, never walked here) and compares with the global 0x4E613, and no
///             INFO tests HasFriendDisposition: rule 9 cannot fire on the master alone (NV-CHOOSE-CORE review, q3.py).
///         </item>
///     </list>
///     Which topics get verdicts (fix list M2): DIAL DATA type 0 only (GREETING included); never a topic with DIAL flag
///     0x01 (Rumors: New Vegas rule 14, "answered from INFOGENERAL", read by one), never SpeechChallengeFailure 0xFD or
///     InfoRefusal 0x118 (rule 10: never listed). The strict callers (NPC conversations, combat, types 1 to 7) were not
///     read as the menu was. Across plugins the walk is not read: the merged records are walked as BMT loads them.
///     NV-ANSWER: each line that names a stored condition group carries it (WalkLine.Group), an open one its test
///     when it has a fact (WalkLine.Test, the case split's input); <see cref="KindFor" /> makes a step from the NPC
///     picker a walk (GREETING the greeting kind, any other walked topic the menu kind with its previous topic not
///     stated) and <see cref="TestWords" /> words a line's test as the When block does.
/// </summary>
internal sealed class NewVegasDialogueRules : DialogueRuleSet
{
    /// <summary>GREETING, DIAL 0x000000C8 (entry (0, 0), New Vegas rule 12).</summary>
    internal const uint GreetingTopic = 0x000000C8;

    /// <summary>ANY, DIAL 0x000000D3: a TCLF that lists it passes rule 7's context filter.</summary>
    internal const uint AnyTopic = 0x000000D3;

    /// <summary>SpeechChallengeFailure, DIAL 0x000000FD: never listed (rule 10), no verdicts.</summary>
    internal const uint SpeechChallengeFailureTopic = 0x000000FD;

    /// <summary>InfoRefusal, DIAL 0x00000118: never listed (rule 10), no verdicts.</summary>
    internal const uint InfoRefusalTopic = 0x00000118;

    /// <summary>The program's own iDialogueDummySpeakThisIntOrBelow (VERIFY Q10-6: 4).</summary>
    internal const int ProgramIntelligenceThreshold = 4;

    private const string ThresholdSetting = "iDialogueDummySpeakThisIntOrBelow";

    /// <summary>
    ///     Rule 5 for a line decided by the Intelligence threshold: the tests are read by both readers, the threshold
    ///     taken from the GMST is inferred (VERIFY Q10-6), so the reference is no stronger than inferred (review S3).
    /// </summary>
    private static readonly DialogueRuleRef ThresholdTests = DialogueRuleRef.Of(BethesdaGame.FalloutNewVegas, 5,
        NewVegasRules.ProgramKey, ("Dialogue_Rule_Part_Whole", RuleEvidence.ReadByBoth),
        ("Dialogue_Rule_NV5_Threshold", RuleEvidence.Inferred));

    /// <summary>
    ///     Rule 6 for a list decided by the state's stated disposition: reading GetDisposition with parameter none as
    ///     "toward the player" is ours (review S3).
    /// </summary>
    private static readonly DialogueRuleRef StatedDispositionConditions = DialogueRuleRef.Of(
        BethesdaGame.FalloutNewVegas, 6, NewVegasRules.ProgramKey,
        ("Dialogue_Rule_Part_Whole", RuleEvidence.ReadByBoth),
        ("Dialogue_Rule_NV6_StatedDisposition", RuleEvidence.Ours));

    /// <summary>Rule 9 for a refusal decided by the state's stated disposition (ours, as above).</summary>
    private static readonly DialogueRuleRef StatedDispositionRefusal = DialogueRuleRef.Of(
        BethesdaGame.FalloutNewVegas, 9, NewVegasRules.ProgramKey,
        ("Dialogue_Rule_NV9_Kept", RuleEvidence.ReadByBoth), ("Dialogue_Rule_NV9_NoSwap", RuleEvidence.ReadByOne),
        ("Dialogue_Rule_NV6_StatedDisposition", RuleEvidence.Ours));

    private readonly RecordCollection _records;
    private readonly Dictionary<uint, QuestRecord> _quests = [];
    private readonly Dictionary<uint, DialogueRecord> _infos = [];
    private readonly Dictionary<uint, List<DialogueRecord>> _stored = [];
    private readonly Dictionary<uint, DialogTopicRecord> _topics = [];

    /// <summary>The rule set of a New Vegas load order (made by <see cref="DialogueRuleSet.For" />).</summary>
    internal NewVegasDialogueRules(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Game != BethesdaGame.FalloutNewVegas)
        {
            throw new ArgumentException("New Vegas's rules need New Vegas records.", nameof(records));
        }

        _records = records;
        foreach (var quest in records.Quests)
        {
            _quests.TryAdd(quest.FormId, quest);
        }

        foreach (var topic in records.DialogTopics)
        {
            _topics.TryAdd(topic.FormId, topic);
        }

        // A topic's own responses in load order (the parse order); a FormID seen twice keeps its first record.
        foreach (var info in records.Dialogues)
        {
            if (info.Tes3 is not null || info.IsSynthesizedGreetingEntry || !_infos.TryAdd(info.FormId, info) ||
                info.TopicFormId is not { } topic)
            {
                continue;
            }

            if (!_stored.TryGetValue(topic, out var own))
            {
                own = [];
                _stored.Add(topic, own);
            }

            own.Add(info);
        }

        IntelligenceThreshold = records.GameSettings.Find(setting => setting.EditorId == ThresholdSetting)?.IntValue ??
                                ProgramIntelligenceThreshold;
    }

    internal override BethesdaGame Game => BethesdaGame.FalloutNewVegas;

    /// <summary>
    ///     The Intelligence threshold of rule 5's flags-2 0x10 and 0x20 tests: the load order's GMST when it holds one
    ///     (inferred to replace the program's value), else <see cref="ProgramIntelligenceThreshold" />.
    /// </summary>
    internal int IntelligenceThreshold { get; }

    /// <summary>
    ///     Whether New Vegas's rules give the topic verdicts (see the type: DIAL type 0, not Rumors, 0xFD, 0x118).
    /// </summary>
    internal static bool Walked(DialogTopicRecord topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return topic.TopicType == 0 && !topic.IsRumors &&
               topic.FormId is not (SpeechChallengeFailureTopic or InfoRefusalTopic);
    }

    internal override ConversationState NewGame(uint? speaker, SpeakerSource source) =>
        NewVegasConversationState.NewGame(_records, speaker, source);

    /// <summary>
    ///     The new-game state over a new-game record already built for these records (the pane's When context holds
    ///     one: NewGameState.For of the same load order), so the 5,394 actors' facts are not read again (fix list S6).
    ///     A record of another game: built anew.
    /// </summary>
    internal override ConversationState NewGame(uint? speaker, SpeakerSource source, NewGameState known)
    {
        ArgumentNullException.ThrowIfNull(known);
        if (known.Game != Game)
        {
            return NewGame(speaker, source);
        }

        return new NewVegasConversationState
        {
            Game = Game,
            Speaker = speaker,
            SpeakerSource = speaker is null ? SpeakerSource.None : source,
            Quests = known
        };
    }

    internal override WalkOrder? Order(TopicDialogueNode topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return TopicOf(topic) is { } dial ? OrderOf(dial) : null;
    }

    internal override ResponseChoice? Choose(TopicDialogueNode topic, ConversationState state, WalkKind kind)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(kind);
        if (state is not NewVegasConversationState talk || talk.Game != Game || kind is not NewVegasWalkKind walkKind ||
            TopicOf(topic) is not { } dial || !Walked(dial) || OrderOf(dial) is not { } order)
        {
            return null;
        }

        return Walk(order, talk, walkKind);
    }

    internal override WalkKind? KindFor(TopicDialogueNode topic, DialogueStepEntry entry, ConversationState state)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(state);
        if (entry != DialogueStepEntry.Picker || state is not NewVegasConversationState talk || talk.Speaker is null ||
            TopicOf(topic) is not { } dial || !Walked(dial))
        {
            return null;
        }

        return dial.FormId == GreetingTopic ? NewVegasWalkKind.Greeting : NewVegasWalkKind.MenuIn(talk);
    }

    internal override IReadOnlyList<PhrasePart>? TestWords(WalkLine line, WalkOrder order, ResponseWhenContext words)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(words);
        if (line.Group is { Count: > 0 } group)
        {
            if (group.Count == 1)
            {
                return ConditionPhrases.Group(group, words);
            }

            // An OR group reads as its short line: its first member and "or n others" (fix list N18).
            var orGroup = new ConditionLine(ConditionPhrases.Group(group, words), null)
            {
                Alternatives = group.Count,
                ShortParts = ConditionPhrases.Group([group[0]], words)
            };
            return [new PhrasePart(ConditionShortForm.Words(orGroup, words.Strings))];
        }

        switch (line.Text)
        {
            case "LinkFrom":
                return [new PhrasePart(words.Strings.GetString("Dialogue_Test_LinkFrom"))];
            case "Intelligence":
                return [new PhrasePart(words.Strings.GetString("Dialogue_Test_Intelligence"))];
        }

        if (line.Step == WalkStep.QuestNotRunning && line.Entries.Count == 1 && line.Entries[0] >= 0 &&
            line.Entries[0] < order.Entries.Count && order.Entries[line.Entries[0]].Quest is { } quest)
        {
            return ConditionPhrases.QuestRunning(quest, words);
        }

        return null;
    }

    /// <summary>
    ///     The walk of design A.4.1 over <paramref name="order" /> (its entries' Index their place in the list): the
    ///     verdict of every entry, the numbered lines, and the result. Deterministic: it depends only on the order, the
    ///     kind and each entry's truth.
    /// </summary>
    internal ResponseChoice Walk(WalkOrder order, NewVegasConversationState state, NewVegasWalkKind kind)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(kind);
        var entries = order.Entries;
        var verdicts = new RowVerdict[entries.Count];
        var lines = new List<WalkLine>();
        WalkLine? firstUnknown = null;

        WalkLine Line(WalkStep step, IReadOnlyList<int> at, string text, DialogueRuleRef rule,
            IReadOnlyList<DialogueCondition>? group = null, WalkTest? open = null)
        {
            var line = new WalkLine(lines.Count + 1, step, at, text, rule) { Group = group, Test = open };
            lines.Add(line);
            return line;
        }

        void Unknown(WalkLine line) => firstUnknown ??= line;

        Line(WalkStep.InOrder, [], "", NewVegasRules.GroupOrder);
        var certainPool = new List<int>();
        var maybePool = new List<int>();
        var candidates = new List<int>();
        var mayHaveEnded = false;
        var ended = false;
        var maybeNothing = true;
        var poolIfReached = false;
        int? determined = null;
        var refusals = new List<Refusal>();
        var afterStop = new List<WalkLine>();
        for (var at = 0; at < entries.Count; at++)
        {
            var entry = entries[at];
            var test = Test(entry, state, kind);
            if (ended)
            {
                verdicts[at] = test.Truth == ConditionTruth.False ? RowVerdict.NotSaid : RowVerdict.NotReached;
                if (test.Truth == ConditionTruth.False)
                {
                    // NV-ANSWER (S4): why it is not said, kept beside the walk, never numbered in it.
                    var why = new WalkLine(0, test.Step, [entry.Index], test.Text, test.Rule) { Group = test.Group };
                    afterStop.Add(why);
                }

                continue;
            }

            if (test.Chance != RefusalChance.None)
            {
                refusals.Add(new Refusal(at, test.Chance == RefusalChance.Certain, test.RefusalRule));
            }

            if (test.Truth == ConditionTruth.False)
            {
                verdicts[at] = RowVerdict.NotSaid;
                Line(test.Step, [entry.Index], test.Text, test.Rule, test.Group);
                continue;
            }

            var flags = StoredInfoFlags.For(entry.Info, Game);
            var passes = test.Truth == ConditionTruth.True;
            if (!flags.IsRandom)
            {
                if (certainPool.Count > 0 || poolIfReached)
                {
                    // Rule 8: after the pool began, a passing non-Random entry ends the walk and is discarded. A
                    // passing Random entry after the walk may have ended counts too: reaching here means it pooled.
                    verdicts[at] = RowVerdict.NotSaid;
                    if (passes)
                    {
                        Line(WalkStep.PassesButEndsRandomRun, [entry.Index], "", NewVegasRules.RandomPool);
                        ended = true;
                    }
                    else
                    {
                        Unknown(Line(WalkStep.MayEndRandomRun, [entry.Index], test.Text, NewVegasRules.RandomPool,
                            test.Group, test.Open));
                        mayHaveEnded = true;
                    }

                    continue;
                }

                if (passes && maybePool.Count == 0 && candidates.Count == 0 && !mayHaveEnded)
                {
                    verdicts[at] = RowVerdict.SaysThis;
                    Line(WalkStep.Passes, [entry.Index], "", test.Rule);
                    determined = at;
                    ended = true;
                    continue;
                }

                candidates.Add(at);
                verdicts[at] = RowVerdict.DependsOnPlay;
                if (passes)
                {
                    Line(WalkStep.Passes, [entry.Index], "", test.Rule);
                    ended = true;
                    maybeNothing = false;
                }
                else
                {
                    Unknown(Line(WalkStep.DependsOnPlay, [entry.Index], test.Text, test.Rule, test.Group,
                        test.Open));
                    mayHaveEnded = true;
                }

                continue;
            }

            if (passes)
            {
                // Either the walk ended earlier with something said, or this entry is pooled: something is said.
                poolIfReached = true;
                maybeNothing = false;
            }

            if (passes && !mayHaveEnded)
            {
                certainPool.Add(at);
                Line(WalkStep.JoinsPool, [entry.Index], "", NewVegasRules.RandomPool);
            }
            else
            {
                maybePool.Add(at);
                candidates.Add(at);
                verdicts[at] = RowVerdict.DependsOnPlay;
                Unknown(Line(WalkStep.MayJoinPool, [entry.Index], passes ? "" : test.Text, NewVegasRules.RandomPool,
                    passes ? null : test.Group, passes ? null : test.Open));
            }

            if (flags.IsRandomEnd && passes)
            {
                // A passing Random End ends the walk on every outcome (rule 8).
                Line(WalkStep.EndsRandomRun, [entry.Index], "", NewVegasRules.RandomPool);
                ended = true;
            }
            else if (flags.IsRandomEnd)
            {
                // One that play decides may have ended it.
                mayHaveEnded = true;
            }
        }

        var tally = new WalkTally(certainPool, maybePool, candidates, determined, refusals, maybeNothing);
        return Result(entries, verdicts, lines, firstUnknown, tally) with { AfterStop = afterStop };
    }

    /// <summary>The end of design A.4.1's walk: the result kind from what the walk tallied.</summary>
    private static ResponseChoice Result(IReadOnlyList<WalkEntry> entries, RowVerdict[] verdicts,
        List<WalkLine> lines, WalkLine? firstUnknown, WalkTally tally)
    {
        WalkLine Line(WalkStep step, IReadOnlyList<int> at, DialogueRuleRef rule)
        {
            var line = new WalkLine(lines.Count + 1, step, at, "", rule);
            lines.Add(line);
            return line;
        }

        List<WalkEntry> Entries(List<int> places) => places.Order().Select(place => entries[place]).ToList();
        List<int> Indices(List<int> places) => places.Order().Select(place => entries[place].Index).ToList();

        if (tally.Determined is { } said)
        {
            var stop = Line(WalkStep.Says, [entries[said].Index], NewVegasRules.RandomPool);
            return new ResponseChoice(ChoiceKind.Determined, [entries[said]], [], false, stop, null, lines, verdicts);
        }

        if (tally.CertainPool.Count > 0 && tally.MaybePool.Count == 0 && tally.Candidates.Count == 0)
        {
            foreach (var member in tally.CertainPool)
            {
                verdicts[member] = RowVerdict.InPool;
            }

            var stop = Line(WalkStep.SaysOneAtRandom, Indices(tally.CertainPool), NewVegasRules.RandomPool);
            return new ResponseChoice(ChoiceKind.RandomPool, Entries(tally.CertainPool), [], false, stop, null, lines,
                verdicts);
        }

        if (tally.CertainPool.Count > 0)
        {
            // A certain pool with conditional members: one of a pool whose size play decides is said.
            foreach (var member in tally.CertainPool)
            {
                verdicts[member] = RowVerdict.DependsOnPlay;
            }

            var places = tally.CertainPool.Concat(tally.Candidates).ToList();
            Line(WalkStep.SaysFirstThatPasses, Indices(places), NewVegasRules.RandomPool);
            return new ResponseChoice(ChoiceKind.Undetermined, [], Entries(places), false, firstUnknown, null, lines,
                verdicts);
        }

        // Rule 9 on the outcomes where nothing passes: the LAST disposition-only failure is kept. Going back from
        // the last entry that may be one, up to the first that certainly is one when nothing passes.
        var possible = new List<Refusal>();
        for (var k = tally.Refusals.Count - 1; k >= 0; k--)
        {
            possible.Insert(0, tally.Refusals[k]);
            if (tally.Refusals[k].Certain)
            {
                break;
            }
        }

        if (tally.Candidates.Count > 0)
        {
            var places = tally.Candidates.ToList();
            var mayFallBack = tally.MaybeNothing;
            if (mayFallBack)
            {
                foreach (var kept in possible)
                {
                    if (!places.Contains(kept.At))
                    {
                        places.Add(kept.At);
                        verdicts[kept.At] = RowVerdict.DependsOnPlay;
                    }

                    Line(WalkStep.MayBeRefused, [entries[kept.At].Index], kept.Rule);
                }
            }

            Line(WalkStep.SaysFirstThatPasses, Indices(tally.Candidates), NewVegasRules.RandomPool);
            return new ResponseChoice(ChoiceKind.Undetermined, [], Entries(places), mayFallBack, firstUnknown, null,
                lines, verdicts);
        }

        if (possible.Count == 1 && possible[0].Certain)
        {
            var refused = possible[0];
            verdicts[refused.At] = RowVerdict.Refused;
            var stop = Line(WalkStep.Refused, [entries[refused.At].Index], refused.Rule);
            return new ResponseChoice(ChoiceKind.Refused, [entries[refused.At]], [], false, stop, null, lines,
                verdicts);
        }

        if (possible.Count > 0)
        {
            // Nothing passes, and which entry (if any) failed only on disposition depends on play (review S2).
            WalkLine? first = null;
            foreach (var kept in possible)
            {
                verdicts[kept.At] = RowVerdict.DependsOnPlay;
                var line = Line(WalkStep.MayBeRefused, [entries[kept.At].Index], kept.Rule);
                first ??= line;
            }

            var places = possible.ConvertAll(kept => kept.At);
            return new ResponseChoice(ChoiceKind.Undetermined, [], Entries(places), !possible[0].Certain,
                firstUnknown ?? first, null, lines, verdicts);
        }

        var nothing = Line(WalkStep.Nothing, [], NewVegasRules.NoPassingResponse);
        return new ResponseChoice(ChoiceKind.Nothing, [], [], false, nothing, null, lines, verdicts);
    }

    /// <summary>
    ///     One entry's truth: its gate (rule 4) AND its per-response tests (rule 5) AND, menu kind, its context (rule
    ///     7) AND its conditions (rule 6); the line that names the first false part, else the first part play decides;
    ///     and whether it fails, or would fail, only on disposition (rule 9's refusal).
    /// </summary>
    private EntryTest Test(WalkEntry entry, NewVegasConversationState state, NewVegasWalkKind kind)
    {
        var info = entry.Info;
        var parts = new List<Part>();
        if (entry.Quest is { } quest)
        {
            var running = state.Quests.IsRunning(quest) switch
            {
                true => ConditionTruth.True,
                false => ConditionTruth.False,
                null => ConditionTruth.Unknown
            };
            parts.Add(new Part(running, WalkStep.QuestNotRunning, "", "", NewVegasRules.QuestGate));
            if (state.Quests.Facts.QuestConditions.TryGetValue(quest, out var questConditions))
            {
                var gate = Conditions(questConditions, state);
                parts.Add(new Part(gate.Truth, WalkStep.DoesNotPass, gate.FirstFalse, gate.FirstUnknown,
                    NewVegasRules.QuestGate, gate.FalseGroup, gate.UnknownGroup, gate.UnknownTest));
            }
        }

        parts.AddRange(ResponseTests(info, state));
        if (!kind.IsGreeting && info.LinkFromTopics.Count > 0)
        {
            parts.Add(new Part(Context(info, kind), WalkStep.DoesNotPass, "LinkFrom", "LinkFrom",
                NewVegasRules.ContextFilters));
        }

        var own = Conditions(info.Conditions, state);
        var before = ConditionGroups.All(parts.Select(part => part.Truth));
        parts.Add(new Part(own.Truth, WalkStep.DoesNotPass, own.FirstFalse, own.FirstUnknown, OwnRule(own),
            own.FalseGroup, own.UnknownGroup, own.UnknownTest));
        var truth = ConditionGroups.All(parts.Select(part => part.Truth));
        var refusal = RefusalOf(before, own);
        var refusalRule = own.StatedDisposition ? StatedDispositionRefusal : NewVegasRules.NoPassingResponse;
        if (truth == ConditionTruth.True)
        {
            return new EntryTest(truth, WalkStep.Passes, "", OwnRule(own), RefusalChance.None, refusalRule);
        }

        if (truth == ConditionTruth.False)
        {
            var failing = parts.Find(part => part.Truth == ConditionTruth.False);
            return new EntryTest(truth, failing.FalseStep, failing.FalseText, failing.Rule, refusal, refusalRule,
                failing.FalseGroup);
        }

        var open = parts.Find(part => part.Truth == ConditionTruth.Unknown);
        return new EntryTest(truth, WalkStep.DependsOnPlay, open.UnknownText, open.Rule, refusal, refusalRule,
            open.UnknownGroup, open.UnknownTest);
    }

    /// <summary>
    ///     Rule 9's refusal mark for an entry: set by a failing GetDisposition &gt; or &gt;= (or HasFriendDisposition)
    ///     in every false group, and only for an entry whose gate, tests and context passed. Certain when every false
    ///     group holds such a failing test and every undecided group holds such a test (if it fails, its disposition
    ///     test failed with it); Maybe when an undecided part could still decide it either way (an undecided gate, test
    ///     or context, or an undecided group without a disposition test); None when it cannot be set.
    /// </summary>
    private static RefusalChance RefusalOf(ConditionTruth before, ListTruth own)
    {
        if (before == ConditionTruth.False || own.Truth == ConditionTruth.True)
        {
            return RefusalChance.None;
        }

        if (own.Truth == ConditionTruth.False)
        {
            if (!own.FalseOnDisposition)
            {
                return RefusalChance.None;
            }

            return before == ConditionTruth.True && own.UnknownOnDisposition
                ? RefusalChance.Certain
                : RefusalChance.Maybe;
        }

        if (!own.AnyUnknownOnDisposition)
        {
            return RefusalChance.None;
        }

        return before == ConditionTruth.True && own.UnknownOnDisposition
            ? RefusalChance.Certain
            : RefusalChance.Maybe;
    }

    /// <summary>
    ///     The rule a line about the entry's own conditions carries (weaker when the state's disposition decided).
    /// </summary>
    private static DialogueRuleRef OwnRule(ListTruth own) =>
        own.StatedDisposition ? StatedDispositionConditions : NewVegasRules.Conditions;

    /// <summary>Rule 5's tests, in its order: Say Once a Day, Say Once, the Intelligence pair.</summary>
    private List<Part> ResponseTests(DialogueRecord info, NewVegasConversationState state)
    {
        var tests = new List<Part>();
        var flags = StoredInfoFlags.For(info, Game);
        if (flags.IsSayOnceADay)
        {
            ConditionTruth today;
            if (state.Speaker is { } speaker)
            {
                today = state.SaidToday.Contains((speaker, info.FormId)) ? ConditionTruth.False : ConditionTruth.True;
            }
            else
            {
                today = state.SaidToday.Any(pair => pair.Info == info.FormId)
                    ? ConditionTruth.Unknown
                    : ConditionTruth.True;
            }

            tests.Add(new Part(today, WalkStep.DoesNotPass, "SayOnceADay", "SayOnceADay", NewVegasRules.ResponseTests));
        }

        if (flags.IsSayOnce && state.SaidInfos.Contains(info.FormId))
        {
            tests.Add(new Part(ConditionTruth.False, WalkStep.DoesNotPass, "SayOnce", "SayOnce",
                NewVegasRules.ResponseTests));
        }

        var low = (flags.Flags2 & StoredInfoFlags.LowIntelligenceFlag) != 0;
        var high = (flags.Flags2 & StoredInfoFlags.HighIntelligenceFlag) != 0;
        if (low || high)
        {
            var truth = ConditionTruth.Unknown;
            var rule = NewVegasRules.ResponseTests;
            if (state.PlayerIntelligence is { } intelligence)
            {
                var atOrBelow = intelligence <= IntelligenceThreshold;
                truth = (low && !atOrBelow) || (high && atOrBelow) ? ConditionTruth.False : ConditionTruth.True;
                rule = ThresholdTests;
            }

            tests.Add(new Part(truth, WalkStep.DoesNotPass, "Intelligence", "Intelligence", rule));
        }

        return tests;
    }

    /// <summary>
    ///     Rule 7's context filter for a response with a TCLF list, menu kind: Unknown while the previous topic is not
    ///     stated; True with no previous topic given, or one that is not of type 0 (the filter applies "only when a
    ///     previous topic of type 0 is given"); else True when the list names that topic or ANY (0xD3). A stated
    ///     previous topic missing from the load order is Unknown (its type is not known).
    /// </summary>
    private ConditionTruth Context(DialogueRecord info, NewVegasWalkKind kind)
    {
        if (!kind.PreviousTopicStated)
        {
            return ConditionTruth.Unknown;
        }

        if (kind.PreviousTopic is not { } previous)
        {
            return ConditionTruth.True;
        }

        if (!_topics.TryGetValue(previous, out var topic))
        {
            return ConditionTruth.Unknown;
        }

        if (topic.TopicType != 0)
        {
            return ConditionTruth.True;
        }

        return info.LinkFromTopics.Contains(previous) || info.LinkFromTopics.Contains(AnyTopic)
            ? ConditionTruth.True
            : ConditionTruth.False;
    }

    /// <summary>
    ///     A condition list's truth (rule 6: OR groups ANDed) for the state's speaker, the first false and the first
    ///     undecided function's name, rule 9's facts (every false group holds a failing disposition test; every, and
    ///     any, undecided group holds a disposition test), and whether the state's stated disposition decided a test.
    /// </summary>
    private ListTruth Conditions(IReadOnlyList<DialogueCondition> conditions, NewVegasConversationState state)
    {
        var rules = NewVegasNewGameConditionRules.Instance;
        var table = ConditionFunctionTable.For(Game);
        var groups = new List<ConditionTruth>();
        var firstFalse = "";
        var firstUnknown = "";
        var falseOnDisposition = true;
        var unknownOnDisposition = true;
        var anyUnknownOnDisposition = false;
        var statedDisposition = false;
        List<DialogueCondition>? falseGroup = null;
        List<DialogueCondition>? unknownGroup = null;
        WalkTest? unknownTest = null;
        foreach (var (start, count) in ConditionGroups.Split(conditions))
        {
            var members =
                new List<(ConditionTruth Truth, bool MarksRefusal, string Function, DialogueCondition Item)>(count);
            for (var k = start; k < start + count; k++)
            {
                var (outcome, marksRefusal) = rules.Evaluate(conditions[k], state.Quests, state.Speaker, state);
                var function = table.GetName(conditions[k].FunctionIndex);
                members.Add((outcome.Truth, marksRefusal, function, conditions[k]));
                statedDisposition |= function == "GetDisposition" && outcome.Truth != ConditionTruth.Unknown;
            }

            var group = ConditionGroups.Any(members.Select(member => member.Truth));
            groups.Add(group);
            if (group == ConditionTruth.False)
            {
                if (firstFalse.Length == 0)
                {
                    firstFalse = members[0].Function;
                }

                falseGroup ??= members.ConvertAll(member => member.Item);

                falseOnDisposition &= members.Exists(member => member.MarksRefusal);
            }
            else if (group == ConditionTruth.Unknown)
            {
                var undecided = members.Where(member => member.Truth == ConditionTruth.Unknown).ToList();
                if (firstUnknown.Length == 0)
                {
                    firstUnknown = undecided[0].Function;
                }

                if (unknownGroup is null)
                {
                    // The group's first undecided member is the test a case split may suppose (WalkTest: none for
                    // a function drawn at each call or a comparand that is not known).
                    unknownGroup = members.ConvertAll(member => member.Item);
                    unknownTest = WalkTest.For(undecided[0].Item, undecided[0].Function, count,
                        rules.Comparand(undecided[0].Item, state.Quests, state));
                }

                // If this group fails, every member failed, its disposition test with it: the mark is set.
                var holdsTest = members.Exists(member => member.MarksRefusal);
                unknownOnDisposition &= holdsTest;
                anyUnknownOnDisposition |= holdsTest;
            }
        }

        return new ListTruth(ConditionGroups.All(groups), firstFalse, firstUnknown, falseOnDisposition,
            unknownOnDisposition, anyUnknownOnDisposition, statedDisposition, falseGroup, unknownGroup, unknownTest);
    }

    private DialogTopicRecord? TopicOf(TopicDialogueNode topic) =>
        topic.Topic ?? _topics.GetValueOrDefault(topic.TopicFormId);

    private WalkOrder? OrderOf(DialogTopicRecord topic) =>
        NewVegasWalkOrder.For(Game, topic, _stored.GetValueOrDefault(topic.FormId) ?? [], _quests, _infos);

    /// <summary>
    ///     One part of an entry's truth, with the line kind and text it gives when false or undecided, and for a
    ///     condition list its first false and first undecided group with the undecided group's test (NV-ANSWER).
    /// </summary>
    private readonly record struct Part(
        ConditionTruth Truth,
        WalkStep FalseStep,
        string FalseText,
        string UnknownText,
        DialogueRuleRef Rule,
        IReadOnlyList<DialogueCondition>? FalseGroup = null,
        IReadOnlyList<DialogueCondition>? UnknownGroup = null,
        WalkTest? UnknownTest = null);

    /// <summary>Whether an entry's failure sets rule 9's refusal mark: never, on some outcomes, or certainly.</summary>
    private enum RefusalChance
    {
        None,
        Maybe,
        Certain
    }

    /// <summary>
    ///     An entry's truth, the line that explains it, and its refusal chance with the rule that states it; the
    ///     condition group the line names and its open test (NV-ANSWER).
    /// </summary>
    private readonly record struct EntryTest(
        ConditionTruth Truth,
        WalkStep Step,
        string Text,
        DialogueRuleRef Rule,
        RefusalChance Chance,
        DialogueRuleRef RefusalRule,
        IReadOnlyList<DialogueCondition>? Group = null,
        WalkTest? Open = null);

    /// <summary>An entry whose failure may set the refusal mark (its place in the walk), and the rule.</summary>
    private readonly record struct Refusal(int At, bool Certain, DialogueRuleRef Rule);

    /// <summary>
    ///     A condition list's truth, its first false and undecided function, rule 9's facts, and the first false and
    ///     first undecided group with that group's open test (NV-ANSWER).
    /// </summary>
    private readonly record struct ListTruth(
        ConditionTruth Truth,
        string FirstFalse,
        string FirstUnknown,
        bool FalseOnDisposition,
        bool UnknownOnDisposition,
        bool AnyUnknownOnDisposition,
        bool StatedDisposition,
        IReadOnlyList<DialogueCondition>? FalseGroup,
        IReadOnlyList<DialogueCondition>? UnknownGroup,
        WalkTest? UnknownTest);

    /// <summary>What the walk tallied (design A.4.1's state variables), as places in the walk's entry list.</summary>
    private sealed record WalkTally(
        List<int> CertainPool,
        List<int> MaybePool,
        List<int> Candidates,
        int? Determined,
        List<Refusal> Refusals,
        bool MaybeNothing);
}
