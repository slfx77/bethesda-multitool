using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     Plans what the conversation pane shows of the chooser (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3, W1 NV-ANSWER),
///     platform neutral and tested for real: whether a step is a conversation (<see cref="Start" />), its rows' When
///     judged in the same state (<see cref="ForStep" />), the ONE sentence and each row's verdict from the JOINED
///     result of the case split, and the walk's numbered lines (<see cref="Build" />).
///     <list type="bullet">
///         <item>
///             The sentence composes as "{state}, {who} says {what}." with the tail " Play decides which." when play
///             decides, or ", picked at random." for a certain pool. {what} has two forms: NAMED when at most three
///             responses may be said and each is a row of the list ("response 1 or 6", in the order the game tries
///             them), COUNTED otherwise ("1 of 35 responses"; one that is no row: "a response this list does not
///             hold"); ", or nothing" joins it when a leaf may say nothing.
///         </item>
///         <item>
///             The walk's lines: a run of responses that are no rows of the list is ONE counted line; rows by their
///             number in the list; where the split ran, its first level as two lines in place of the walk's stop line.
///             At most <see cref="MaxLines" />: line 1, the lines of the rows the sentence names, the split lines and
///             the stop line are always kept; the rest in walk order, the others counted in one line where the first
///             of them stood.
///         </item>
///     </list>
/// </summary>
internal static class AnswerPlanner
{
    /// <summary>The walk lines of "How the game picks" at most (ours), the "more lines" line included.</summary>
    internal const int MaxLines = 20;

    /// <summary>
    ///     The conversation of a step, or null when it is none (DESIGN-WALK-R3 2.1): no rule set (another game, a dump,
    ///     a missing master), no speaker (a topic browsed by quest or reached by a link), a step the rules do not make
    ///     a walk (in NV-ANSWER every entry but the NPC picker's), a topic kind the rules do not walk, a walk that
    ///     cannot be laid out. The entry is checked FIRST, before the new-game state is built (fix list S6); the state
    ///     reuses <paramref name="known" />, the new-game record the pane's When context already holds, when given.
    /// </summary>
    internal static ConversationStart? Start(DialogueRuleSet? rules, TopicDialogueNode topic, DialogueStepEntry entry,
        uint? speaker, NewGameState? known = null)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (rules is null || speaker is null || entry != DialogueStepEntry.Picker)
        {
            return null;
        }

        var state = known is null
            ? rules.NewGame(speaker, SpeakerSource.NpcPicker)
            : rules.NewGame(speaker, SpeakerSource.NpcPicker, known);
        if (rules.KindFor(topic, entry, state) is not { } kind || rules.Order(topic) is not { } order ||
            CaseSplit.Choose(rules, topic, state, kind) is not { } split)
        {
            return null;
        }

