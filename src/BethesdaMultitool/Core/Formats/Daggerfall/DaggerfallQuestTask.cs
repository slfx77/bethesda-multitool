using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>How the quest view groups an action, by what its slot 0 holds.</summary>
internal enum DaggerfallQuestGroupKind
{
    /// <summary>Slot 0 is absent (-1): a condition reads it as true, a setter sets nothing.</summary>
    Always,

    /// <summary>Slot 0 references a state: the state is the task, and the action is one of its steps.</summary>
    Task,

    /// <summary>
    ///     Slot 0 is neither a state reference nor absent: no slot at all, an immediate, an absent list entry (-2) or a
    ///     reference to another section. None in Steam retail; on the 1.0 CD two op 6 actions hold -2 there (R0C11Y28
    ///     #52, S0000999 #58).
    /// </summary>
    Other
}

/// <summary>A run of consecutive action indices among a group's steps.</summary>
/// <param name="First">The first action index of the run.</param>
/// <param name="Last">The last action index of the run (equal to <paramref name="First" /> for one action).</param>
internal readonly record struct DaggerfallQuestRun(int First, int Last)
{
    /// <summary>How many actions the run holds.</summary>
    public int Count => Last - First + 1;

    /// <summary>The run as the listing writes it: <c>#7</c>, or <c>#3-#5</c>.</summary>
    public string Text => First == Last
        ? string.Create(CultureInfo.InvariantCulture, $"#{First}")
        : string.Create(CultureInfo.InvariantCulture, $"#{First}-#{Last}");

    /// <summary>Several runs in one phrase: <c>#3-#5</c>, <c>#3-#5 and #40</c>, <c>#1, #3-#5 and #9</c>.</summary>
    public static string Join(IReadOnlyList<DaggerfallQuestRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        return runs.Count switch
        {
            0 => string.Empty,
            1 => runs[0].Text,
            _ => string.Join(", ", runs.Take(runs.Count - 1).Select(run => run.Text)) + " and " + runs[^1].Text
        };
    }
}

/// <summary>
///     One operand slot of a step as the view shows it: the operand as the game resolves it, the record a reference names,
///     the unit its handler fixes and the reference the install's data gives it, and the listing's rendering
///     (<see cref="Text" />).
/// </summary>
internal sealed class DaggerfallQuestTerm
{
    public DaggerfallQuestTerm(DaggerfallQbnOperand operand, DaggerfallQbnRecord? record, DaggerfallQbnOperandUnit unit,
        DaggerfallQuestReference? reference, string text)
    {
        ArgumentNullException.ThrowIfNull(operand);
        ArgumentNullException.ThrowIfNull(text);

        Operand = operand;
        Record = record;
        Unit = unit;
        Reference = reference;
        Text = text;
    }

    /// <summary>The operand slot as decoded.</summary>
    public DaggerfallQbnOperand Operand { get; }

    /// <summary>The slot (0..4).</summary>
    public int Slot => Operand.Slot;

    /// <summary>What the slot holds, in the loader's order.</summary>
    public DaggerfallQbnOperandKind Kind => Operand.Kind;

    /// <summary>
    ///     Whether the slot lies between the file's operand count and COUNT.DAT's: residue the game still resolves, shown
    ///     in braces.
    /// </summary>
    public bool IsResidue => Operand.IsResidue;

    /// <summary>The "not" bit of a state reference.</summary>
    public bool IsNegated => Operand.IsNegated;

    /// <summary>The record a reference names, when the program has one at that section and index.</summary>
    public DaggerfallQbnRecord? Record { get; }

    /// <summary>Whether the slot references a state (section 9), the program's record or not.</summary>
    public bool IsStateReference =>
        Kind == DaggerfallQbnOperandKind.Reference && Operand.Section == (int)DaggerfallQbnSection.State;

    /// <summary>Whether the slot references a foe (section 7), the program's record or not.</summary>
    public bool IsFoeReference =>
        Kind == DaggerfallQbnOperandKind.Reference && Operand.Section == (int)DaggerfallQbnSection.Foe;

    /// <summary>
    ///     The unit the view shows the slot with (<see cref="DaggerfallQbnOpcodes.UnitOf" />), or
    ///     <see cref="DaggerfallQbnOperandUnit.None" /> when it is shown as stored: no unit is read for the slot, or it is
    ///     not an immediate, or it is residue.
    /// </summary>
    public DaggerfallQbnOperandUnit Unit { get; }

    /// <summary>What the install's data names the value, for a sound, movie or quest slot (null without an index).</summary>
    public DaggerfallQuestReference? Reference { get; }

    /// <summary>
    ///     The slot as the listing renders it: a record's display name (<c>not </c> for a negated state, <c>?s:i</c> for a
    ///     reference the program has no record for), an immediate's value or its unit (<c>sound 19 (...)</c>,
    ///     <c>every 5 min</c>, <c>movie 7 (ANIM0007.VID)</c>, <c>quest 977</c>, <c>to 977 (S0000977)</c>), <c>-</c> for
    ///     absent, <c>~</c> for an absent list entry, all in braces when the slot is residue.
    /// </summary>
    public string Text { get; }
}

