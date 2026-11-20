using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Reads one <see cref="FalloutScriptFile" /> into its <see cref="FalloutConversation" /> (DESIGN-F12 section 4).
///     Everything is path logic over the statements; nothing is evaluated and the executables were not read for it.
///     <list type="bullet">
///         <item>
///             THE STEP of a procedure: its events in code order with every static call entered (depth
///             <see cref="MaximumDepth" />; a procedure already on the path is not entered again and the step says
///             so; at most <see cref="MaximumEvents" /> events), each with the guards of every call that led to it and
///             its own.
///         </item>
///         <item>
///             MOMENTS: lines, floats and run-time calls in walk order. Two rows are ALTERNATIVES when one <c>if</c>
///             on one path holds them on opposite sides. A row's moment is 1 + the highest moment of the EARLIER rows
///             that are not its alternatives (1 when every earlier row is one); its letter is its place within that
///             moment. (DESIGN-F12 section 4's rule, "join the current moment, else start the next", numbered a row
///             of an else path as following a line only the then path says: BOSLORI.boslori18; corrected here.) What
///             gsay_reply does when called twice on one path is NOT KNOWN: moment 2 says only that the script runs it
///             after moment 1.
///         </item>
///         <item>
///             OPTIONS are offered under the last line(s) before them in the walk that can be on their path (each
///             alternative of that moment gets them); with no such line, under one "No new line" row.
///         </item>
///         <item>A step with no row at all is one "No reply follows." row.</item>
///     </list>
///     Measured with the package's model of this reader on the two CDs (November 20, 2026), steps with a line over
///     the steps and the option targets: 6,209 and 11,067; one line 4,988 and 8,593; alternatives of one moment 926 and
///     2,300; a sequence 295 and 174.
/// </summary>
internal static class FalloutConversationReader
{
    /// <summary>The deepest call a step enters.</summary>
    public const int MaximumDepth = 6;

    /// <summary>The most events a step walks.</summary>
    public const int MaximumEvents = 600;

    /// <summary>The order in which a target step's rows decide what an option leads to.</summary>
    private static readonly FalloutStepRowKind[] OutcomeOrder =
    [
        FalloutStepRowKind.Line, FalloutStepRowKind.NoNewLine, FalloutStepRowKind.RunTimeCall,
        FalloutStepRowKind.Float
    ];

    /// <summary>Reads a script's conversation.</summary>
    /// <param name="file">The script.</param>
    /// <param name="stem">Its file stem (<c>KILLIAN</c>), which names it in <c>SCRIPTS.LST</c>.</param>
    /// <param name="context">What is known of its install.</param>
    /// <returns>The conversation (one without steps when no reply or option is reached).</returns>
    public static FalloutConversation Read(FalloutScriptFile file, string stem, FalloutConversationContext context)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        ArgumentNullException.ThrowIfNull(context);
        var events = new Dictionary<int, IReadOnlyList<FalloutScriptEvent>>();
        for (var i = 1; i < file.Procedures.Count; i++)
        {
            if (FalloutScriptEvents.OwnsBody(file, i))
            {
                events[i] = FalloutScriptEvents.Of(file, file.Procedures[i]);
            }
        }

        var reach = FalloutScriptReach.Of(file, events);
        var lines = context.List?.LinesOf(stem) ?? Array.Empty<FalloutScriptListEntry>();
        var listed = lines.Count > 0;
        var maps = context.MapsOf?.Invoke([.. lines.Select(line => line.Line)]) ?? Array.Empty<string>();
        var words = new FalloutConditionWords(file, context.Names, maps, context.Strings);
        var messages = new FalloutMessageReader(file, listed, context.Messages, StoredConstants(file, events), words);
        var walker = new Walker(file, events, reach, words, messages);

        var ordered = events.Keys.Order().ToList();
        var withLine = ordered.Where(i => Owns(events[i], FalloutScriptEventKind.Line)).ToList();
        var hasCalls = ordered.Any(i => SaysOrOffers(events[i]));
        var reached = ordered.Where(reach.Reached.Contains).ToList();
        var hasConversation = reached.Any(i => SaysOrOffers(events[i]));
        var holders = reached.Where(i => Owns(events[i], FalloutScriptEventKind.Start)).ToList();
        var nodes = reached.Where(i => !holders.Contains(i) && SaysOrOffers(events[i])).ToList();
        var targets = new HashSet<int>();
        var candidates = new HashSet<int>();
        foreach (var scriptEvent in reached.SelectMany(i => events[i]))
        {
            if (scriptEvent.Kind == FalloutScriptEventKind.Option
                && FalloutScriptEvents.TargetOf(file, scriptEvent) is { } target && events.ContainsKey(target))
            {
                targets.Add(target);
            }
            else if (scriptEvent.Kind == FalloutScriptEventKind.RunTimeCall)
            {
                candidates.UnionWith(reach.CandidatesOf(scriptEvent.Statement.Callee));
            }
        }

