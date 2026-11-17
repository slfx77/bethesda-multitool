using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     The arming lines of a script's starts (docs/formats/reference/travels-mobile.md, "Oblivion mobile:
///     conversations"): R1's ranges, the undo test of an arming its own walk undoes, one line per arming instruction with every start whose walk
///     executes it, R14's repeat test over each start's own walk, the starts that can run more than once (a fixed point),
///     and the Starts and Repeatable texts.
/// </summary>
internal sealed class OblivionMobileConversationArmings
{
    private const string LevelStartShort = "level start";

    private const string NeverRunsWords =
        "; never runs: no STATE0 runs on the level start's walk, and this start runs only in state 0 (Inferred)";

    private const int LastLabelValue = 127;
    private const int NoLabelLow = 0;
    private const int NotALabel = 254;
    private const int NoLabelHigh = 255;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly Dictionary<byte, List<ArmingLine>> _armings = new();
    private readonly Dictionary<(byte Target, int Offset, OblivionMobileStartKind Kind), ArmingLine> _lineIndex = new();
    private readonly HashSet<byte> _runsAgain = [];
    private readonly Dictionary<byte, string> _shorts = new();
    private long _budget = OblivionMobileConversations.MaximumRepeatCellTests;
    private bool _budgetSpent;

    private enum RepeatClass
    {
        None,
        Once,
        Repeatable,
        Partial,
        Loads,
        NotComputed
    }

    /// <summary>The level start's line: label 1, which the loader CALLs.</summary>
    public void AddLevelStart()
    {
        _shorts[1] = LevelStartShort;
        _armings[1] = [new ArmingLine(OblivionMobileStartKind.LevelStart, 1, null)];
    }

    /// <summary>A start's short words (<c>entering cell (0,0)</c>); "label N" for a label no line names.</summary>
    public string Short(byte label)
    {
        return _shorts.TryGetValue(label, out var text) ? text : string.Create(Invariant, $"label {label}");
    }

    /// <summary>CELLS: <c>cell (a,b)</c> or <c>cells (a,b)..(c,d)</c>, in the stored order.</summary>
    private static string CellsText(OblivionMobileCellSpan span)
    {
        return span.IsOneCell
            ? string.Create(Invariant, $"cell ({span.FirstFrom},{span.SecondFrom})")
            : string.Create(Invariant, $"cells ({span.FirstFrom},{span.SecondFrom})..({span.FirstTo},{span.SecondTo})");
    }

    /// <summary>R1's ranges: whether the operand starts a label; a value the game faults on is reported.</summary>
    /// <param name="arming">The operand.</param>
    /// <param name="report">The script-defect sink.</param>
    /// <returns>Whether it starts a label.</returns>
    public static bool IsStart(OblivionMobileWalkArming arming, Action<string> report)
    {
        var value = arming.Value;
        var site = string.Create(Invariant, $"{arming.Mnemonic} at {arming.Offset} (label {arming.Label})");
        switch (arming.Kind)
        {
            case OblivionMobileStartKind.Enter:
            case OblivionMobileStartKind.Leave:
                if (value is NoLabelLow or NotALabel or NoLabelHigh)
                {
                    return false;
                }

                if (value > LastLabelValue)
                {
                    var enter = arming.Kind == OblivionMobileStartKind.Enter;
                    report((enter ? "enter" : "leave") + string.Create(Invariant, $" value {value} of ") + site
                           + " is not a label: the game faults when the player "
                           + (enter ? "enters " : "leaves ") + CellsText(arming.Span!.Value));
                    return false;
                }

                return true;
            case OblivionMobileStartKind.Action:
                return value is >= 1 and <= LastLabelValue;
            case OblivionMobileStartKind.Death:
                if (arming.Slot >= OblivionMobileConversations.SlotCount)
                {
                    return false;
                }

                if (value == 0)
                {
                    report(site + " names label 0, which the engine CALLs and the script lacks (Inferred)");
                    return false;
                }

                return value <= LastLabelValue;
            case OblivionMobileStartKind.GeneratedAction:
            case OblivionMobileStartKind.GeneratedEnter:
                if (value == 0)
                {
                    return false;
                }

                if (value > LastLabelValue)
                {
                    report(site + string.Create(Invariant, $" names {value}: the range of its labels was not read"));
                    return false;
                }

                return true;
            default:
                return true;
        }
    }

