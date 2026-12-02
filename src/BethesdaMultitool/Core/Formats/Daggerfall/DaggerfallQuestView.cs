using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One quest read the way the quest page and the listing's tasks section show it (the quest view design's slice Q3):
///     the program's actions as steps whose slots are rendered as the listing renders them, grouped by the state in
///     slot 0 into tasks (with the runs that show where file order and the grouping differ), the actions whose slot 0
///     is absent, and those whose slot 0 is neither; every message with the engine's role for its id, the places the
///     program uses it and its macros resolved in the game's lookup order; the media the program plays or shows; and
///     the quests op 8 starts.
/// </summary>
/// <remarks>
///     <para>
///         Every count is over COUNT.DAT's operand count, as the game resolves an action (the loader writes it over the
///         file's): a residue slot of the 8 retail op-7 records is a term like any other, shown in braces. Grouping is
///         BMT's presentation: the game walks every action in file order on each quest tick. The view adds no reading of
///         its own to the program's: names come from <see cref="DaggerfallQbnNames" />, values from a
///         <see cref="DaggerfallQuestReferenceIndex" /> when one is given, and how a task is worded from
///         <see cref="DaggerfallQuestRoles" />.
///     </para>
///     <para>
///         Retail, measured by the 2026-10-14 verifier with the same definitions: Steam 2,019 tasks, 1,242 with two or
///         more steps, 572 of them scattered (443 in exactly two runs); CD 2,050, 1,258 and 556.
///     </para>
/// </remarks>
internal sealed class DaggerfallQuestView
{
    private readonly Dictionary<(DaggerfallQbnSection, int, int), DaggerfallQuestReference> _byPlace;
    private readonly Dictionary<uint, DaggerfallQbnState> _firstStatesByHash;

    private DaggerfallQuestView(DaggerfallQuestFile quest, DaggerfallQuestReferenceIndex? index, Builder built)
    {
        Quest = quest;
        ReferenceIndex = index;
        References = built.References;
        Names = built.Names;
        Steps = built.Steps;
        Always = built.Always;
        Tasks = built.Tasks;
        Other = built.Other;
        Messages = built.Messages;
        Media = built.Media;
        Starts = built.Starts;
        _byPlace = built.ByPlace;
        _firstStatesByHash = built.FirstStatesByHash;
    }

    /// <summary>The quest the view reads.</summary>
    public DaggerfallQuestFile Quest { get; }

    /// <summary>The decoded program, or null for a quest whose QBN is absent or does not tile.</summary>
    public DaggerfallQbnFile? Program => Quest.Program;

    /// <summary>The install's reference index the view was built with, or null.</summary>
    public DaggerfallQuestReferenceIndex? ReferenceIndex { get; }

    /// <summary>
    ///     The program's values the index names (<see cref="DaggerfallQuestReferenceIndex.Resolve" />); empty without
    ///     one.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestReference> References { get; }

    /// <summary>The records' display names.</summary>
    public DaggerfallQbnNames Names { get; }

    /// <summary>One step per action, in file order.</summary>
    public IReadOnlyList<DaggerfallQuestStep> Steps { get; }

    /// <summary>The actions whose slot 0 is absent (-1), or null when there are none.</summary>
    public DaggerfallQuestTask? Always { get; }

    /// <summary>The tasks, in the order of their first step.</summary>
    public IReadOnlyList<DaggerfallQuestTask> Tasks { get; }

    /// <summary>The actions whose slot 0 is neither a state nor absent, or null when there are none.</summary>
    public DaggerfallQuestTask? Other { get; }

    /// <summary>
    ///     Every group in the order the listing and the page show them: the always group, the tasks, the others.
    /// </summary>
    public IEnumerable<DaggerfallQuestTask> Groups
    {
        get
        {
            if (Always is { } always)
            {
                yield return always;
            }

            foreach (var task in Tasks)
            {
                yield return task;
            }

            if (Other is { } other)
            {
                yield return other;
            }
        }
    }

    /// <summary>
    ///     Every QRC table entry in table order, then each id the program uses that the QRC lacks, in id order.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestMessage> Messages { get; }

    /// <summary>The sounds, movies and faces in action order, then the letters in item order.</summary>
    public IReadOnlyList<DaggerfallQuestMediaUse> Media { get; }

    /// <summary>The op 8 actions, in action order.</summary>
    public IReadOnlyList<DaggerfallQuestStart> Starts { get; }