        var choices = targets.Union(candidates).Where(i => !holders.Contains(i) && !nodes.Contains(i)).Order()
            .ToList();
        List<FalloutStep> steps = [];
        List<FalloutStep> choiceSteps = [];
        if (hasConversation)
        {
            steps.AddRange(holders.Select(i => walker.Step(i, FalloutStepKind.Start)));
            steps.AddRange(nodes.Select(i => walker.Step(i, FalloutStepKind.Node)));
            choiceSteps.AddRange(choices.Select(i => walker.Step(i, FalloutStepKind.Choice)));
        }

        var all = steps.Concat(choiceSteps).ToList();
        var floatsInSteps = all.SelectMany(step => step.Rows)
            .Where(row => row.Kind == FalloutStepRowKind.Float)
            .Select(row => (row.Procedure, row.Offset)).ToHashSet();
        var floatEvents = ordered.SelectMany(i => events[i]).Where(e => e.Kind == FalloutScriptEventKind.Float)
            .ToList();
        var first = lines.Count > 0 ? lines[0] : null;
        return new FalloutConversation
        {
            Stem = stem,
            Name = first?.Stem ?? stem,
            Comment = first?.Comment ?? string.Empty,
            Listed = listed,
            ListNumbers = [.. lines.Select(line => line.ListNumber)],
            Game = file.Game,
            ProcedureCount = file.Procedures.Count,
            ProceduresWithLine = withLine,
            NotReached = [.. withLine.Where(i => !reach.Reached.Contains(i)).Select(file.ProcedureName)],
            HasReplyOrOption = hasCalls,
            HasConversation = hasConversation,
            Reach = reach,
            Steps = steps,
            ChoiceSteps = choiceSteps,
            OptionTargets = targets,
            OptionOutcomes = hasConversation ? OutcomesOf(file, reached, events, all) : [],
            Floats = [.. floatEvents.Select(e => SpeakerOf(FalloutScriptEvents.ArgumentOf(e, 0)))],
            FloatsOutsideSteps = floatEvents.Count(e => !floatsInSteps.Contains((e.Procedure, e.Offset))),
            MessageWindowLines = ordered.SelectMany(i => events[i])
                .Count(e => e.Kind == FalloutScriptEventKind.MessageWindow)
        };
    }

    /// <summary>Who a float is said by, from its first argument.</summary>
    /// <param name="first">The float's object argument.</param>
    /// <returns>The speaker, the player, or another object.</returns>
    public static FalloutFloatSpeaker SpeakerOf(FalloutScriptExpression? first)
    {
        return first switch
        {
            { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.SelfValue, Arguments.Count: 0 } =>
                FalloutFloatSpeaker.Speaker,
            { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.DudeValue, Arguments.Count: 0 } =>
                FalloutFloatSpeaker.Player,
            _ => FalloutFloatSpeaker.OtherObject
        };
    }

    /// <summary>
    ///     How many MOMENTS a list of rows makes by the rule above (used over a step's lines alone for the census of
    ///     "one line", "alternatives of one moment" and "a sequence").
    /// </summary>
    /// <param name="rows">The rows, in walk order.</param>
    /// <returns>The number of moments.</returns>
    public static int CountMoments(IReadOnlyList<FalloutStepRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var moments = new List<int>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            moments.Add(MomentOf(rows[i].Guards, rows.Take(i).Select(row => row.Guards).ToList(), moments));
        }

        return moments.Count == 0 ? 0 : moments.Max();
    }

    /// <summary>
    ///     A row's moment: 1 + the highest moment of the earlier rows that are not its alternatives, 1 when every
    ///     earlier row is one.
    /// </summary>
    /// <param name="guards">The row's guards.</param>
    /// <param name="earlier">The earlier rows' guards, in walk order.</param>
    /// <param name="moments">The earlier rows' moments, in the same order.</param>
    /// <returns>The moment.</returns>
    public static int MomentOf(
        IReadOnlyList<FalloutGuardTerm> guards, IReadOnlyList<IReadOnlyList<FalloutGuardTerm>> earlier,
        IReadOnlyList<int> moments)
    {
        ArgumentNullException.ThrowIfNull(guards);
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(moments);
        var highest = 0;
        for (var i = 0; i < earlier.Count; i++)
        {
            if (moments[i] > highest && !FalloutGuardTerm.AreAlternatives(earlier[i], guards))
            {
                highest = moments[i];
            }
        }

        return highest + 1;
    }

    private static bool Owns(IReadOnlyList<FalloutScriptEvent> events, FalloutScriptEventKind kind)
    {
        return events.Any(e => e.Kind == kind);
    }

    private static bool SaysOrOffers(IReadOnlyList<FalloutScriptEvent> events)
    {
        return events.Any(e => e.Kind is FalloutScriptEventKind.Line or FalloutScriptEventKind.Option);
    }

    private static Dictionary<int, IReadOnlyList<int>> StoredConstants(
        FalloutScriptFile file, Dictionary<int, IReadOnlyList<FalloutScriptEvent>> events)
    {
        var stored = new Dictionary<int, List<int>>();
        foreach (var procedure in events.Keys.OrderBy(i => file.Procedures[i].BodyOffset))
        {
            foreach (var scriptEvent in events[procedure])
            {
                if (scriptEvent.Kind == FalloutScriptEventKind.Store
                    && scriptEvent.Statement.Arguments[0].TryGetInteger(out var value)
                    && scriptEvent.Statement.Arguments[1].TryGetInteger(out var variable))
                {
                    if (!stored.TryGetValue(variable, out var list))
                    {
                        list = [];
                        stored[variable] = list;
                    }

                    list.Add(value);
                }
            }
        }

        return stored.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value);
    }

    private static List<FalloutStepRowKind?> OutcomesOf(
        FalloutScriptFile file, List<int> reached, Dictionary<int, IReadOnlyList<FalloutScriptEvent>> events,
        List<FalloutStep> steps)
    {
        var byProcedure = steps.ToDictionary(step => step.Procedure);
        var outcomes = new List<FalloutStepRowKind?>();
        foreach (var scriptEvent in reached.SelectMany(i => events[i]))
        {
            if (scriptEvent.Kind != FalloutScriptEventKind.Option)
            {
                continue;
            }

            if (FalloutScriptEvents.TargetOf(file, scriptEvent) is not { } target
                || !byProcedure.TryGetValue(target, out var step))
            {
                outcomes.Add(null);
                continue;
            }

            var kinds = step.Rows.Select(row => row.Kind).ToList();
            outcomes.Add(OutcomeOrder.Where(kinds.Contains).Select(kind => (FalloutStepRowKind?)kind).FirstOrDefault()
                         ?? FalloutStepRowKind.NoReply);
        }

        return outcomes;
    }

    /// <summary>Walks the steps of one script and builds their rows.</summary>
    private sealed class Walker(
        FalloutScriptFile file,
        Dictionary<int, IReadOnlyList<FalloutScriptEvent>> events,
        FalloutScriptReach reach,
        FalloutConditionWords words,
        FalloutMessageReader messages)
    {
        private readonly Dictionary<(int, FalloutScriptGuardSide), FalloutDialogueTerm> _terms = [];

        public FalloutStep Step(int procedure, FalloutStepKind kind)
        {
            var walked = new List<Walked>();
            Walk(procedure, 0, [], [], [], walked);
            var rows = new List<RowBuilder>();
            RowBuilder? noLine = null;
            var stores = new List<(int Variable, int Value, IReadOnlyList<FalloutGuardTerm> Guards)>();

            void Add(RowBuilder row)
            {
                var moment = MomentOf(row.Guards, [.. rows.Select(other => other.Guards)],
                    [.. rows.Select(other => other.Moment)]);
                row.Moment = moment;
                row.Place = rows.Count(other => other.Moment == moment) + 1;
                rows.Add(row);
            }

            foreach (var item in walked)
            {
                switch (item.Event.Kind)
                {
                    case FalloutScriptEventKind.Store when !item.NotEntered:
                        if (item.Event.Statement.Arguments[0].TryGetInteger(out var value))
                        {
                            stores.Add((ConstantOf(item.Event.Statement.Arguments[1]), value, item.Guards));
                        }

                        break;
                    case FalloutScriptEventKind.Line or FalloutScriptEventKind.Float
                        or FalloutScriptEventKind.RunTimeCall when !item.NotEntered:
                        Add(new RowBuilder(item.Event, item.Guards, StoresOnPath(stores, item.Guards)));
                        break;
                    case FalloutScriptEventKind.Option:
                        var attachedTo = AttachTo(rows, item.Guards);
                        if (attachedTo.Count == 0)
                        {
                            if (noLine is null)
                            {
                                noLine = new RowBuilder(null, [], []);
                                Add(noLine);
                            }

                            attachedTo.Add(noLine);
                        }

                        foreach (var row in attachedTo)
                        {
                            row.Options.Add(item);
                        }

                        break;
                }
            }

            if (rows.Count == 0)
            {
                Add(new RowBuilder(null, [], []));
            }

            var sizes = rows.GroupBy(row => row.Moment).ToDictionary(group => group.Key, group => group.Count());
            var built = rows.Select(row => Build(row, sizes[row.Moment] > 1)).ToList();
            var notEntered = walked.Where(item => item.NotEntered)
                .Select(item => file.ProcedureName(item.Event.Callee ?? -1)).ToList();
            return new FalloutStep(kind, procedure, file.ProcedureName(procedure), built, notEntered,
                walked.Count >= MaximumEvents);
        }

        private static List<RowBuilder> AttachTo(List<RowBuilder> rows, IReadOnlyList<FalloutGuardTerm> guards)
        {
            var lines = rows.Where(row => row.Event?.Kind == FalloutScriptEventKind.Line).ToList();
            foreach (var moment in lines.Select(row => row.Moment).Distinct().OrderDescending())
            {
                var fit = lines
                    .Where(row => row.Moment == moment && !FalloutGuardTerm.AreAlternatives(row.Guards, guards))
                    .ToList();
                if (fit.Count > 0)
                {
                    return fit;
                }
            }

            return [];
        }

        /// <summary>
        ///     The earlier stores that can be on a row's path: never one an <c>if</c> holds on the side opposite to the
        ///     row; a store under a guard the row lacks keeps that guard's short form as its condition.
        /// </summary>
        private List<(int Variable, int Value, string? Condition)> StoresOnPath(
            List<(int Variable, int Value, IReadOnlyList<FalloutGuardTerm> Guards)> stores,
            IReadOnlyList<FalloutGuardTerm> guards)
        {
            var onPath = new List<(int Variable, int Value, string? Condition)>();
            foreach (var store in stores)
            {
                if (FalloutGuardTerm.AreAlternatives(store.Guards, guards))
                {
                    continue;
                }

                var own = store.Guards
                    .Where(guard => !guards.Any(other => other.SameIf(guard) && other.Side == guard.Side)).ToList();
                string? condition = null;
                if (own.Count > 0)
                {
                    var innermost = own[^1].Condition;
                    var more = own.Count - 1 + innermost.ExtraTerms;
                    condition = more > 0
                        ? words.Strings.Format("Dialogue_Fallout_ShortMore", innermost.Short,
                            more.ToString(System.Globalization.CultureInfo.InvariantCulture))
                        : innermost.Short;
                }

                onPath.Add((store.Variable, store.Value, condition));
            }

            return onPath;
        }

        private static int ConstantOf(FalloutScriptExpression expression)
        {
            return expression.TryGetInteger(out var value) ? value : -1;
        }

        private void Walk(
            int procedure, int depth, List<int> path, List<int> stack, List<FalloutGuardTerm> prefix,
            List<Walked> walked)
        {
            if (!events.TryGetValue(procedure, out var own) || walked.Count >= MaximumEvents)
            {
                return;
            }

            foreach (var scriptEvent in own)
            {
                if (walked.Count >= MaximumEvents)
                {
                    break;
                }

                var guards = new List<FalloutGuardTerm>(prefix);
                foreach (var guard in scriptEvent.Guards)
                {
                    guards.Add(new FalloutGuardTerm(path, guard.IfOffset, guard.Side, procedure, Term(guard)));
                }

                switch (scriptEvent.Kind)
                {
                    case FalloutScriptEventKind.Call when scriptEvent.Callee is { } callee:
                        if (callee == procedure || stack.Contains(callee) || depth >= MaximumDepth)
                        {
                            walked.Add(new Walked(scriptEvent, guards, true));
                        }
                        else
                        {
                            Walk(callee, depth + 1, [.. path, scriptEvent.Offset], [.. stack, procedure], guards,
                                walked);
                        }

                        break;
                    case FalloutScriptEventKind.Line or FalloutScriptEventKind.Option or FalloutScriptEventKind.Float
                        or FalloutScriptEventKind.RunTimeCall or FalloutScriptEventKind.Start
                        or FalloutScriptEventKind.Store:
                        walked.Add(new Walked(scriptEvent, guards, false));
                        break;
                }
            }
        }

        private FalloutDialogueTerm Term(FalloutScriptGuard guard)
        {
            var key = (guard.IfOffset, guard.Side);
            if (!_terms.TryGetValue(key, out var term))
            {
                term = words.Guard(guard.Branch.Condition, guard.Side);
                _terms[key] = term;
            }

            return term;
        }

        private FalloutStepRow Build(RowBuilder row, bool lettered)
        {
            var label = row.Moment.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (lettered)
            {
                label += row.Place <= 26
                    ? new string((char)('a' + row.Place - 1), 1)
                    : "." + row.Place.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var options = row.Options.Select(option => BuildOption(option, row)).ToList();
            if (row.Event is not { } scriptEvent)
            {
                var kind = options.Count > 0 ? FalloutStepRowKind.NoNewLine : FalloutStepRowKind.NoReply;
                return new FalloutStepRow(kind, row.Moment, label, null, null, null, null, null, null, null, [],
                    options, [], [], null, null);
            }

            var name = file.OpcodeTable.DisplayName(scriptEvent.Value);
            var where = file.ProcedureName(scriptEvent.Procedure);
            var first = FalloutScriptEvents.ArgumentOf(scriptEvent, 0);
            var second = FalloutScriptEvents.ArgumentOf(scriptEvent, 1);
            switch (scriptEvent.Kind)
            {
                case FalloutScriptEventKind.Float:
                    {
                        var speaker = SpeakerOf(first);
                        return new FalloutStepRow(FalloutStepRowKind.Float, row.Moment, label, scriptEvent.Procedure,
                            where, scriptEvent.Offset, name, messages.OfText(second, row.Stores), speaker,
                            speaker == FalloutFloatSpeaker.OtherObject ? words.Text(first) : null, row.Guards, options, [],
                            [], null, null);
                    }

                case FalloutScriptEventKind.RunTimeCall:
                    {
                        var candidates = reach.CandidatesOf(scriptEvent.Statement.Callee);
                        return new FalloutStepRow(FalloutStepRowKind.RunTimeCall, row.Moment, label, scriptEvent.Procedure,
                            where, scriptEvent.Offset, name, null, null, null, row.Guards, options, candidates,
                            [.. candidates.Select(file.ProcedureName)], words.Text(scriptEvent.Statement.Callee), null);
                    }

                default:
                    {
                        var reaction = scriptEvent.Value == FalloutScriptEvents.MessageValue
                            ? words.Text(FalloutScriptEvents.ArgumentOf(scriptEvent, 2))
                            : null;
                        return new FalloutStepRow(FalloutStepRowKind.Line, row.Moment, label, scriptEvent.Procedure,
                            where, scriptEvent.Offset, name, messages.Of(first, second, row.Stores), null, null,
                            row.Guards, options, [], [], null, reaction);
                    }
            }
        }

        private FalloutStepOption BuildOption(Walked option, RowBuilder row)
        {
            var scriptEvent = option.Event;
            var intelligence = scriptEvent.Value == FalloutScriptEvents.IntelligenceOptionValue;
            var shift = intelligence ? 1 : 0;
            var message = messages.Of(FalloutScriptEvents.ArgumentOf(scriptEvent, shift),
                FalloutScriptEvents.ArgumentOf(scriptEvent, shift + 1), row.Stores);
            var target = FalloutScriptEvents.TargetOf(file, scriptEvent);
            int? iq = intelligence && FalloutScriptEvents.ArgumentOf(scriptEvent, 0) is { } first
                                   && first.TryGetInteger(out var gate)
                ? gate
                : null;
            var own = option.Guards
                .Where(guard => !row.Guards.Any(other => other.SameIf(guard) && other.Side == guard.Side)).ToList();
            return new FalloutStepOption(scriptEvent.Procedure, scriptEvent.Offset, message, target,
                target is { } index ? file.ProcedureName(index) : "?", intelligence, iq, own,
                words.Text(FalloutScriptEvents.ArgumentOf(scriptEvent, shift + 3)));
        }
    }

    /// <summary>One event of a step's walk with its guards; NotEntered marks a call the walk did not enter.</summary>
    private sealed record Walked(FalloutScriptEvent Event, IReadOnlyList<FalloutGuardTerm> Guards, bool NotEntered);

    /// <summary>A row while the step is built.</summary>
    private sealed class RowBuilder(
        FalloutScriptEvent? scriptEvent, IReadOnlyList<FalloutGuardTerm> guards,
        IReadOnlyList<(int Variable, int Value, string? Condition)> stores)
    {
        public FalloutScriptEvent? Event { get; } = scriptEvent;

        public IReadOnlyList<FalloutGuardTerm> Guards { get; } = guards;

        public IReadOnlyList<(int Variable, int Value, string? Condition)> Stores { get; } = stores;

        public List<Walked> Options { get; } = [];

        public int Moment { get; set; }

        public int Place { get; set; }
    }
}