    /// <summary>
    ///     The undo test: the offset of the instruction of the arming walk that undoes the arming (every cell of its span last
    ///     written otherwise; a later SPAWN of a death slot), or null when it stands or the test is past a bound.
    /// </summary>
    public int? UndoneAt(OblivionMobileConversationWalk walk, OblivionMobileWalkArming arming)
    {
        if (arming.Kind == OblivionMobileStartKind.Death)
        {
            if (arming.Slot is not (>= 1 and < OblivionMobileConversations.SlotCount))
            {
                return null;
            }

            return walk.Spawns.FirstOrDefault(spawn => spawn.Slot == arming.Slot && spawn.Sequence > arming.Sequence)
                ?.Offset;
        }

        if (arming.WriteIndex is not { } index || arming.Span is not { } span || walk.WritesOverflow)
        {
            return null;
        }

        var later = walk.Writes.Count - index - 1;
        if (later == 0 || span.Count > OblivionMobileConversations.MaximumSpanCells)
        {
            return null;
        }

        var cost = (long)span.Count * later;
        if (cost > _budget)
        {
            return null;
        }

        _budget -= cost;
        var latest = -1;
        for (var first = span.FirstFrom; first <= span.FirstTo; first++)
        {
            for (var second = span.SecondFrom; second <= span.SecondTo; second++)
            {
                var hit = LastCovering(walk.Writes, index + 1, first, second);
                if (hit < 0 || walk.Writes[hit].LabelOf(arming.Kind) == arming.Value)
                {
                    return null;
                }

                latest = Math.Max(latest, hit);
            }
        }

        return walk.Writes[latest].Offset;
    }

    /// <summary>Adds an arming to its label's line of that instruction (one line per instruction); its short words.</summary>
    public string Add(byte target, OblivionMobileWalkArming arming, byte start)
    {
        if (!_armings.TryGetValue(target, out var lines))
        {
            lines = [];
            _armings[target] = lines;
        }

        var key = (target, arming.Offset, arming.Kind);
        if (!_lineIndex.TryGetValue(key, out var line))
        {
            line = new ArmingLine(arming.Kind, target, arming);
            _lineIndex[key] = line;
            lines.Add(line);
            _shorts.TryAdd(target, ShortOf(line));
        }

        line.Starts.Add(start);
        return ShortOf(line);
    }

    /// <summary>
    ///     R14 for every trigger arming line, over its start's own walk, then the starts that can run more than once:
    ///     those whose own lines say so, or whose arming instructions run on the walks of two or more starts or of a
    ///     start that can itself run more than once, grown until a pass adds nothing (at most
    ///     <see cref="OblivionMobileConversations.MaximumRepeatPasses" /> passes).
    /// </summary>
    /// <param name="walks">Every walked start.</param>
    /// <param name="report">The script-defect sink.</param>
    public void ClassifyAll(IReadOnlyDictionary<byte, OblivionMobileConversationWalk> walks, Action<string> report)
    {
        foreach (var (label, lines) in _armings.OrderBy(static pair => pair.Key))
        {
            var walk = walks[label];
            foreach (var line in lines)
            {
                if (walk.End == OblivionMobileStartEnd.Stopped)
                {
                    NotComputed(line, string.Create(Invariant, $"not known: its walk stops at {walk.StopOffset}"));
                }
                else if (line.IsTrigger)
                {
                    Classify(walk, label, line);
                }
                else if (label != 1 && walk.End == OblivionMobileStartEnd.LoadScript)
                {
                    line.Class = RepeatClass.Loads;
                    line.RepeatWords = "once per load of the script: its walk loads "
                                       + OblivionMobileScriptListing.Escape(walk.Detail ?? string.Empty);
                }
            }
        }

        foreach (var (label, lines) in _armings)
        {
            if (label != 1 && walks[label].End != OblivionMobileStartEnd.LoadScript
                           && (lines.Exists(OwnsRepeat) || DeathActors(lines) > 1))
            {
                _runsAgain.Add(label);
            }
        }

        for (var pass = 0; pass < OblivionMobileConversations.MaximumRepeatPasses; pass++)
        {
            var added = false;
            foreach (var (label, lines) in _armings.OrderBy(static pair => pair.Key))
            {
                if (label == 1 || _runsAgain.Contains(label) || walks[label].End == OblivionMobileStartEnd.LoadScript)
                {
                    continue;
                }

                var armers = lines.SelectMany(static line => line.Starts).Distinct().ToList();
                if (armers.Count > 1 || armers.Exists(_runsAgain.Contains))
                {
                    _runsAgain.Add(label);
                    added = true;
                }
            }

            if (!added)
            {
                return;
            }
        }

        report(string.Create(Invariant,
            $"the repeat test stops: more than {OblivionMobileConversations.MaximumRepeatPasses} passes"));
    }