/// <summary>
///     One action of the program as the view shows it, in the file's order: its opcode and dispatch, its slot 0 and other
///     slots, the slot 0 role the wording seam gives the opcode (<see cref="DaggerfallQuestRoles" />), the chance, the
///     message, and the pieces of the listing's line.
/// </summary>
internal sealed class DaggerfallQuestStep
{
    public DaggerfallQuestStep(DaggerfallQbnAction action, DaggerfallQbnDispatch dispatch, DaggerfallQuestTerm? owner,
        IReadOnlyList<DaggerfallQuestTerm> terms, DaggerfallQuestOwnerRole role, string messageText)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(messageText);

        var culture = CultureInfo.InvariantCulture;
        Action = action;
        Dispatch = dispatch;
        Owner = owner;
        Terms = terms;
        Role = role;
        MessageText = messageText;
        var marker = dispatch switch
        {
            DaggerfallQbnDispatch.Event => " [event]",
            DaggerfallQbnDispatch.None => " [no handler]",
            _ => string.Empty
        };
        DisplayName = DaggerfallQbnOpcodes.NameOf(action.Opcode) + marker;
        Chance = action.TryGetChance(out var percent) ? percent : null;
        OperandsText = string.Join(" ", terms.Select(term => term.Text));
        ChanceText = Chance is { } chance ? string.Create(culture, $" (chance {chance}%)") : string.Empty;
        CountsText = action.FileOperandCount != action.EffectiveOperandCount
            ? string.Create(culture,
                $"  [file count {action.FileOperandCount}, table {action.EffectiveOperandCount}]")
            : string.Empty;
    }

    /// <summary>The action as decoded.</summary>
    public DaggerfallQbnAction Action { get; }

    /// <summary>The action's index in the action section.</summary>
    public int Index => Action.Index;

    /// <summary>The opcode.</summary>
    public short Opcode => Action.Opcode;

    /// <summary>How the build runs the opcode.</summary>
    public DaggerfallQbnDispatch Dispatch { get; }

    /// <summary>The opcode's name and its dispatch marker: <c>say</c>, <c>clicked npc [event]</c>.</summary>
    public string DisplayName { get; }

    /// <summary>Slot 0, or null when the opcode has no slot.</summary>
    public DaggerfallQuestTerm? Owner { get; }

    /// <summary>Slots 1 and up, as many as COUNT.DAT gives the opcode.</summary>
    public IReadOnlyList<DaggerfallQuestTerm> Terms { get; }

    /// <summary>Slot 0 and the others, in slot order.</summary>
    public IEnumerable<DaggerfallQuestTerm> AllTerms => Owner is null ? Terms : Terms.Prepend(Owner);

    /// <summary>The role the wording seam gives the opcode's slot 0 (<see cref="DaggerfallQuestRoles" />).</summary>
    public DaggerfallQuestOwnerRole Role { get; }

    /// <summary>The chance in percent of ops 9, 84 and 87 (<see cref="DaggerfallQbnAction.TryGetChance" />).</summary>
    public int? Chance { get; }

    /// <summary>Slot 0 as the listing renders it, <c>-</c> without one.</summary>
    public string OwnerText => Owner?.Text ?? "-";

    /// <summary>The slot 0 words of the wording seam: <c>owner S7</c> today.</summary>
    public string RoleText => DaggerfallQuestRoles.Text(Role, OwnerText);

    /// <summary>Slots 1 and up as the listing renders them, separated by spaces.</summary>
    public string OperandsText { get; }

    /// <summary>The listing's chance suffix, <c> (chance 25%)</c>, or empty.</summary>
    public string ChanceText { get; }

    /// <summary>
    ///     The listing's message suffix: <c>  message 1013 "excerpt"</c>, <c>  message 1013</c> without a QRC,
    ///     <c>  message 1013 (not in the QRC)</c>, <c>  engine text 12</c>, or empty.
    /// </summary>
    public string MessageText { get; }

    /// <summary>The listing's count note, <c>  [file count 2, table 5]</c>, or empty when the counts agree.</summary>
    public string CountsText { get; }

    /// <summary>Everything the listing prints after the slot 0 column.</summary>
    public string Body => OperandsText + ChanceText + MessageText + CountsText;

    /// <summary>The step's index, opcode and name, as the quest page leads its line: <c>#3 op 51 say</c>.</summary>
    public string CompactHead => string.Create(CultureInfo.InvariantCulture, $"#{Index} op {Opcode} {DisplayName}");

    /// <summary>
    ///     The rest of the page's line, without the listing's columns: the other slots and the chance, the message and
    ///     the count note, separated by semicolons (empty when the step has none of them).
    /// </summary>
    public string CompactRest
    {
        get
        {
            var parts = new[] { (OperandsText + ChanceText).Trim(), MessageText.Trim(), CountsText.Trim() };
            return string.Join("; ", parts.Where(part => part.Length > 0));
        }
    }

    /// <summary>The step on one line: <see cref="CompactHead" />, <see cref="RoleText" /> and <see cref="CompactRest" />.</summary>
    public string CompactText => CompactRest.Length == 0
        ? CompactHead + "; " + RoleText
        : CompactHead + "; " + RoleText + "; " + CompactRest;
}

