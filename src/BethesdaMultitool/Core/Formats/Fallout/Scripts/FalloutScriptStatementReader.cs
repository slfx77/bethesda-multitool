namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     Builds the STATEMENTS of a region (the init code or one procedure body) of a Fallout script by a forward walk
///     of a symbolic stack, in code order, linear: each value-producing instruction pushes its expression, each
///     instruction that leaves nothing becomes a line with the expressions it consumes. The interpreter's own moves
///     (push_base 802B, pop_to_base 802A, pop_base 8029, swapa 8019, the return-stack moves 800D and 800C) are no
///     lines; a call's result dropped by 801A is part of the call's line. The stack starts empty at a region's start
///     and after each return. A value the stack does not hold is <see cref="FalloutScriptExpressionKind.Missing" />
///     ("?"): it happens only at the broken scripts' older argument counts (VERIFY.md V6).
///     <para>
///         Measured with the package's Python model of this reader (November 20, 2026): 65,774 statements in the
///         bodies of the 1997 CD's scripts and 2,960 in their init code (740,568 instructions), 273,936 and 3,608 on
///         the 1998 CD (3,558,631 instructions); 5 and 1 missing values, at the residues.
///     </para>
/// </summary>
internal static class FalloutScriptStatementReader
{
    private const int MaximumCallArguments = 32;

    /// <summary>
    ///     The statements of a procedure's body, or of the init code when <paramref name="procedure" /> is null.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="procedure">The procedure (one that owns its body), or null for the init code.</param>
    /// <returns>The lines in code order.</returns>
    public static IReadOnlyList<FalloutScriptStatement> Read(FalloutScriptFile file, FalloutScriptProcedure? procedure)
    {
        ArgumentNullException.ThrowIfNull(file);
        int start, end;
        if (procedure is null)
        {
            (start, end) = (file.CodeStart, file.InitEnd);
        }
        else
        {
            start = (int)procedure.BodyOffset;
            end = procedure.HasBody ? procedure.BodyEnd : start;
        }

        return Read(file, start, end);
    }

    /// <summary>How many STATEMENTS the script holds: in the procedure bodies and in the init code.</summary>
    /// <param name="file">The script.</param>
    /// <returns>The two counts.</returns>
    public static (int Bodies, int Init) Count(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var init = Read(file, null).Count(static s => s.IsStatement);
        var bodies = 0;
        foreach (var procedure in file.Procedures)
        {
            if (procedure.HasBody && procedure.SharesBodyWith is null)
            {
                bodies += Read(file, procedure).Count(static s => s.IsStatement);
            }
        }

        return (bodies, init);
    }