    /// <summary>The Starts lines of a start, one per arming line.</summary>
    public List<OblivionMobileConversationStart> StartsOf(byte label, bool noState0)
    {
        return _armings.TryGetValue(label, out var lines) ? [.. lines.Select(line => StartOf(line, noState0))] : [];
    }

    /// <summary>The Repeatable value of a start, tested in the order of the reference note.</summary>
    public (OblivionMobileRepeat Repeat, string Words) RepeatOf(byte label, OblivionMobileConversationWalk walk,
        bool noState0)
    {
        if (label == 1)
        {
            return (OblivionMobileRepeat.OncePerLoad, "once each time the script is loaded");
        }

        var lines = _armings[label];
        if (noState0 && lines.TrueForAll(static line => line.Kind != OblivionMobileStartKind.BoundKey))
        {
            return (OblivionMobileRepeat.NeverRuns, "never runs");
        }

        if (walk.End == OblivionMobileStartEnd.Stopped)
        {
            return (OblivionMobileRepeat.NotKnown, "not known");
        }

        if (lines.Exists(static line => line.Class == RepeatClass.NotComputed))
        {
            return (OblivionMobileRepeat.NotKnown, "not known");
        }

        if (walk.End == OblivionMobileStartEnd.LoadScript)
        {
            return (OblivionMobileRepeat.No, "once per load of the script");
        }

        if (lines.Exists(static line => line.Kind is OblivionMobileStartKind.GeneratedAction
                                            or OblivionMobileStartKind.GeneratedEnter
                                        || (line.Kind == OblivionMobileStartKind.Death && line.Arming!.Slot == 0)))
        {
            return (OblivionMobileRepeat.NotKnown, "not known");
        }

        var triggers = lines.Where(static line => line.IsTrigger).ToList();
        var total = triggers.Sum(static line => line.Arming!.Span!.Value.Count);
        var still = triggers.Sum(static line => line.Still);
        if (still > 0)
        {
            return still == total
                ? (OblivionMobileRepeat.Yes, "yes")
                : (OblivionMobileRepeat.YesOnSomeCells, string.Create(Invariant, $"yes, on {still} of {total} cells"));
        }

        var actors = DeathActors(lines);
        if (actors > 1)
        {
            return (OblivionMobileRepeat.OnceEachTimeArmed, string.Create(Invariant,
                $"once each time it is armed: set on the deaths of {actors} actors (depends on play)"));
        }

        var armers = lines.SelectMany(static line => line.Starts).Distinct().ToList();
        if (armers.Count > 1)
        {
            return (OblivionMobileRepeat.OnceEachTimeArmed, string.Create(Invariant,
                $"once each time it is armed: armed on the walks of {armers.Count} starts (depends on play)"));
        }

        if (armers.Count == 1 && _runsAgain.Contains(armers[0]))
        {
            return (OblivionMobileRepeat.OnceEachTimeArmed, string.Create(Invariant,
                $"once each time it is armed: start label {armers[0]} can run again (depends on play)"));
        }

        return (OblivionMobileRepeat.No, "once per load of the script");
    }