/// <summary>
///     One group of the quest view: a task (a state some action names in slot 0, with every such action as a step), the
///     actions whose slot 0 is absent, or the actions whose slot 0 is neither. Steps keep the file's order; the runs say
///     where that order is broken.
/// </summary>
/// <remarks>
///     The grouping is BMT's: the game walks every action in file order on each quest tick. A task is the definition the
///     2026-10-14 verifier measured with (a state named in slot 0); steps are grouped by the state's index whatever the
///     slot's "not" bit, as that measurement did.
/// </remarks>
internal sealed class DaggerfallQuestTask
{
    public DaggerfallQuestTask(DaggerfallQuestGroupKind kind, int stateIndex, DaggerfallQbnState? state, string label,
        IReadOnlyList<DaggerfallQuestStep> steps, IReadOnlyList<DaggerfallQbnClock> timers)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(timers);

        Kind = kind;
        StateIndex = stateIndex;
        State = state;
        Label = label;
        Steps = steps;
        Timers = timers;
        Runs = RunsOf(steps);
    }

    /// <summary>What groups the steps.</summary>
    public DaggerfallQuestGroupKind Kind { get; }

    /// <summary>The state's index in the state section, or -1 for the always and other groups.</summary>
    public int StateIndex { get; }

    /// <summary>The state, or null for the other groups and for an index past the state section.</summary>
    public DaggerfallQbnState? State { get; }

    /// <summary>
    ///     The state's display name (<see cref="DaggerfallQbnNames" />), <c>?9:i</c> for an index the program has no
    ///     state at, or <c>always</c> and <c>other</c> for the other groups.
    /// </summary>
    public string Label { get; }

    /// <summary>The steps, in file order.</summary>
    public IReadOnlyList<DaggerfallQuestStep> Steps { get; }

    /// <summary>
    ///     The clocks whose expiry sets the state: those carrying its hash, when it is the first state with that hash
    ///     (the game's rule).
    /// </summary>
    public IReadOnlyList<DaggerfallQbnClock> Timers { get; }

    /// <summary>The runs of consecutive action indices the steps form.</summary>
    public IReadOnlyList<DaggerfallQuestRun> Runs { get; }

    /// <summary>Whether the steps are not one run of consecutive actions, so file order and the grouping differ.</summary>
    public bool IsScattered => Runs.Count > 1;

    /// <summary>Whether the state is a global variable.</summary>
    public bool IsGlobal => State?.IsGlobal == true;

    /// <summary>
    ///     The steps the wording seam says write the state (<see cref="DaggerfallQuestOwnerRole.Sets" />): none until the
    ///     handlers are read.
    /// </summary>
    public IEnumerable<DaggerfallQuestStep> Setters => Steps.Where(step => step.Role == DaggerfallQuestOwnerRole.Sets);

    /// <summary>
    ///     The listing's qualifiers of a task: <c>global 22</c>, the timers that set it, and the derived label the
    ///     wording seam allows (<c>set by #3 clicked npc [event]</c>); empty for the other groups.
    /// </summary>
    public IReadOnlyList<string> Qualifiers(DaggerfallQuestView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var parts = new List<string>();
        if (Kind != DaggerfallQuestGroupKind.Task)
        {
            return parts;
        }

        if (State is { IsGlobal: true } global)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"global {global.Value}"));
        }

        if (Timers.Count > 0)
        {
            var labels = Timers.Select(timer => view.Label(DaggerfallQbnSection.Clock, timer.Index));
            parts.Add((Timers.Count == 1 ? "timer " : "timers ") + string.Join(", ", labels));
        }

        var setters = Setters.Select(step => string.Create(CultureInfo.InvariantCulture,
            $"#{step.Index} {step.DisplayName}")).ToList();
        if (setters.Count > 0)
        {
            parts.Add("set by " + string.Join(", ", setters));
        }

        return parts;
    }

    private static DaggerfallQuestRun[] RunsOf(IReadOnlyList<DaggerfallQuestStep> steps)
    {
        var runs = new List<DaggerfallQuestRun>();
        foreach (var step in steps)
        {
            if (runs.Count > 0 && runs[^1].Last + 1 == step.Index)
            {
                runs[^1] = runs[^1] with { Last = step.Index };
            }
            else
            {
                runs.Add(new DaggerfallQuestRun(step.Index, step.Index));
            }
        }

        return [.. runs];
    }
}