    /// <summary>
    ///     Reads a quest. <paramref name="references" /> names the program's values from the install's data (none when
    ///     null); <paramref name="roles" /> words the tasks (<see cref="DaggerfallQuestRoles.Default" /> when null).
    /// </summary>
    public static DaggerfallQuestView Build(DaggerfallQuestFile quest, DaggerfallQuestReferenceIndex? references = null,
        DaggerfallQuestRoles? roles = null)
    {
        ArgumentNullException.ThrowIfNull(quest);

        return new DaggerfallQuestView(quest, references,
            new Builder(quest, references, roles ?? DaggerfallQuestRoles.Default));
    }

    /// <summary>
    ///     For each quest the views' op 8 ranges name, the quests whose ranges name it, in name order: the "started by"
    ///     side of the install's quests. Only ranges a reference index resolved name anything.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> StartedBy(IEnumerable<DaggerfallQuestView> views)
    {
        ArgumentNullException.ThrowIfNull(views);

        var starters = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in views)
        {
            foreach (var quest in view.Starts.SelectMany(start => start.Quests))
            {
                if (!starters.TryGetValue(quest, out var names))
                {
                    names = new SortedSet<string>(StringComparer.Ordinal);
                    starters[quest] = names;
                }

                names.Add(view.Quest.Name);
            }
        }

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (quest, names) in starters)
        {
            result[quest] = [.. names];
        }

        return result;
    }

    /// <summary>A record's display name (<see cref="DaggerfallQbnRecordName.Display" />).</summary>
    public string Label(DaggerfallQbnSection section, int index)
    {
        return Names.Of(section, index).Display;
    }

    /// <summary>
    ///     Each of <see cref="References" /> in one line, in the same order, as <c>classic text</c> prints them under a
    ///     quest's text (the owner's ruling of 2026-11-23: the printout lists what each quest refers to). A record
    ///     field's line is led by the record's display name (<see cref="Label" />), so the value reads against the
    ///     macro the text writes (<c>L0:castfort place 50026 = Daggerfall (exterior, Daggerfall region)</c>); an action
    ///     slot's by the action (<c>#61 sound 19 = DAGGER.SND entry 17, 6.89 s</c>). The DQST record's
    ///     <c>References</c> field keeps <see cref="DaggerfallQuestReference.Summary" />, led by the bare location.
    /// </summary>
    public IReadOnlyList<string> ReferenceLines()
    {
        return
        [
            .. References.Select(reference => reference.SummaryAt(reference.Section == DaggerfallQbnSection.Action
                ? reference.Location
                : Label(reference.Section, reference.RecordIndex)))
        ];
    }

    /// <summary>The first state in file order carrying a hash, as the clock-expiry lookup selects it.</summary>
    public DaggerfallQbnState? FirstStateWithHash(uint hash)
    {
        return _firstStatesByHash.GetValueOrDefault(hash);
    }

    /// <summary>
    ///     The reference the index gave a record field (<paramref name="slot" /> -1) or an action's slot, or null; the
    ///     first one when several sit at the same place.
    /// </summary>
    public DaggerfallQuestReference? ReferenceAt(DaggerfallQbnSection section, int index, int slot = -1)
    {
        return _byPlace.GetValueOrDefault((section, index, slot));
    }

    /// <summary>The ordinary message, followed by the op 29 question, with text sized for its surface.</summary>
    internal static string StepMessages(DaggerfallQbnAction action, DaggerfallTextFile? text,
        Func<string, string> format)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(format);
        return Describe(action.Message) + Describe(action.PromptMessage);

        string Describe(DaggerfallQbnMessageValue value)
        {
            var culture = CultureInfo.InvariantCulture;
            if (value.Kind == DaggerfallQbnMessageKind.None)
            {
                return string.Empty;
            }

            if (value.Kind == DaggerfallQbnMessageKind.EngineText)
            {
                return string.Create(culture, $"  engine text {value.Id}");
            }

            if (text is null)
            {
                return string.Create(culture, $"  message {value.Id}");
            }

            return text.FindById(value.Id) is { } record
                ? string.Create(culture, $"  message {value.Id} \"{format(record.Text)}\"")
                : string.Create(culture, $"  message {value.Id} (not in the QRC)");
        }
    }

    /// <summary>Builds the view's parts once, in the order they depend on each other.</summary>
    private sealed class Builder
    {
        private const int MessageExcerptLength = 60;

        private readonly DaggerfallQbnFile? _program;
        private readonly DaggerfallQuestRoles _roles;
        private readonly DaggerfallTextFile? _text;
        private readonly Dictionary<int, DaggerfallQbnClock[]> _timersByState;

        public Builder(DaggerfallQuestFile quest, DaggerfallQuestReferenceIndex? references, DaggerfallQuestRoles roles)
        {
            _program = quest.Program;
            _text = quest.Text;
            _roles = roles;
            FirstStatesByHash = new Dictionary<uint, DaggerfallQbnState>();
            foreach (var state in _program?.States ?? [])
            {
                FirstStatesByHash.TryAdd(state.Hash, state);
            }

            var timers = new Dictionary<int, List<DaggerfallQbnClock>>();
            foreach (var clock in _program?.Clocks ?? [])
            {
                if (!FirstStatesByHash.TryGetValue(clock.Hash, out var state))
                {
                    continue;
                }

                if (!timers.TryGetValue(state.Index, out var group))
                {
                    group = [];
                    timers.Add(state.Index, group);
                }

                group.Add(clock);
            }

            _timersByState = timers.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
            References = _program is { } program && references is not null ? references.Resolve(program) : [];
            Names = DaggerfallQbnNames.Resolve(quest, References);
            ByPlace = new Dictionary<(DaggerfallQbnSection, int, int), DaggerfallQuestReference>();
            foreach (var reference in References)
            {
                ByPlace.TryAdd((reference.Section, reference.RecordIndex, reference.Slot), reference);
            }

            Steps = _program is null ? [] : _program.Actions.Select(Step).ToArray();
            var groups = Group(Steps);
            Always = groups.Always;
            Tasks = groups.Tasks;
            Other = groups.Other;
            Messages = BuildMessages();
            Media = BuildMedia();
            Starts = [.. Steps.Where(step => step.Opcode == 8).Select(Start)];
        }

        public IReadOnlyList<DaggerfallQuestReference> References { get; }

        public DaggerfallQbnNames Names { get; }

        public Dictionary<(DaggerfallQbnSection, int, int), DaggerfallQuestReference> ByPlace { get; }

        public Dictionary<uint, DaggerfallQbnState> FirstStatesByHash { get; }

        public DaggerfallQuestStep[] Steps { get; }

        public DaggerfallQuestTask? Always { get; }

        public DaggerfallQuestTask[] Tasks { get; }

        public DaggerfallQuestTask? Other { get; }

        public DaggerfallQuestMessage[] Messages { get; }

        public DaggerfallQuestMediaUse[] Media { get; }

        public DaggerfallQuestStart[] Starts { get; }

        private DaggerfallQuestStep Step(DaggerfallQbnAction action)
        {
            var owner = action.Owner is { } first
                ? Term(first, PlainText(first), DaggerfallQbnOperandUnit.None, null)
                : null;
            var terms = action.Operands.Skip(1).Select(operand => UnitTerm(action, operand)).ToArray();
            return new DaggerfallQuestStep(action, _program!.Opcodes.DispatchOf(action.Opcode), owner, terms,
                _roles.RoleOf(action.Opcode), StepMessages(action, _text, Excerpt));
        }

        private DaggerfallQuestTerm Term(DaggerfallQbnOperand operand, string text, DaggerfallQbnOperandUnit unit,
            DaggerfallQuestReference? reference)
        {
            return new DaggerfallQuestTerm(operand, RecordOf(operand), unit, reference, text);
        }

        /// <summary>
        ///     A slot of an action: with its unit where the handler fixes one and the slot holds an immediate that is not
        ///     residue (<see cref="DaggerfallQbnOpcodes.UnitOf" />), else as stored.
        /// </summary>
        private DaggerfallQuestTerm UnitTerm(DaggerfallQbnAction action, DaggerfallQbnOperand operand)
        {
            var unit = DaggerfallQbnOpcodes.UnitOf(action.Opcode, operand.Slot);
            if (unit == DaggerfallQbnOperandUnit.None || operand.Kind != DaggerfallQbnOperandKind.Immediate ||
                operand.IsResidue)
            {
                return Term(operand, PlainText(operand), DaggerfallQbnOperandUnit.None, null);
            }

            var culture = CultureInfo.InvariantCulture;
            var value = operand.StoredValue;
            var reference = ByPlace.GetValueOrDefault((DaggerfallQbnSection.Action, action.Index, operand.Slot));
            var text = unit switch
            {
                DaggerfallQbnOperandUnit.SoundId =>
                    string.Create(culture, $"sound {value}") + OperandNote(reference, null),
                DaggerfallQbnOperandUnit.IntervalMinutes => string.Create(culture, $"every {value} min"),
                DaggerfallQbnOperandUnit.MovieNumber => string.Create(culture, $"movie {value}") +
                                                        OperandNote(reference,
                                                            DaggerfallQuestReferenceIndex.MovieFileName(value)),
                DaggerfallQbnOperandUnit.QuestFirst => string.Create(culture, $"quest {value}"),
                DaggerfallQbnOperandUnit.QuestLast => string.Create(culture, $"to {value}") + QuestNote(action, value),
                _ => PlainText(operand)
            };
            return Term(operand, text, unit, reference);
        }

        /// <summary>A slot as stored: a value, a record, <c>-</c> or <c>~</c>, in braces when it is residue.</summary>
        private string PlainText(DaggerfallQbnOperand operand)
        {
            var rendered = operand.Kind switch
            {
                DaggerfallQbnOperandKind.Immediate => operand.StoredValue.ToString(CultureInfo.InvariantCulture),
                DaggerfallQbnOperandKind.Absent => "-",
                DaggerfallQbnOperandKind.AbsentListEntry => "~",
                _ => ReferenceText(operand)
            };
            return operand.IsResidue ? "{" + rendered + "}" : rendered;
        }

        private string ReferenceText(DaggerfallQbnOperand operand)
        {
            var negation = operand.IsNegated ? "not " : string.Empty;
            if (RecordOf(operand) is { } record)
            {
                return negation + Names.Of(record.Section, record.Index).Display;
            }

            return negation +
                   string.Create(CultureInfo.InvariantCulture, $"?{operand.Section}:{operand.RecordIndex}");
        }

        private DaggerfallQbnRecord? RecordOf(DaggerfallQbnOperand operand)
        {
            if (operand.Kind != DaggerfallQbnOperandKind.Reference || !DaggerfallQbnSections.IsDefined(operand.Section))
            {
                return null;
            }

            return _program?.Record((DaggerfallQbnSection)operand.Section, operand.RecordIndex);
        }

        /// <summary>
        ///     The parenthesized name of a unit slot's value: the reference's text when the index resolved it, else
        ///     <paramref name="fallback" /> (the file name the handler formats, which needs no index), else nothing.
        /// </summary>
        private static string OperandNote(DaggerfallQuestReference? reference, string? fallback)
        {
            if (reference is not null && reference.Status != DaggerfallQuestReferenceStatus.Unavailable)
            {
                return " (" + reference.Text + ")";
            }

            return fallback is null ? string.Empty : " (" + fallback + ")";
        }

        /// <summary>
        ///     Op 8's quests, after its last number: the reference of its first slot, else the formatted names.
        /// </summary>
        private string QuestNote(DaggerfallQbnAction action, int last)
        {
            var first = action.Operands[1];
            if (first.Kind != DaggerfallQbnOperandKind.Immediate || first.IsResidue)
            {
                return string.Empty;
            }

            return OperandNote(ByPlace.GetValueOrDefault((DaggerfallQbnSection.Action, action.Index, first.Slot)),
                DaggerfallQuestReferenceIndex.QuestRange(first.StoredValue, last));
        }

        private static string Excerpt(string value)
        {
            var line = value.Replace('\n', ' ').Replace('\r', ' ').Trim();
            return line.Length <= MessageExcerptLength ? line : line[..(MessageExcerptLength - 3)] + "...";
        }

        private (DaggerfallQuestTask? Always, DaggerfallQuestTask[] Tasks, DaggerfallQuestTask? Other) Group(
            DaggerfallQuestStep[] steps)
        {
            var always = new List<DaggerfallQuestStep>();
            var other = new List<DaggerfallQuestStep>();
            var tasks = new Dictionary<int, List<DaggerfallQuestStep>>();
            var order = new List<int>();
            foreach (var step in steps)
            {
                if (step.Owner is { IsStateReference: true } owner)
                {
                    var state = owner.Operand.RecordIndex;
                    if (!tasks.TryGetValue(state, out var list))
                    {
                        list = [];
                        tasks[state] = list;
                        order.Add(state);
                    }

                    list.Add(step);
                }
                else if (step.Owner is { Kind: DaggerfallQbnOperandKind.Absent })
                {
                    always.Add(step);
                }
                else
                {
                    other.Add(step);
                }
            }

            var grouped = order.Select(state => BuildTask(state, tasks[state])).ToArray();
            return (Special(DaggerfallQuestGroupKind.Always, always), grouped,
                Special(DaggerfallQuestGroupKind.Other, other));
        }

        private static DaggerfallQuestTask? Special(DaggerfallQuestGroupKind kind, List<DaggerfallQuestStep> steps)
        {
            var label = kind == DaggerfallQuestGroupKind.Always ? "always" : "other";
            return steps.Count == 0 ? null : new DaggerfallQuestTask(kind, -1, null, label, steps, []);
        }

        private DaggerfallQuestTask BuildTask(int stateIndex, List<DaggerfallQuestStep> steps)
        {
            var program = _program!;
            var state = program.Record(DaggerfallQbnSection.State, stateIndex) as DaggerfallQbnState;
            var label = state is null
                ? string.Create(CultureInfo.InvariantCulture, $"?{(int)DaggerfallQbnSection.State}:{stateIndex}")
                : Names.Of(DaggerfallQbnSection.State, stateIndex).Display;

            // This index was built once in file order, retaining the first-state rule for hash collisions.
            var timers = _timersByState.GetValueOrDefault(stateIndex) ?? [];
            return new DaggerfallQuestTask(DaggerfallQuestGroupKind.Task, stateIndex, state, label, steps, timers);
        }

        private DaggerfallQuestMessage[] BuildMessages()
        {
            var messages = new List<DaggerfallQuestMessage>();
            var uses = _program?.MessageReferences ?? [];
            // Duplicate QRC ids retain separate text entries, but share the same ordered use list. Avoid copying
            // every action reference for every duplicate entry in a malformed or deliberately repetitive QRC.
            var usesById = uses.GroupBy(use => use.MessageId)
                .ToDictionary(group => group.Key, group => group.Select(Use).ToArray());
            if (_text is { } text)
            {
                var repeats = text.Records.GroupBy(record => record.Id)
                    .ToDictionary(group => group.Key, group => group.Count());
                messages.AddRange(text.Records.Select(record =>
                    new DaggerfallQuestMessage(record.Id, record, repeats[record.Id] > 1,
                        usesById.GetValueOrDefault(record.Id) ?? [],
                        MacrosOf(record))));
            }

            // Ids the program uses that the QRC does not hold (MessageMissing; none in retail), in id order.
            var missing = usesById.Keys.Order()
                .Where(id => _text?.FindById(id) is null);
            messages.AddRange(missing.Select(id => new DaggerfallQuestMessage(id, null, false, usesById[id], [])));
            return [.. messages];
        }

        private DaggerfallQuestMessageUse Use(DaggerfallQbnMessageReference use)
        {
            var section = use.Source switch
            {
                DaggerfallQbnMessageSource.ItemMessage1 or DaggerfallQbnMessageSource.ItemMessage2 =>
                    DaggerfallQbnSection.Item,
                DaggerfallQbnMessageSource.NpcMessage1 or DaggerfallQbnMessageSource.NpcMessage2 =>
                    DaggerfallQbnSection.Npc,
                DaggerfallQbnMessageSource.PlaceMessage1 or DaggerfallQbnMessageSource.PlaceMessage2 =>
                    DaggerfallQbnSection.Place,
                _ => DaggerfallQbnSection.Action
            };
            if (section != DaggerfallQbnSection.Action)
            {
                return new DaggerfallQuestMessageUse(use.Source, use.RecordIndex,
                    Names.Of(section, use.RecordIndex).Display, null);
            }

            var opcode = use.RecordIndex >= 0 && use.RecordIndex < Steps.Length
                ? Steps[use.RecordIndex].DisplayName
                : null;
            return new DaggerfallQuestMessageUse(use.Source, use.RecordIndex,
                string.Create(CultureInfo.InvariantCulture, $"#{use.RecordIndex}"), opcode);
        }

        private DaggerfallQuestMacro[] MacrosOf(DaggerfallTextRecord record)
        {
            return
            [
                .. DaggerfallQrcMacroScanner.Scan(record.Raw.Span).Select(macro =>
                {
                    // The game's lookup: items, places, NPCs, foes, clocks, the first match (never states).
                    var target = _program?.FindByHash(macro.Hash) is [var first, ..] ? first : null;
                    var label = target is null ? null : Names.Of(target.Section, target.Index).Display;
                    return new DaggerfallQuestMacro(macro, target, label);
                })
            ];
        }

        private DaggerfallQuestMediaUse[] BuildMedia()
        {
            var media = new List<DaggerfallQuestMediaUse>();
            foreach (var step in Steps)
            {
                if (MediaOf(step) is { } use)
                {
                    media.Add(use);
                }
            }

            foreach (var item in _program?.Items ?? [])
            {
                if (item.IsLetter)
                {
                    media.Add(new DaggerfallQuestMediaUse
                    {
                        Kind = DaggerfallQuestMediaKind.Letter,
                        RecordIndex = item.Index,
                        Subject = Names.Of(DaggerfallQbnSection.Item, item.Index).Display,
                        MessageId = item.Message2 == 0 ? null : (int?)item.Message2
                    });
                }
            }

            return [.. media];
        }

        private static DaggerfallQuestMediaUse? MediaOf(DaggerfallQuestStep step)
        {
            return step.Opcode switch
            {
                60 or 84 => SoundUse(step),
                50 => MovieUse(step),
                55 or 63 => FaceUse(step),
                _ => null
            };
        }

        private static DaggerfallQuestMediaUse SoundUse(DaggerfallQuestStep step)
        {
            var slot1 = step.Terms.Count > 0 ? step.Terms[0] : null;
            var every = step.Opcode == 84;
            return new DaggerfallQuestMediaUse
            {
                Kind = DaggerfallQuestMediaKind.Sound,
                RecordIndex = step.Index,
                Subject = Subject(step),
                Value = UnitValue(slot1, DaggerfallQbnOperandUnit.SoundId),
                IntervalMinutes = every && step.Terms.Count > 1
                    ? UnitValue(step.Terms[1], DaggerfallQbnOperandUnit.IntervalMinutes)
                    : null,
                Chance = every ? step.Chance : null,
                Reference = slot1?.Reference
            };
        }

        private static DaggerfallQuestMediaUse MovieUse(DaggerfallQuestStep step)
        {
            var slot1 = step.Terms.Count > 0 ? step.Terms[0] : null;
            return new DaggerfallQuestMediaUse
            {
                Kind = DaggerfallQuestMediaKind.Movie,
                RecordIndex = step.Index,
                Subject = Subject(step),
                Value = UnitValue(slot1, DaggerfallQbnOperandUnit.MovieNumber),
                Reference = slot1?.Reference
            };
        }

        private static DaggerfallQuestMediaUse FaceUse(DaggerfallQuestStep step)
        {
            // Op 55's worker takes KIDS00I0 for a non-Monster of faction 514; op 63 hands it a foe, a Monster object.
            IReadOnlyList<string> sheets = step.Opcode == 55
                ? [.. DaggerfallQuestMediaUse.FaceSheets, DaggerfallQuestMediaUse.KidsSheet]
                : DaggerfallQuestMediaUse.FaceSheets;
            return new DaggerfallQuestMediaUse
            {
                Kind = DaggerfallQuestMediaKind.Face,
                RecordIndex = step.Index,
                Subject = Subject(step),
                Target = step.Terms.Count > 0 ? step.Terms[0] : null,
                Sheets = sheets
            };
        }

        private static string Subject(DaggerfallQuestStep step)
        {
            return string.Create(CultureInfo.InvariantCulture, $"#{step.Index}");
        }

        private static int? UnitValue(DaggerfallQuestTerm? term, DaggerfallQbnOperandUnit unit)
        {
            return term is not null && term.Unit == unit ? term.Operand.StoredValue : null;
        }

        private DaggerfallQuestStart Start(DaggerfallQuestStep step)
        {
            var first = step.Terms.Count > 0 ? UnitValue(step.Terms[0], DaggerfallQbnOperandUnit.QuestFirst) : null;
            var last = step.Terms.Count > 1 ? UnitValue(step.Terms[1], DaggerfallQbnOperandUnit.QuestLast) : null;
            return new DaggerfallQuestStart(step.Index, first, last,
                ByPlace.GetValueOrDefault((DaggerfallQbnSection.Action, step.Index, 1)));
        }
    }
}