    /// <summary>The index of the last write from <paramref name="from" /> on that covers a cell, or -1.</summary>
    private static int LastCovering(List<OblivionMobileCellWrite> writes, int from, int first, int second)
    {
        for (var i = writes.Count - 1; i >= from; i--)
        {
            if (writes[i].Covers(first, second))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Whether a line by itself makes its start one that can run more than once.</summary>
    private static bool OwnsRepeat(ArmingLine line)
    {
        return line.Class is RepeatClass.Repeatable or RepeatClass.Partial or RepeatClass.NotComputed
               || line.Kind is OblivionMobileStartKind.GeneratedAction or OblivionMobileStartKind.GeneratedEnter
               || (line.Kind == OblivionMobileStartKind.Death && line.Arming!.Slot == 0);
    }

    private static string ShortOf(ArmingLine line)
    {
        var arming = line.Arming;
        switch (line.Kind)
        {
            case OblivionMobileStartKind.Enter:
                return "entering " + CellsText(arming!.Span!.Value);
            case OblivionMobileStartKind.Leave:
                return "leaving " + CellsText(arming!.Span!.Value);
            case OblivionMobileStartKind.Action:
                return "the action key on " + CellsText(arming!.Span!.Value);
            case OblivionMobileStartKind.Death:
                return arming!.Slot == 0
                    ? "the death of the player"
                    : string.Create(Invariant, $"the death of slot {arming.Slot}");
            case OblivionMobileStartKind.GeneratedAction:
                return "the action key at a random level's entrance";
            case OblivionMobileStartKind.GeneratedEnter:
                return "entering a random level's marked cell";
            case OblivionMobileStartKind.BoundKey:
                return string.Create(Invariant, $"the key {arming!.Key}");
            default:
                return LevelStartShort;
        }
    }

    /// <summary>R14 for one trigger arming line, over the start's own walk.</summary>
    private void Classify(OblivionMobileConversationWalk walk, byte label, ArmingLine line)
    {
        var span = line.Arming!.Span!.Value;
        var count = span.Count;
        if (walk.End == OblivionMobileStartEnd.LoadScript)
        {
            line.Class = RepeatClass.Loads;
            line.RepeatWords = "once per load of the script: its walk loads "
                               + OblivionMobileScriptListing.Escape(walk.Detail ?? string.Empty);
            return;
        }

        if (count > OblivionMobileConversations.MaximumSpanCells)
        {
            NotComputed(line, "not computed: the span holds more than 4,096 cells");
            return;
        }

        if (walk.WritesOverflow)
        {
            NotComputed(line, "not computed: its walk writes more than 10,000 cells");
            return;
        }

        var cost = (long)count * walk.Writes.Count;
        if (_budgetSpent || cost > _budget)
        {
            _budgetSpent = true;
            NotComputed(line, "not computed: the script's trigger writes exceed the budget");
            return;
        }

        _budget -= cost;
        var still = new List<(int First, int Second)>();
        var clearers = new SortedSet<int>();
        for (var first = span.FirstFrom; first <= span.FirstTo; first++)
        {
            for (var second = span.SecondFrom; second <= span.SecondTo; second++)
            {
                var hit = LastCovering(walk.Writes, 0, first, second);
                if (hit < 0 || walk.Writes[hit].LabelOf(line.Kind) == label)
                {
                    still.Add((first, second));
                }
                else
                {
                    clearers.Add(hit);
                }
            }
        }

        line.Still = still.Count;
        var cleared = ClearersText(walk, clearers);
        if (still.Count == 0)
        {
            line.Class = RepeatClass.Once;
            line.RepeatWords = count == 1
                ? "once per load of the script: its walk clears its cell (" + cleared + ")"
                : string.Create(Invariant, $"once per load of the script: its walk clears all {count} cells (")
                  + cleared + ")";
            return;
        }

        if (still.Count == count)
        {
            line.Class = RepeatClass.Repeatable;
            line.RepeatWords = count == 1
                ? "repeatable: its walk leaves its cell set (another start may clear it: depends on play)"
                : string.Create(Invariant,
                    $"repeatable: its walk leaves its {count} cells set (another start may clear them: depends on play)");
            return;
        }

        line.Class = RepeatClass.Partial;
        var maximum = OblivionMobileConversations.MaximumListedCells;
        var cells = string.Join(", ", still.Take(maximum)
            .Select(static cell => string.Create(Invariant, $"({cell.First},{cell.Second})")));
        if (still.Count > maximum)
        {
            cells += string.Create(Invariant, $", and {still.Count - maximum} more");
        }

        line.RepeatWords = string.Create(Invariant, $"repeatable on {still.Count} of {count} cells, ") + cells
            + ": its walk clears the others (" + cleared + ")";
    }

    private static void NotComputed(ArmingLine line, string words)
    {
        line.Class = RepeatClass.NotComputed;
        line.RepeatWords = words;
    }

    private static string ClearersText(OblivionMobileConversationWalk walk, SortedSet<int> clearers)
    {
        var maximum = OblivionMobileConversations.MaximumListedCells;
        var text = string.Join(", ", clearers.Take(maximum)
            .Select(index => string.Create(Invariant, $"{walk.Writes[index].Mnemonic} at {walk.Writes[index].Offset}")));
        if (clearers.Count > maximum)
        {
            text += string.Create(Invariant, $", and {clearers.Count - maximum} more");
        }

        return text;
    }

    /// <summary>WALK: "the level start's walk", or "the walk of start label S (SHORT)", for every arming start.</summary>
    private string WalkPhrase(ArmingLine line)
    {
        var maximum = OblivionMobileConversations.MaximumChangers;
        var starts = line.Starts.ToList();
        var shown = starts.Take(maximum).Select(start => start == 1
            ? "the level start's walk"
            : string.Create(Invariant, $"the walk of start label {start} (") + Short(start) + ")").ToList();
        var text = new StringBuilder(shown[0]);
        for (var i = 1; i < shown.Count; i++)
        {
            text.Append(i == shown.Count - 1 && starts.Count <= maximum ? " and on " : ", on ").Append(shown[i]);
        }

        if (starts.Count > maximum)
        {
            text.Append(string.Create(Invariant, $", and {starts.Count - maximum} more starts"));
        }

        return text.ToString();
    }

    /// <summary>The whole Starts line of one arming line (one line of the Starts field).</summary>
    private OblivionMobileConversationStart StartOf(ArmingLine line, bool noState0)
    {
        if (line.Kind == OblivionMobileStartKind.LevelStart)
        {
            return new OblivionMobileConversationStart(line.Kind, 1, null, [], LevelStartShort,
                "level start: the loader CALLs label 1; always, once each time the script is loaded",
                OblivionMobileRepeat.OncePerLoad);
        }

        var arming = line.Arming!;
        var at = string.Create(Invariant, $" at {arming.Offset} (label {arming.Label}), set on ") + WalkPhrase(line);
        var cells = arming.Span is { } span ? CellsText(span) : string.Empty;
        var these = arming.Span is { IsOneCell: true } ? "this cell" : "these cells";
        var mnemonic = arming.Mnemonic;
        string text;
        var repeat = OblivionMobileRepeat.No;
        switch (line.Kind)
        {
            case OblivionMobileStartKind.Enter:
                text = "entering " + cells + ": enter label of " + mnemonic + at + "; each time the player steps onto "
                       + these + " from a cell with another enter label; " + line.RepeatWords;
                break;
            case OblivionMobileStartKind.Leave:
                text = "leaving " + cells + ": leave label of " + mnemonic + at + "; each time the player steps from "
                       + these + " onto a cell with another enter label; " + line.RepeatWords;
                break;
            case OblivionMobileStartKind.Action:
                text = "the action key on " + cells + ": action label of " + mnemonic + at
                       + "; each time the player presses the action key while on " + these + "; " + line.RepeatWords;
                break;
            case OblivionMobileStartKind.Death when arming.Slot == 0:
                text = "the death of the player: death label set by ONDEATH" + at
                       + "; each time the player dies in combat, if the death label survives the Continue respawn (not read)";
                repeat = OblivionMobileRepeat.NotKnown;
                break;
            case OblivionMobileStartKind.Death:
                text = string.Create(Invariant, $"the death of slot {arming.Slot}: death label set by ONDEATH") + at
                    + string.Create(Invariant,
                        $"; when the actor in slot {arming.Slot} dies in combat (hit rolls are random), at most once for that actor (Inferred)");
                break;
            case OblivionMobileStartKind.GeneratedAction:
                text = "the action key at a random level's entrance: GENLEVEL action label" + at
                    + "; each time the player presses the action key at the entrance the generator places; "
                    + GeneratedRepeatWords(line);
                repeat = OblivionMobileRepeat.NotKnown;
                break;
            case OblivionMobileStartKind.GeneratedEnter:
                text = "entering a random level's marked cell: GENLEVEL enter label" + at
                    + "; each time the player steps onto the one cell the generator marks; "
                    + GeneratedRepeatWords(line);
                repeat = OblivionMobileRepeat.NotKnown;
                break;
            default:
                text = string.Create(Invariant, $"the key {arming.Key} (")
                       + OblivionMobileScriptListing.ActionKeyWord(arming.Key ?? 0) + "): key label set by BINDKEY" + at
                       + "; the first press of that key after it, in any game state; once: the press unbinds it";
                break;
        }

        if (line.IsTrigger)
        {
            repeat = line.Class switch
            {
                RepeatClass.Repeatable => OblivionMobileRepeat.Yes,
                RepeatClass.Partial => OblivionMobileRepeat.YesOnSomeCells,
                RepeatClass.NotComputed => OblivionMobileRepeat.NotKnown,
                _ => OblivionMobileRepeat.No
            };
        }

        if (line.Class == RepeatClass.Loads)
        {
            repeat = OblivionMobileRepeat.No;
        }
        else
        {
            text += ReArmingWords(line);
        }

        if (noState0 && line.Kind != OblivionMobileStartKind.BoundKey)
        {
            text += NeverRunsWords;
            repeat = OblivionMobileRepeat.NeverRuns;
        }

        return new OblivionMobileConversationStart(line.Kind, line.Label, arming.Offset, [.. line.Starts],
            ShortOf(line), text, repeat);
    }

    /// <summary>The re-arming words: one phrase per arming start that can itself run more than once.</summary>
    private string ReArmingWords(ArmingLine line)
    {
        var maximum = OblivionMobileConversations.MaximumChangers;
        var again = line.Starts.Where(_runsAgain.Contains).ToList();
        var text = new StringBuilder();
        foreach (var start in again.Take(maximum))
        {
            text.Append(string.Create(Invariant, $"; armed again each time start label {start} (")).Append(Short(start))
                .Append(") runs (depends on play)");
        }

        if (again.Count > maximum)
        {
            text.Append(string.Create(Invariant,
                $"; and {again.Count - maximum} more starts arm it again (depends on play)"));
        }

        return text.ToString();
    }

    /// <summary>The repeat words of a GENLEVEL line: its start's LOADSCR end, else not known.</summary>
    private static string GeneratedRepeatWords(ArmingLine line)
    {
        return line.Class == RepeatClass.Loads
            ? line.RepeatWords
            : "whether it repeats is not known (the generated cells are not readable)";
    }

    /// <summary>The distinct slots 1 to 24 whose actors a start's ONDEATH lines set its label on.</summary>
    private static int DeathActors(List<ArmingLine> lines)
    {
        return lines.Where(static line => line.Kind == OblivionMobileStartKind.Death && line.Arming!.Slot is >= 1)
            .Select(static line => line.Arming!.Slot).Distinct().Count();
    }

    /// <summary>One arming instruction of a start, with every start whose walk executes it.</summary>
    private sealed class ArmingLine
    {
        public ArmingLine(OblivionMobileStartKind kind, byte label, OblivionMobileWalkArming? arming)
        {
            Kind = kind;
            Label = label;
            Arming = arming;
        }

        public OblivionMobileStartKind Kind { get; }

        public byte Label { get; }

        public OblivionMobileWalkArming? Arming { get; }

        public SortedSet<byte> Starts { get; } = [];

        public RepeatClass Class { get; set; }

        public string RepeatWords { get; set; } = string.Empty;

        public int Still { get; set; }

        public bool IsTrigger => Kind is OblivionMobileStartKind.Enter or OblivionMobileStartKind.Leave
            or OblivionMobileStartKind.Action;
    }
}
