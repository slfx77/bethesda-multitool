using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The statements of a procedure that the dialogue model reads, in code order, each with the <c>if</c> sides of
///     its procedure that hold it: the reply, message, option, float, message-window and start calls, every procedure
///     call (static or chosen at run time) and every store of a script variable. The opcode values used here name the
///     same function in both games (they are not among <see cref="FalloutScriptOpcodeTable.GameBoundValues" />).
///     Nothing is evaluated: what follows is path logic over the statements (DESIGN-F12 section 4).
/// </summary>
internal static class FalloutScriptEvents
{
    /// <summary>gsay_reply (list, msg).</summary>
    public const int ReplyValue = 0x811E;

    /// <summary>gsay_option (list, msg, target, reaction).</summary>
    public const int OptionValue = 0x811F;

    /// <summary>gsay_message (list, msg, reaction).</summary>
    public const int MessageValue = 0x8120;

    /// <summary>giq_option (iq, list, msg, target, reaction): five values (VERIFY.md V8a).</summary>
    public const int IntelligenceOptionValue = 0x8121;

    /// <summary>float_msg (object, text, type).</summary>
    public const int FloatValue = 0x810A;

    /// <summary>display_msg (text).</summary>
    public const int DisplayValue = 0x80B8;

    /// <summary>start_gdialog (list, object, mood, head, background).</summary>
    public const int StartValue = 0x80DE;

    /// <summary>store_global (value, variable).</summary>
    public const int StoreGlobalValue = 0x8013;

    /// <summary>fetch_global (variable): a script variable.</summary>
    public const int FetchGlobalValue = 0x8012;

    /// <summary>lookup_string_proc (name): the procedure a name names, at run time.</summary>
    public const int LookupValue = 0x8028;

    /// <summary>message_str (list, msg).</summary>
    public const int MessageStringValue = 0x8105;

    /// <summary>self_obj: the object the script runs on, the speaker.</summary>
    public const int SelfValue = 0x80BC;

    /// <summary>dude_obj: the player.</summary>
    public const int DudeValue = 0x80BF;