        return new ConversationStart(rules, state, kind, order, split,
            kind is NewVegasWalkKind { IsGreeting: false });
    }

    /// <summary>
    ///     A conversation's rows and answer, planned together off the UI thread: <paramref name="plan" /> builds the
    ///     rows with the When it is given, here every response judged in the conversation's state (its speaker, the
    ///     clock not known, the gate of its walk group); then the answer, and each row's verdict for Copy response.
    /// </summary>
    internal static (ResponseListPlan Rows, AnswerPlan Answer) ForStep(ConversationStart start,
        ResponseWhenContext words, Func<Func<DialogueRecord, ResponseWhen>, ResponseListPlan> plan, string speakerName)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(plan);
        var rows = plan(info => DialogueResponseWhen.Describe(info, words, start.State, start.GateOf(info.FormId)));
        var answer = Build(start, rows.Rows, speakerName, line => start.Rules.TestWords(line, start.Order, words),
            words.Strings);
        return (WithVerdicts(rows, answer), answer);
    }

    /// <summary>The rows with their verdict lines set (Copy response copies them; no row's name gains a
    ///     word).</summary>
    internal static ResponseListPlan WithVerdicts(ResponseListPlan plan, AnswerPlan answer)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(answer);
        var rows = new List<ResponseRow>(plan.Rows.Count);
        for (var i = 0; i < plan.Rows.Count; i++)
        {
            rows.Add(plan.Rows[i] with { Verdict = i < answer.RowVerdicts.Count ? answer.RowVerdicts[i] : null });
        }

        return plan with { Rows = rows };
    }

    /// <summary>
    ///     The sentence the count's Info note gains when a New Vegas step shows no answer and a person can act on it
    ///     (DESIGN-WALK-R3 2.7): no rule set (a dump, a missing master), a topic browsed without a speaker, a picker
    ///     step on a topic kind the rules do not walk. Null for every other game and step.
    /// </summary>
    internal static string? Hint(BethesdaGame game, bool hasRules, bool hasSpeaker, bool fromPicker,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (game != BethesdaGame.FalloutNewVegas)
        {
            return null;
        }

        if (!hasRules)
        {
            return strings.GetString("Dialogue_Answer_Hint_Load");
        }

        if (!hasSpeaker)
        {
            return strings.GetString("Dialogue_Answer_Hint_NoSpeaker");
        }

        return fromPicker ? strings.GetString("Dialogue_Answer_Hint_Kind") : null;
    }

    /// <summary>
    ///     The answer of a conversation over the list's <paramref name="rows" /> (in the list's order), the speaker's
    ///     name, the words of a walk line's test (the rule set's TestWords) and the strings.
    /// </summary>
    internal static AnswerPlan Build(ConversationStart start, IReadOnlyList<ResponseRow> rows, string speakerName,
        Func<WalkLine, IReadOnlyList<PhrasePart>?> testWords, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(testWords);
        ArgumentNullException.ThrowIfNull(strings);
        return new Planner(start, rows, speakerName, testWords, strings).Plan();
    }

    /// <summary>One plan's inputs and the steps that compose it.</summary>
    private sealed class Planner
    {
        private readonly ConversationStart _start;
        private readonly IReadOnlyList<ResponseRow> _rows;
        private readonly string _speaker;
        private readonly Func<WalkLine, IReadOnlyList<PhrasePart>?> _testWords;
        private readonly IStringCatalog _s;
        private readonly Dictionary<uint, int> _rowOf = [];

        internal Planner(ConversationStart start, IReadOnlyList<ResponseRow> rows, string speaker,
            Func<WalkLine, IReadOnlyList<PhrasePart>?> testWords, IStringCatalog strings)
        {
            _start = start;
            _rows = rows;
            _speaker = speaker;
            _testWords = testWords;
            _s = strings;
            for (var i = 0; i < rows.Count; i++)
            {
                _rowOf.TryAdd(rows[i].InfoFormId, i);
            }
        }

        private SplitChoice Split => _start.Split;

        private IReadOnlyList<WalkEntry> Entries => _start.Order.Entries;

        internal AnswerPlan Plan()
        {
            var said = Split.MayBeSaid;
            var named = NamedRows(said);
            var verdicts = new List<string?>(_rows.Count);
            for (var i = 0; i < _rows.Count; i++)
            {
                verdicts.Add(FirstEntryOf(_rows[i].InfoFormId) is { } entry ? Verdict(entry) : null);
            }

            var programKey = Split.Base.Walk.Count > 0 ? Split.Base.Walk[0].Rule.ProgramKey : null;
            return new AnswerPlan(Split.Kind, Sentence(said, named), named, said.Count,
                named.Count > 0 ? named[0] : null, verdicts, WalkLines(named),
                [_s.GetString("Dialogue_State_NewGame_Detail")])
            {
                Note = programKey is null ? null : _s.Format("Dialogue_Answer_Note", _s.GetString(programKey)),
                PickedAtRandom = Split.Kind == ChoiceKind.RandomPool || EveryLeafIsAPool
            };
        }

        /// <summary>
        ///     Every leaf of the split is a random pool, though not the same one (fix list M5): play decides only which
        ///     members join, and the pick is the game's draw.
        /// </summary>
        private bool EveryLeafIsAPool =>
            Split.Kind == ChoiceKind.Undetermined && Split.Leaves.Count > 1 &&
            Split.Leaves.All(leaf => leaf.Kind == ChoiceKind.RandomPool);

        /// <summary>The rows the sentence names (each once, in walk order), or none for the counted form.</summary>
        private List<int> NamedRows(IReadOnlyList<WalkEntry> said)
        {
            var named = new List<int>();
            foreach (var entry in said)
            {
                if (RowOf(entry) is not { } row)
                {
                    return [];
                }

                if (!named.Contains(row))
                {
                    named.Add(row);
                }
            }

            return named.Count <= 3 ? named : [];
        }

        private string Sentence(IReadOnlyList<WalkEntry> said, List<int> named)
        {
            var clause = _s.GetString(_start.Asked ? "Dialogue_State_AskedNewGame" : "Dialogue_Cli_NewGame");
            if (said.Count == 0)
            {
                return _s.Format("Dialogue_Answer_Nothing", clause, _speaker);
            }

            var what = What(said, named);
            switch (Split.Kind)
            {
                case ChoiceKind.Determined:
                    return _s.Format("Dialogue_Answer_Says", clause, _speaker, what);
                case ChoiceKind.RandomPool when said.Count == 1:
                    return _s.Format("Dialogue_Answer_Says", clause, _speaker, what);
                case ChoiceKind.RandomPool:
                    return _s.Format("Dialogue_Answer_Pool", clause, _speaker, what);
                case ChoiceKind.Refused:
                    return _s.Format("Dialogue_Answer_Refused", clause, _speaker, what);
                case ChoiceKind.Nothing:
                    return _s.Format("Dialogue_Answer_Nothing", clause, _speaker);
            }

            if (EveryLeafIsAPool)
            {
                // The game's draw, not play: the pool sentence (Details says whose joining play decides).
                return _s.Format("Dialogue_Answer_Pool", clause, _speaker, what);
            }

            if (Split.MayBeNothing)
            {
                what = _s.Format("Dialogue_Rows_OrNothing", what);
            }

            return _s.Format("Dialogue_Answer_Open", clause, _speaker, what);
        }

        /// <summary>{what}: the named rows ("response 1 or 6"), else counted ("1 of 35 responses").</summary>
        private string What(IReadOnlyList<WalkEntry> said, List<int> named)
        {
            if (named.Count > 0)
            {
                return Named(named);
            }

            return said.Count == 1
                ? _s.GetString("Dialogue_Rows_Unlisted")
                : _s.Format("Dialogue_Rows_Count", Number(said.Count));
        }

        private string Named(List<int> rows) => rows.Count switch
        {
            1 => _s.Format("Dialogue_Rows_One", _rows[rows[0]].NumberText),
            2 => _s.Format("Dialogue_Rows_Two", _rows[rows[0]].NumberText, _rows[rows[1]].NumberText),
            _ => _s.Format("Dialogue_Rows_Three", _rows[rows[0]].NumberText, _rows[rows[1]].NumberText,
                _rows[rows[2]].NumberText)
        };

        /// <summary>A set of entries as the sentence would name it: named when it can be, else counted.</summary>
        private string Phrase(IReadOnlyList<WalkEntry> entries)
        {
            var named = NamedRows(entries);
            return named.Count > 0 ? Named(named) : What(entries, named);
        }

        /// <summary>A row's verdict from the JOINED result (fix list M3).</summary>
        private string Verdict(WalkEntry entry)
        {
            var said = Split.MayBeSaid;
            if (said.Any(candidate => candidate.Index == entry.Index))
            {
                return Split.Kind switch
                {
                    ChoiceKind.Determined => _s.GetString("Dialogue_Verdict_Says"),
                    ChoiceKind.RandomPool when said.Count == 1 => _s.GetString("Dialogue_Verdict_Says"),
                    ChoiceKind.RandomPool => _s.Format("Dialogue_Verdict_Pool", Number(said.Count)),
                    ChoiceKind.Refused => _s.GetString("Dialogue_Verdict_Refused"),
                    _ => OpenVerdict(entry)
                };
            }

            var line = LineOf(entry);
            switch (Split.Base.Verdicts[entry.Index])
            {
                case RowVerdict.NotReached:
                    return _s.Format("Dialogue_Verdict_NotReached", StopBefore(entry));
                case RowVerdict.DependsOnPlay when Split.Test is { } test:
                    return _s.Format("Dialogue_Verdict_SplitOut", WordsOf(test));
            }

            switch (line?.Step)
            {
                case WalkStep.PassesButEndsRandomRun:
                    return _s.GetString("Dialogue_Verdict_EndsRun");
                case WalkStep.MayEndRandomRun:
                    return _s.GetString("Dialogue_Verdict_MayEndRun");
            }

            return _s.Format("Dialogue_Verdict_NotSaid", line is null ? Unnamed() : Words(line));
        }

        /// <summary>
        ///     A row that may be said: a member of the random pool (certainly, or as play decides: fix list M4), else
        ///     play decides its own open test, else it is said unless an earlier candidate is.
        /// </summary>
        private string OpenVerdict(WalkEntry entry)
        {
            var own = LineOf(entry);
            if (own?.Step == WalkStep.JoinsPool)
            {
                return _s.GetString("Dialogue_Verdict_PoolMember");
            }

            if (own?.Step == WalkStep.MayJoinPool)
            {
                return _testWords(own) is null
                    ? _s.GetString("Dialogue_Verdict_PoolReached")
                    : _s.Format("Dialogue_Verdict_PoolOpen", Words(own));
            }

            if (own is { Step: WalkStep.DependsOnPlay or WalkStep.MayEndRandomRun } line &&
                _testWords(line) is not null)
            {
                return _s.Format("Dialogue_Verdict_Open", Words(line));
            }

            var earlier = Split.MayBeSaid.Where(candidate => candidate.Index < entry.Index).ToList();
            return earlier.Count == 0
                ? _s.Format("Dialogue_Verdict_Open", Unnamed())
                : _s.Format("Dialogue_Verdict_OpenAfter", Phrase(earlier));
        }

        /// <summary>Where the game stops at the latest before a row it never reaches.</summary>
        private string StopBefore(WalkEntry entry)
        {
            var before = Split.MayBeSaid.Where(candidate => candidate.Index < entry.Index).ToList();
            if (before.Count == 0)
            {
                return _s.GetString("Dialogue_Rows_Unlisted");
            }

            return Phrase([before[^1]]);
        }

        /// <summary>The walk's numbered lines, cut to <see cref="MaxLines" />, then the closing note.</summary>
        private List<AnswerWalkLine> WalkLines(List<int> named)
        {
            var items = new List<Item>();
            var run = new Run();
            foreach (var line in Split.Base.Walk)
            {
                if (Split.Test is not null && IsStop(line.Step))
                {
                    continue;
                }

                if (line.Step == WalkStep.InOrder)
                {
                    items.Add(new Item(Evidence(_s.GetString("Dialogue_Walk_Line_InOrder"), line.Rule),
                        Provenance(line.Rule), true));
                    continue;
                }

                if (line.Entries.Count == 1 && !IsStop(line.Step) && EntryAt(line.Entries[0]) is { } entry)
                {
                    if (RowOf(entry) is not { } row)
                    {
                        if (!run.Accepts(line))
                        {
                            run.FlushInto(items, this);
                        }

                        run.Add(line);
                        continue;
                    }

                    run.FlushInto(items, this);
                    items.Add(new Item(Evidence(RowLine(line, _rows[row].NumberText), line.Rule),
                        Provenance(line.Rule), named.Contains(row)));
                    continue;
                }

                run.FlushInto(items, this);
                items.Add(new Item(Evidence(StopLine(line), line.Rule), Provenance(line.Rule), true));
            }

            run.FlushInto(items, this);
            if (Split is { Test: { } test, IfHolds: { } holds, IfNot: { } fails })
            {
                var tip = _s.GetString("Dialogue_Rule_Split");
                items.Add(new Item(_s.Format("Dialogue_Walk_Line_IfHolds", WordsOf(test), Then(holds)), tip, true));
                items.Add(new Item(_s.Format("Dialogue_Walk_Line_IfNot", Then(fails)), tip, true));
            }

            var lines = Cut(items);
            if (Split.Test is not null && Split.LeavesOpen)
            {
                lines.Add(new AnswerWalkLine(null, _s.GetString("Dialogue_Walk_Line_Beyond"),
                    _s.GetString("Dialogue_Rule_Split")));
            }

            return lines;
        }

        /// <summary>At most MaxLines, the kept lines always, the cut ones counted where the first of them
        ///     stood.</summary>
        private List<AnswerWalkLine> Cut(List<Item> items)
        {
            var shown = new bool[items.Count];
            var room = items.Count <= MaxLines ? items.Count : MaxLines - 1;
            var count = 0;
            for (var i = 0; i < items.Count; i++)
            {
                shown[i] = items[i].Keep;
                count += items[i].Keep ? 1 : 0;
            }

            for (var i = 0; i < items.Count && count < room; i++)
            {
                if (!shown[i])
                {
                    shown[i] = true;
                    count++;
                }
            }

            var lines = new List<AnswerWalkLine>();
            var cut = items.Count - count;
            var moreAdded = false;
            for (var i = 0; i < items.Count; i++)
            {
                if (shown[i])
                {
                    lines.Add(new AnswerWalkLine(lines.Count + 1, items[i].Text, items[i].Provenance));
                }
                else if (!moreAdded)
                {
                    moreAdded = true;
                    // At least two lines are cut: the "more" line takes the place of one (N6).
                    var more = _s.Format("Dialogue_Walk_Line_More", Number(cut));
                    lines.Add(new AnswerWalkLine(lines.Count + 1, more, ""));
                }
            }

            return lines;
        }

        private string RowLine(WalkLine line, string number) => line.Step switch
        {
            WalkStep.DoesNotPass or WalkStep.QuestNotRunning =>
                _s.Format("Dialogue_Walk_Line_Fails", number, Words(line)),
            WalkStep.DependsOnPlay => _s.Format("Dialogue_Walk_Line_Open", number, Words(line)),
            WalkStep.JoinsPool => _s.Format("Dialogue_Walk_Line_JoinsPool", number),
            WalkStep.MayJoinPool => _s.Format("Dialogue_Walk_Line_MayJoin", number, Words(line)),
            WalkStep.EndsRandomRun => _s.Format("Dialogue_Walk_Line_EndsRun", number),
            WalkStep.PassesButEndsRandomRun => _s.Format("Dialogue_Walk_Line_PassesEnds", number),
            WalkStep.MayEndRandomRun => _s.Format("Dialogue_Walk_Line_MayEnd", number, Words(line)),
            WalkStep.MayBeRefused => _s.Format("Dialogue_Walk_Line_MayRefuse", number),
            WalkStep.Refused => _s.Format("Dialogue_Walk_Line_Refused", number),
            _ => _s.Format("Dialogue_Walk_Line_Passes", number)
        };

        private string StopLine(WalkLine line)
        {
            var entries = line.Entries.Select(EntryAt).OfType<WalkEntry>().ToList();
            return line.Step switch
            {
                WalkStep.Says => _s.Format("Dialogue_Walk_Line_Says", Phrase(entries)),
                WalkStep.SaysOneAtRandom when entries.Count == 1 =>
                    _s.Format("Dialogue_Walk_Line_Says", Phrase(entries)),
                WalkStep.SaysOneAtRandom => _s.Format("Dialogue_Walk_Line_SaysRandom", NumberList(entries)),
                WalkStep.SaysFirstThatPasses => _s.Format("Dialogue_Walk_Line_SaysFirst", NumberList(entries)),
                WalkStep.Refused => _s.Format("Dialogue_Walk_Line_Refused",
                    entries.Count > 0 && RowOf(entries[0]) is { } row ? _rows[row].NumberText : "?"),
                _ => _s.GetString("Dialogue_Walk_Line_Nothing")
            };
        }

        /// <summary>A branch of the split in words: what the game says there.</summary>
        private string Then(SplitChoice branch)
        {
            if (branch.MayBeSaid.Count == 0)
            {
                return _s.GetString("Dialogue_Then_Nothing");
            }

            var what = Phrase(branch.MayBeSaid);
            if (branch.Kind == ChoiceKind.RandomPool && branch.MayBeSaid.Count > 1)
            {
                return _s.Format("Dialogue_Then_Pool", what);
            }

            if (branch.Kind != ChoiceKind.Undetermined)
            {
                return _s.Format("Dialogue_Then_Says", what);
            }

            return _s.Format("Dialogue_Then_OneOf",
                branch.MayBeNothing ? _s.Format("Dialogue_Rows_OrNothing", what) : what);
        }

        /// <summary>"1, 5 and 6", with the entries that are no rows counted last ("12 not listed here").</summary>
        private string NumberList(List<WalkEntry> entries)
        {
            var parts = new List<string>();
            var unlisted = 0;
            foreach (var entry in entries)
            {
                if (RowOf(entry) is { } row)
                {
                    var number = _rows[row].NumberText;
                    if (!parts.Contains(number))
                    {
                        parts.Add(number);
                    }
                }
                else
                {
                    unlisted++;
                }
            }

            if (unlisted == 1)
            {
                parts.Add(_s.GetString("Dialogue_List_Unlisted_One"));
            }
            else if (unlisted > 1)
            {
                parts.Add(_s.Format("Dialogue_List_Unlisted", Number(unlisted)));
            }

            if (parts.Count <= 1)
            {
                return parts.Count == 0 ? "" : parts[0];
            }

            return _s.Format("Dialogue_List_And", string.Join(", ", parts.Take(parts.Count - 1)), parts[^1]);
        }

        /// <summary>The text with evidence weaker than read in its own words (DESIGN-WALK-R3 2.6).</summary>
        private string Evidence(string text, DialogueRuleRef rule) => rule.Evidence switch
        {
            RuleEvidence.Inferred => _s.Format("Dialogue_Walk_Evidence", text,
                _s.GetString("Dialogue_Rule_PartEvidence_Inferred")),
            RuleEvidence.Ours => _s.Format("Dialogue_Walk_Evidence", text, _s.GetString("Dialogue_Rule_Evidence_Ours")),
            _ => text
        };

        private string Provenance(DialogueRuleRef rule) => rule.Tooltip(_s);

        /// <summary>The words of a line's test, or a plain stand-in where the rules word none.</summary>
        private string Words(WalkLine line)
        {
            if (_testWords(line) is { } parts)
            {
                return string.Concat(parts.Select(part => part.Text));
            }

            return line.Step == WalkStep.MayJoinPool ? _s.GetString("Dialogue_Test_EarlierEnd") : Unnamed();
        }

        /// <summary>
        ///     The words of the test the split SUPPOSED: its own condition only, never its whole OR group (fix list M6:
        ///     the group may hold through another member).
        /// </summary>
        private string WordsOf(WalkTest test)
        {
            foreach (var line in Split.Base.Walk)
            {
                if (Equals(line.Test, test))
                {
                    return test.Condition is { } supposed ? Words(line with { Group = [supposed] }) : Words(line);
                }
            }

            return Unnamed();
        }

        private string Unnamed() => _s.GetString("Dialogue_Test_Unnamed");

        /// <summary>A count as the app prints counts (RecordUseWords: the culture's group separator,
        ///     "1,757").</summary>
        private string Number(int value) => value.ToString("N0", _s.Culture);

        private int? RowOf(WalkEntry entry) => _rowOf.TryGetValue(entry.Info.FormId, out var row) ? row : null;

        private WalkEntry? EntryAt(int index) => index >= 0 && index < Entries.Count ? Entries[index] : null;

        private WalkEntry? FirstEntryOf(uint infoFormId)
        {
            foreach (var entry in Entries)
            {
                if (entry.Info.FormId == infoFormId)
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>
        ///     The base walk's line about one entry (the first), else its failing line after the walk's stop
        ///     (ResponseChoice.AfterStop, fix list S4), or null.
        /// </summary>
        private WalkLine? LineOf(WalkEntry entry)
        {
            foreach (var line in Split.Base.Walk.Concat(Split.Base.AfterStop))
            {
                if (line.Entries.Count == 1 && line.Entries[0] == entry.Index && !IsStop(line.Step))
                {
                    return line;
                }
            }

            return null;
        }

        private static bool IsStop(WalkStep step) =>
            step is WalkStep.Says or WalkStep.SaysOneAtRandom or WalkStep.SaysFirstThatPasses or WalkStep.Refused
                or WalkStep.Nothing;

        /// <summary>
        ///     A run of consecutive lines about responses that are no rows of the list, of one class: failing, open,
        ///     or passing. Flushed as ONE counted line, with the failures' reasons counted by line kind in its tooltip.
        /// </summary>
        private sealed class Run
        {
            private readonly List<WalkLine> _lines = [];

            internal bool Accepts(WalkLine line) => _lines.Count == 0 || ClassOf(_lines[0].Step) == ClassOf(line.Step);

            internal void Add(WalkLine line) => _lines.Add(line);

            internal void FlushInto(List<Item> items, Planner planner)
            {
                if (_lines.Count == 0)
                {
                    return;
                }

                var s = planner._s;
                var count = _lines.Count;
                var kind = ClassOf(_lines[0].Step);
                var key = kind switch
                {
                    LineClass.Fails => "Dialogue_Walk_Line_Hidden",
                    LineClass.Open => "Dialogue_Walk_Line_HiddenOpen",
                    _ => "Dialogue_Walk_Line_HiddenPasses"
                };
                var text = count == 1 ? s.GetString(key + "_One") : s.Format(key, count.ToString("N0", s.Culture));
                var rules = _lines.Select(line => line.Rule).Distinct().Select(planner.Provenance);
                var tip = string.Join(" ", rules);
                if (kind == LineClass.Fails)
                {
                    tip = Reasons(s) + " " + tip;
                }

                items.Add(new Item(text, tip, false));
                _lines.Clear();
            }

            /// <summary>"They fail: 142 on a condition, 1 on a quest that is not running." (counts above 0
            ///     only).</summary>
            private string Reasons(IStringCatalog s)
            {
                var link = _lines.Count(line => line.Text == "LinkFrom");
                var intelligence = _lines.Count(line => line.Text == "Intelligence");
                var quest = _lines.Count(line => line.Step == WalkStep.QuestNotRunning);
                var condition = _lines.Count - link - intelligence - quest;
                var parts = new List<string>();
                AddReason(condition, "Dialogue_Walk_HiddenTip_Condition");
                AddReason(quest, "Dialogue_Walk_HiddenTip_Quest");
                AddReason(link, "Dialogue_Walk_HiddenTip_LinkFrom");
                AddReason(intelligence, "Dialogue_Walk_HiddenTip_Intelligence");
                return s.Format("Dialogue_Walk_HiddenTip", string.Join(", ", parts));

                void AddReason(int value, string partKey)
                {
                    if (value > 0)
                    {
                        parts.Add(s.Format(partKey, value.ToString("N0", s.Culture)));
                    }
                }
            }

            private static LineClass ClassOf(WalkStep step) => step switch
            {
                WalkStep.DoesNotPass or WalkStep.QuestNotRunning => LineClass.Fails,
                WalkStep.DependsOnPlay or WalkStep.MayJoinPool or WalkStep.MayEndRandomRun or WalkStep.MayBeRefused =>
                    LineClass.Open,
                _ => LineClass.Passes
            };
        }

        /// <summary>One walk line before the cut: its words, its provenance, and whether the cut always keeps
        ///     it.</summary>
        private sealed record Item(string Text, string Provenance, bool Keep);

        private enum LineClass
        {
            Fails,
            Open,
            Passes
        }
    }
}