    private static List<FalloutScriptStatement> Read(FalloutScriptFile file, int start, int end)
    {
        var lines = new List<FalloutScriptStatement>();
        var list = file.Instructions;
        var stack = new List<FalloutScriptExpression>();
        FalloutScriptExpression? lastCall = null;
        FalloutScriptExpression? moved = null;
        var first = file.IndexOf(start);
        for (var i = first; i >= 0 && i < list.Count && list[i].Offset < end; i++)
        {
            var instruction = list[i];
            var value = instruction.Value;
            switch (value)
            {
                case FalloutScriptOpcode.PushValue:
                    stack.Add(Literal(instruction, i));
                    continue;
                case FalloutScriptOpcode.DataToReturnValue:
                    moved = PopFrom(stack, i);
                    continue;
                case 0x800C:
                    stack.Add(new FalloutScriptExpression(FalloutScriptExpressionKind.Opcode, value, 0, [], null, i,
                        i));
                    continue;
                case 0x8019:
                case FalloutScriptOpcode.PopToBaseValue:
                case 0x8029:
                case 0x802B:
                    continue;
                case FalloutScriptOpcode.CallValue:
                    {
                        var callee = PopFrom(stack, i);
                        var count = PopFrom(stack, i);
                        var arguments = new List<FalloutScriptExpression>();
                        if (count.Kind == FalloutScriptExpressionKind.Integer && count.Operand <= MaximumCallArguments)
                        {
                            for (var a = 0; a < (int)count.Operand; a++)
                            {
                                arguments.Insert(0, PopFrom(stack, i));
                            }
                        }

                        var call = new FalloutScriptExpression(FalloutScriptExpressionKind.ProcedureCall, value, 0,
                            arguments, callee, arguments.Count > 0 ? arguments[0].FirstIndex : i, i);
                        stack.Add(call);
                        lastCall = call;
                        lines.Add(Line(instruction, i, FalloutScriptStatementKind.Call, arguments, callee, null));
                        continue;
                    }

                case 0x801A:
                    {
                        var dropped = PopFrom(stack, i);
                        if (!ReferenceEquals(dropped, lastCall))
                        {
                            lines.Add(Line(instruction, i, FalloutScriptStatementKind.Discard, [dropped], null, null));
                        }

                        continue;
                    }

                case 0x802F:
                case FalloutScriptOpcode.WhileValue:
                    {
                        // Read linearly: the condition, then the target (a while's target, pushed before the loop's
                        // head, is the value below its condition on this linear walk).
                        var condition = PopFrom(stack, i);
                        var target = PopFrom(stack, i);
                        lines.Add(Line(instruction, i, value == 0x802F ? FalloutScriptStatementKind.If
                            : FalloutScriptStatementKind.While, [condition], null, TargetOf(target)));
                        continue;
                    }

                case 0x8004:
                    lines.Add(Line(instruction, i, FalloutScriptStatementKind.Jump, [], null,
                        TargetOf(PopFrom(stack, i))));
                    continue;
                case 0x801C:
                case 0x801D:
                    lines.Add(Line(instruction, i, FalloutScriptStatementKind.Return,
                        moved is null ? Array.Empty<FalloutScriptExpression>() : [moved], null, null));
                    stack.Clear();
                    moved = null;
                    continue;
                case 0x801B:
                    {
                        var top = PopFrom(stack, i);
                        stack.Add(top);
                        stack.Add(top);
                        continue;
                    }

                case 0x8018:
                    {
                        var top = PopFrom(stack, i);
                        var below = PopFrom(stack, i);
                        stack.Add(top);
                        stack.Add(below);
                        continue;
                    }

                case 0x8031:
                    {
                        var variable = PopFrom(stack, i);
                        var stored = PopFrom(stack, i);
                        lines.Add(Line(instruction, i, FalloutScriptStatementKind.Store, [stored, variable], null, null));
                        continue;
                    }
            }

            var opcode = file.OpcodeTable.Find(instruction.Word);
            if (opcode is null || !opcode.HasEffect)
            {
                lines.Add(Line(instruction, i, FalloutScriptStatementKind.Raw, [], null, null));
                stack.Clear();
                continue;
            }

            var popped = new FalloutScriptExpression[opcode.Pops!.Value];
            for (var a = popped.Length - 1; a >= 0; a--)
            {
                popped[a] = PopFrom(stack, i);
            }

            var pushes = opcode.Pushes!.Value;
            if (pushes == 0)
            {
                lines.Add(Line(instruction, i, opcode.Control == FalloutScriptControlKind.Exit
                    ? FalloutScriptStatementKind.Exit
                    : FalloutScriptStatementKind.Opcode, popped, null, null));
                continue;
            }

            stack.Add(new FalloutScriptExpression(FalloutScriptExpressionKind.Opcode, value, 0, popped, null,
                popped.Length > 0 ? popped[0].FirstIndex : i, i));
            for (var extra = 1; extra < pushes; extra++)
            {
                stack.Add(FalloutScriptExpression.MissingAt(i));
            }
        }

        return lines;
    }

    private static FalloutScriptExpression PopFrom(List<FalloutScriptExpression> stack, int index)
    {
        if (stack.Count == 0)
        {
            return FalloutScriptExpression.MissingAt(index);
        }

        var top = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return top;
    }

    private static FalloutScriptExpression Literal(FalloutScriptInstruction instruction, int index)
    {
        var kind = instruction.Word switch
        {
            FalloutScriptInstruction.IntegerPush => FalloutScriptExpressionKind.Integer,
            FalloutScriptInstruction.StringPush => FalloutScriptExpressionKind.String,
            _ => FalloutScriptExpressionKind.Float
        };
        return new FalloutScriptExpression(kind, instruction.Word, instruction.Operand ?? 0, [], null, index, index);
    }

    private static int? TargetOf(FalloutScriptExpression target)
    {
        return target.TryGetInteger(out var offset) && offset >= 0 ? offset : null;
    }

    private static FalloutScriptStatement Line(
        FalloutScriptInstruction instruction, int index, FalloutScriptStatementKind kind,
        IReadOnlyList<FalloutScriptExpression> arguments, FalloutScriptExpression? callee, int? target)
    {
        return new FalloutScriptStatement(instruction.Offset, index, kind, instruction.Value, arguments, callee,
            target);
    }
}