    /// <summary>
    ///     The index of the procedure that owns the body of procedure <paramref name="index" /> (procedure 0 shares
    ///     procedure 1's: <see cref="FalloutScriptProcedure.SharesBodyWith" />).
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="index">A procedure index inside the table.</param>
    /// <returns>The owner's index.</returns>
    public static int Owner(FalloutScriptFile file, int index)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Procedures[index].SharesBodyWith ?? index;
    }

    /// <summary>Whether procedure <paramref name="index" /> owns a body with at least one byte.</summary>
    /// <param name="file">The script.</param>
    /// <param name="index">A procedure index.</param>
    /// <returns>True for a body owner.</returns>
    public static bool OwnsBody(FalloutScriptFile file, int index)
    {
        ArgumentNullException.ThrowIfNull(file);
        var procedure = file.Procedures[index];
        return procedure.SharesBodyWith is null && procedure.HasBody;
    }

    /// <summary>The events of a procedure that owns its body, in code order.</summary>
    /// <param name="file">The script.</param>
    /// <param name="procedure">The procedure.</param>
    /// <returns>The events.</returns>
    public static IReadOnlyList<FalloutScriptEvent> Of(FalloutScriptFile file, FalloutScriptProcedure procedure)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(procedure);
        var statements = FalloutScriptStatementReader.Read(file, procedure);
        var flow = FalloutScriptFlow.Of(file, procedure);
        var events = new List<FalloutScriptEvent>();
        foreach (var statement in statements)
        {
            int? callee = null;
            FalloutScriptEventKind? kind = statement.Kind switch
            {
                FalloutScriptStatementKind.Opcode => KindOf(statement),
                FalloutScriptStatementKind.Call => CallKindOf(file, statement, out callee),
                _ => null
            };
            if (kind is { } found)
            {
                events.Add(new FalloutScriptEvent(found, procedure.Index, statement, flow.GuardsOf(statement.Offset),
                    callee));
            }
        }

        return events;
    }

    /// <summary>
    ///     An option's target as the index of the procedure that owns its body: a constant procedure index (every
    ///     option of the two CD builds), or a string naming a procedure (compared ignoring case); null otherwise.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="option">An <see cref="FalloutScriptEventKind.Option" /> event.</param>
    /// <returns>The target, or null.</returns>
    public static int? TargetOf(FalloutScriptFile file, FalloutScriptEvent option)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(option);
        var target = ArgumentOf(option, option.Value == IntelligenceOptionValue ? 3 : 2);
        if (target is null)
        {
            return null;
        }

        if (target.TryGetInteger(out var index))
        {
            return index >= 0 && index < file.Procedures.Count ? Owner(file, index) : null;
        }

        return target.Kind == FalloutScriptExpressionKind.String && file.Strings.Find(target.Operand) is { } name
            ? ProcedureNamed(file, name)
            : null;
    }

    /// <summary>
    ///     The first procedure with a name, compared ignoring case, as its body owner; null when none has it.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="name">A procedure name.</param>
    /// <returns>The owner's index, or null.</returns>
    public static int? ProcedureNamed(FalloutScriptFile file, string name)
    {
        ArgumentNullException.ThrowIfNull(file);
        for (var i = 0; i < file.Procedures.Count; i++)
        {
            if (string.Equals(file.Procedures[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return Owner(file, i);
            }
        }

        return null;
    }

    /// <summary>An event's argument by its place in push order, or null when the statement has fewer.</summary>
    /// <param name="scriptEvent">The event.</param>
    /// <param name="position">The place, 0 for the first pushed.</param>
    /// <returns>The argument, or null.</returns>
    public static FalloutScriptExpression? ArgumentOf(FalloutScriptEvent scriptEvent, int position)
    {
        ArgumentNullException.ThrowIfNull(scriptEvent);
        var arguments = scriptEvent.Statement.Arguments;
        return position >= 0 && position < arguments.Count ? arguments[position] : null;
    }

    /// <summary>
    ///     The script variable a run-time call looks its procedure up in: <c>lookup_string_proc(fetch_global(k))</c>
    ///     gives k; any other callee gives null.
    /// </summary>
    /// <param name="callee">A call's procedure expression.</param>
    /// <returns>The variable's number, or null.</returns>
    public static int? LookedUpVariable(FalloutScriptExpression? callee)
    {
        if (callee is not { Kind: FalloutScriptExpressionKind.Opcode, Value: LookupValue, Arguments.Count: 1 })
        {
            return null;
        }

        var name = callee.Arguments[0];
        return name is { Kind: FalloutScriptExpressionKind.Opcode, Value: FetchGlobalValue, Arguments.Count: 1 }
               && name.Arguments[0].TryGetInteger(out var variable)
            ? variable
            : null;
    }

    private static FalloutScriptEventKind? KindOf(FalloutScriptStatement statement)
    {
        return statement.Value switch
        {
            ReplyValue or MessageValue => FalloutScriptEventKind.Line,
            OptionValue or IntelligenceOptionValue => FalloutScriptEventKind.Option,
            FloatValue => FalloutScriptEventKind.Float,
            DisplayValue => FalloutScriptEventKind.MessageWindow,
            StartValue => FalloutScriptEventKind.Start,
            StoreGlobalValue when statement.Arguments.Count == 2 && statement.Arguments[1].TryGetInteger(out _) =>
                FalloutScriptEventKind.Store,
            _ => null
        };
    }

    private static FalloutScriptEventKind CallKindOf(
        FalloutScriptFile file, FalloutScriptStatement statement, out int? callee)
    {
        callee = null;
        if (statement.Callee is { } expression && expression.TryGetInteger(out var index) && index >= 0
            && index < file.Procedures.Count)
        {
            callee = Owner(file, index);
            return FalloutScriptEventKind.Call;
        }

        return FalloutScriptEventKind.RunTimeCall;
    }
}
