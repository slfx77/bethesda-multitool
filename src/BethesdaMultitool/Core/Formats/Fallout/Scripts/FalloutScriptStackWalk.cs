namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>What the stack walk of one script found.</summary>
/// <param name="Conditions">The conditions, each once per offset.</param>
/// <param name="LeakedResults">
///     Merges where two paths differ only by results nothing popped, counted once per offset.
/// </param>
/// <param name="States">Instruction states visited, for the bound.</param>
internal sealed record FalloutScriptWalkResult(
    IReadOnlyList<FalloutScriptCondition> Conditions, int LeakedResults, int States);

/// <summary>
///     A bounded walk of the data and return stacks of every procedure of a Fallout <c>.INT</c>, as the interpreter
///     moves them (REPORT.md part 1 "Calls" and part 2 "Control transfer"; VERIFY.md V2, V4 to V6). It exists to find
///     the conditions of broken scripts without refusing them: an opcode that finds fewer values than it pops
///     (<see cref="FalloutScriptConditionKind.ArgumentCountShort" />), a static call with another argument count than
///     its procedure takes, a jump into the bootstrap, results nothing pops (counted, not flagged), and any path it
///     cannot follow. The opcode effects are the game's table's; the interpreter's own moves are modelled here:
///     <list type="bullet">
///         <item>8004 jump pops its target; 802F if pops the condition, then the target, and jumps when it is 0.</item>
///         <item>8030 while pops the condition; only when it is 0 does it pop the target and jump.</item>
///         <item>
///             8005 call pops the index and the count; the callee's frame takes the count's arguments; the caller's
///             return address (pushed and moved by 800D) leaves the return stack; one result comes back.
///         </item>
///         <item>800C and 800D move a value between the stacks, 8019 swaps the return stack's top two.</item>
///         <item>802B push_base pops a count and opens a frame; 802A drops to it; 8029 restores the old one.</item>
///         <item>8031 and 8032 store and fetch a frame variable; 801C and 801D return; 8010, 800E and 8011 stop.</item>
///     </list>
///     Bounded: at most <see cref="MaximumStates" /> instruction states a script (the costliest of the six builds,
///     BHRNDDST, takes 153,462 in the model reader), each condition once per offset.
/// </summary>
internal static class FalloutScriptStackWalk
{
    /// <summary>The most instruction states one script's walk visits.</summary>
    public const int MaximumStates = 400_000;

    /// <summary>The largest argument count a call may name before the walk stops following it.</summary>
    private const int MaximumCallArguments = 32;

    private enum SlotKind
    {
        Constant,
        String,
        Float,
        Argument,
        Local,
        Unknown,
        Result,
        CallResult,
        ReturnMark,
        Base
    }

    /// <summary>Walks every procedure of <paramref name="file" /> and its init code.</summary>
    /// <param name="file">The script, its instructions decoded.</param>
    /// <returns>What the walk found.</returns>
    public static FalloutScriptWalkResult Run(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var walker = new Walker(file);
        if (file.CodeStart < file.InitEnd)
        {
            walker.Walk(file.CodeStart, [], file.CodeStart, file.InitEnd, null);
        }

        var done = new HashSet<(uint Body, uint Arguments)>();
        foreach (var procedure in file.Procedures)
        {
            // A procedure sharing another's body (procedure 0 shares procedure 1's) is not walked: the owner is, so
            // a condition of that body names the owner.
            if (!procedure.HasBody || procedure.SharesBodyWith is not null || procedure.BodyOffset < file.CodeStart
                || !done.Add((procedure.BodyOffset, procedure.ArgumentCount)))
            {
                continue;
            }

            var arguments = (int)Math.Min(procedure.ArgumentCount, MaximumCallArguments);
            var start = new List<Slot>(arguments + 1);
            for (var i = 0; i < arguments; i++)
            {
                start.Add(new Slot(SlotKind.Argument, i));
            }

            start.Add(new Slot(SlotKind.Constant, procedure.ArgumentCount));
            walker.Walk((int)procedure.BodyOffset, start, (int)procedure.BodyOffset, procedure.BodyEnd,
                procedure.Index);
            if (walker.Capped)
            {
                break;
            }
        }

        return new FalloutScriptWalkResult(walker.Conditions, walker.Leaks, walker.States);
    }

    private readonly record struct Slot(SlotKind Kind, long Number)
    {
        public static readonly Slot Unknown = new(SlotKind.Unknown, 0);

        public static readonly Slot Result = new(SlotKind.Result, 0);

        public static readonly Slot ReturnMark = new(SlotKind.ReturnMark, 0);

        public bool IsResult => Kind is SlotKind.Result or SlotKind.CallResult;

        /// <summary>What a frame variable keeps of a stored value: a result becomes the variable itself.</summary>
        public Slot Kept(long index)
        {
            return Kind is SlotKind.Result or SlotKind.ReturnMark or SlotKind.Base
                ? new Slot(SlotKind.Local, index)
                : this;
        }
    }

    private sealed record Snapshot(Slot[] Stack, Slot[] Returns, int Base);

    private sealed record Path(int Index, List<Slot> Stack, List<Slot> Returns, int Base, int Replaced);

    private sealed class Walker(FalloutScriptFile file)
    {
        private const int NoBase = -1;

        private readonly HashSet<(FalloutScriptConditionKind, int)> _once = [];
        private readonly HashSet<int> _leakOffsets = [];

        public List<FalloutScriptCondition> Conditions { get; } = [];

        public int States { get; private set; }

        public int Leaks => _leakOffsets.Count;

        public bool Capped { get; private set; }

        public void Walk(int entry, List<Slot> initial, int low, int high, int? procedure)
        {
            var list = file.Instructions;
            var first = file.IndexOf(entry);
            if (first < 0)
            {
                Report(FalloutScriptConditionKind.FlowNotFollowed, entry, procedure,
                    "the code's first offset is not on an instruction");
                return;
            }

            // A region whose decoding stopped early (a bad or undefined word) reports its stop where it happened; a
            // path that reaches that stop ends there and is not walked into the next body.
            var stopped = file.Conditions.Any(c => c.Kind is FalloutScriptConditionKind.BadWord
                                                       or FalloutScriptConditionKind.UndefinedOpcode
                                                       or FalloutScriptConditionKind.OperandPastEnd
                                                       or FalloutScriptConditionKind.OverBound
                                                   && c.Offset >= low && c.Offset < high);
            var seen = new Dictionary<int, Snapshot>();
            var work = new Stack<Path>();
            work.Push(new Path(first, initial, [Slot.ReturnMark], NoBase, 0));
            while (work.Count > 0)
            {
                var (k, stack, returns, frame, replaced) = work.Pop();
                while (true)
                {
                    if (k >= list.Count)
                    {
                        if (!stopped)
                        {
                            Report(FalloutScriptConditionKind.PathDoesNotReturn, low, procedure,
                                "a path runs off the end of the decoded code");
                        }

                        break;
                    }

                    var instruction = list[k];
                    var offset = instruction.Offset;
                    if (offset < low || offset >= high)
                    {
                        if (!stopped || offset < low)
                        {
                            Report(FalloutScriptConditionKind.PathDoesNotReturn, offset, procedure,
                                "a path leaves its procedure without returning");
                        }

                        break;
                    }

                    if (seen.TryGetValue(k, out var previous))
                    {
                        if (!Merge(previous, stack, returns, frame, ref replaced, k, seen, offset, procedure))
                        {
                            break;
                        }
                    }

                    seen[k] = new Snapshot([.. stack], [.. returns], frame);
                    States++;
                    if (States > FalloutScriptStackWalk.MaximumStates)
                    {
                        Capped = true;
                        Report(FalloutScriptConditionKind.OverBound, offset, procedure,
                            $"the stack walk passed {FalloutScriptStackWalk.MaximumStates} states and stopped");
                        return;
                    }

                    var next = Step(instruction, k, stack, returns, ref frame, low, high, procedure, work, replaced);
                    if (next < 0)
                    {
                        break;
                    }

                    k = next;
                }
            }
        }

        /// <summary>Meets a state already seen at this instruction; false when the path ends here.</summary>
        private bool Merge(
            Snapshot previous, List<Slot> stack, List<Slot> returns, int frame, ref int replaced, int k,
            Dictionary<int, Snapshot> seen, int offset, int? procedure)
        {
            var sameShape = previous.Stack.Length == stack.Count && previous.Returns.Length == returns.Count
                                                                 && previous.Base == frame;
            if (!sameShape)
            {
                var difference = stack.Count - previous.Stack.Length;
                var sameReturns = previous.Returns.Length == returns.Count && previous.Base == frame;
                if (replaced != 0 && difference == -replaced && sameReturns)
                {
                    // The path that replaced a leaked state by the shallower one: not a new finding.
                    seen[k] = new Snapshot([.. stack], [.. returns], frame);
                    return true;
                }

                var deeper = difference > 0 ? stack : (IReadOnlyList<Slot>)previous.Stack;
                var shallower = difference > 0 ? (IReadOnlyList<Slot>)previous.Stack : stack;
                if (sameReturns && difference != 0 && CountPlain(deeper) == CountPlain(shallower))
                {
                    _leakOffsets.Add(offset);
                }
                else
                {
                    Report(FalloutScriptConditionKind.FlowNotFollowed, offset, procedure,
                        $"two paths meet here with {previous.Stack.Length} and {stack.Count} values on the stack");
                }

                if (difference < 0 && sameReturns)
                {
                    replaced = -difference;
                    return true;
                }

                return false;
            }

            var changed = false;
            for (var q = 0; q < stack.Count; q++)
            {
                var before = previous.Stack[q];
                var now = stack[q];
                if (before != now && before != Slot.Unknown && before != Slot.Result)
                {
                    changed = true;
                    stack[q] = before.IsResult && now.IsResult ? Slot.Result : Slot.Unknown;
                }
                else if (before == Slot.Result && !now.IsResult)
                {
                    changed = true;
                    stack[q] = Slot.Unknown;
                }
                else
                {
                    stack[q] = before;
                }
            }

            for (var q = 0; q < returns.Count; q++)
            {
                if (previous.Returns[q] != returns[q])
                {
                    if (previous.Returns[q] != Slot.Unknown)
                    {
                        changed = true;
                    }

                    returns[q] = Slot.Unknown;
                }
            }

            return changed;
        }

        private static int CountPlain(IReadOnlyList<Slot> slots)
        {
            var count = 0;
            foreach (var slot in slots)
            {
                if (!slot.IsResult)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Runs one instruction; returns the next index, or -1 when the path ends.</summary>
        private int Step(
            FalloutScriptInstruction instruction, int k, List<Slot> stack, List<Slot> returns, ref int frame,
            int low, int high, int? procedure, Stack<Path> work, int replaced)
        {
            var offset = instruction.Offset;
            var underflow = false;

            Slot Pop()
            {
                if (stack.Count == 0)
                {
                    underflow = true;
                    return Slot.Unknown;
                }

                var top = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                return top;
            }

            switch (instruction.Value)
            {
                case FalloutScriptOpcode.PushValue:
                    stack.Add(instruction.Word switch
                    {
                        FalloutScriptInstruction.IntegerPush => new Slot(SlotKind.Constant, instruction.Operand ?? 0),
                        FalloutScriptInstruction.StringPush => new Slot(SlotKind.String, instruction.Operand ?? 0),
                        _ => new Slot(SlotKind.Float, instruction.Operand ?? 0)
                    });
                    return k + 1;
                case 0x8004:
                    {
                        var target = Pop();
                        return underflow
                            ? Stop(offset, procedure, "the stack runs out at a jump")
                            : Jump(target, offset, procedure, low, high);
                    }
                case 0x802F:
                case FalloutScriptOpcode.WhileValue:
                    return Branch(instruction, k, stack, returns, frame, low, high, procedure, work, replaced);
                case FalloutScriptOpcode.CallValue:
                    return Call(k, stack, returns, offset, procedure);
                case FalloutScriptOpcode.DataToReturnValue:
                    {
                        var moved = Pop();
                        if (underflow)
                        {
                            return Stop(offset, procedure, "the stack runs out at a move to the return stack");
                        }

                        returns.Add(moved);
                        return k + 1;
                    }

                case 0x800C:
                    if (returns.Count == 0)
                    {
                        return Stop(offset, procedure, "the return stack runs out");
                    }

                    stack.Add(returns[^1]);
                    returns.RemoveAt(returns.Count - 1);
                    return k + 1;
                case 0x8019:
                    if (returns.Count < 2)
                    {
                        return Stop(offset, procedure, "the return stack runs out");
                    }

                    (returns[^1], returns[^2]) = (returns[^2], returns[^1]);
                    return k + 1;
                case 0x802B:
                    {
                        var count = Pop();
                        if (underflow || count.Kind != SlotKind.Constant)
                        {
                            return Stop(offset, procedure, "a frame opens without a constant count");
                        }

                        returns.Add(new Slot(SlotKind.Base, frame));
                        frame = stack.Count - (int)Math.Min(count.Number, int.MaxValue);
                        return frame < 0 ? Stop(offset, procedure, "a frame opens below the stack") : k + 1;
                    }

                case FalloutScriptOpcode.PopToBaseValue:
                    if (frame == NoBase || stack.Count < frame)
                    {
                        return Stop(offset, procedure, "the stack drops to a frame that is not open");
                    }

                    stack.RemoveRange(frame, stack.Count - frame);
                    return k + 1;
                case 0x8029:
                    if (returns.Count == 0 || returns[^1].Kind != SlotKind.Base)
                    {
                        return Stop(offset, procedure, "a frame closes that is not on the return stack");
                    }

                    frame = (int)returns[^1].Number;
                    returns.RemoveAt(returns.Count - 1);
                    return k + 1;
                case 0x801C:
                case 0x801D:
                    {
                        if (returns.Count == 0)
                        {
                            return Stop(offset, procedure, "the return stack runs out at a return");
                        }

                        var mark = returns[^1];
                        returns.RemoveAt(returns.Count - 1);
                        if (mark != Slot.ReturnMark || returns.Count != 0)
                        {
                            Report(FalloutScriptConditionKind.PathDoesNotReturn, offset, procedure,
                                "a return finds the return stack out of step");
                        }

                        return -1;
                    }

                case 0x8010:
                case 0x800E:
                case 0x8011:
                    return -1;
                case 0x8032:
                    {
                        var index = Pop();
                        if (underflow)
                        {
                            return Stop(offset, procedure, "the stack runs out at a fetch");
                        }

                        var slot = (long)frame + index.Number;
                        stack.Add(index.Kind == SlotKind.Constant && frame != NoBase && slot < stack.Count
                            ? stack[(int)slot].Kept(index.Number)
                            : Slot.Unknown);
                        return k + 1;
                    }

                case 0x8031:
                    {
                        var index = Pop();
                        var value = Pop();
                        if (underflow)
                        {
                            return Stop(offset, procedure, "the stack runs out at a store");
                        }

                        var slot = (long)frame + index.Number;
                        if (index.Kind == SlotKind.Constant && frame != NoBase && slot < stack.Count)
                        {
                            stack[(int)slot] = value.Kept(index.Number);
                        }

                        return k + 1;
                    }

                default:
                    return Effect(instruction, k, stack, procedure);
            }
        }

        private int Effect(FalloutScriptInstruction instruction, int k, List<Slot> stack, int? procedure)
        {
            var opcode = file.OpcodeTable.Find(instruction.Word);
            if (opcode is null || !opcode.HasEffect)
            {
                // An unsettled effect is reported by the file's linear look; the path stops here.
                return -1;
            }

            var pops = opcode.Pops!.Value;
            if (stack.Count < pops)
            {
                Report(FalloutScriptConditionKind.ArgumentCountShort, instruction.Offset, procedure,
                    $"{opcode.Name} takes {pops} values and finds {stack.Count} here");
                return -1;
            }

            stack.RemoveRange(stack.Count - pops, pops);
            for (var i = 0; i < opcode.Pushes!.Value; i++)
            {
                stack.Add(Slot.Result);
            }

            return k + 1;
        }

        private int Jump(Slot target, int offset, int? procedure, int low, int high)
        {
            if (target.Kind != SlotKind.Constant)
            {
                return Stop(offset, procedure, "a jump's target is not a constant");
            }

            if (target.Number < FalloutScriptFile.BootstrapLength)
            {
                Report(FalloutScriptConditionKind.JumpIntoBootstrap, offset, procedure,
                    $"jumps to 0x{target.Number:X} inside the bootstrap: exit program");
                return -1;
            }

            var index = target.Number > int.MaxValue ? -1 : file.IndexOf((int)target.Number);
            if (index < 0)
            {
                return Stop(offset, procedure, $"a jump's target 0x{target.Number:X} is not on an instruction");
            }

            if (target.Number >= low && target.Number < high)
            {
                return index;
            }

            if (procedure is null && file.Procedures.Any(p => p.BodyOffset == target.Number))
            {
                // The init code ends with a jump to start's body.
                return -1;
            }

            Report(FalloutScriptConditionKind.PathDoesNotReturn, offset, procedure,
                $"jumps to 0x{target.Number:X}, outside its procedure");
            return -1;
        }

        private int Branch(
            FalloutScriptInstruction instruction, int k, List<Slot> stack, List<Slot> returns, int frame, int low,
            int high, int? procedure, Stack<Path> work, int replaced)
        {
            var offset = instruction.Offset;
            if (stack.Count == 0)
            {
                return Stop(offset, procedure, "the stack runs out at a condition");
            }

            stack.RemoveAt(stack.Count - 1);
            if (stack.Count == 0)
            {
                return Stop(offset, procedure, "the stack runs out at a condition's target");
            }

            var target = stack[^1];
            if (instruction.Value != FalloutScriptOpcode.WhileValue)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (target.Kind != SlotKind.Constant)
            {
                return Stop(offset, procedure, "a condition's target is not a constant");
            }

            var index = target.Number > int.MaxValue ? -1 : file.IndexOf((int)target.Number);
            if (index < 0)
            {
                return Stop(offset, procedure, $"a condition's target 0x{target.Number:X} is not on an instruction");
            }

            if (target.Number < low || target.Number >= high)
            {
                Report(FalloutScriptConditionKind.PathDoesNotReturn, offset, procedure,
                    $"a condition jumps to 0x{target.Number:X}, outside its procedure");
                return -1;
            }

            // The jump is taken when the condition is 0; a while's taken path pops its target.
            var taken = new List<Slot>(stack);
            if (instruction.Value == FalloutScriptOpcode.WhileValue)
            {
                taken.RemoveAt(taken.Count - 1);
            }

            work.Push(new Path(index, taken, [.. returns], frame, replaced));
            return k + 1;
        }

        private int Call(int k, List<Slot> stack, List<Slot> returns, int offset, int? procedure)
        {
            if (stack.Count < 2)
            {
                return Stop(offset, procedure, "the stack runs out at a call");
            }

            var index = stack[^1];
            var count = stack[^2];
            stack.RemoveRange(stack.Count - 2, 2);
            if (count.Kind != SlotKind.Constant || count.Number > MaximumCallArguments)
            {
                return Stop(offset, procedure, "a call's argument count is not a small constant");
            }

            if (index.Kind == SlotKind.Constant)
            {
                if (index.Number >= file.Procedures.Count)
                {
                    Report(FalloutScriptConditionKind.OperandOutsideTable, offset, procedure,
                        $"calls procedure {index.Number}, past the {file.Procedures.Count} the script has");
                }
                else if (file.Procedures[(int)index.Number].ArgumentCount != count.Number)
                {
                    var callee = (int)index.Number;
                    Report(FalloutScriptConditionKind.CallArgumentCount, offset, procedure,
                        $"passes {count.Number} argument(s) to {file.ProcedureName(callee)} (procedure {callee}), "
                        + $"which takes {file.Procedures[callee].ArgumentCount}");
                }
            }

            if (stack.Count < count.Number)
            {
                return Stop(offset, procedure, "the stack runs out at a call's arguments");
            }

            stack.RemoveRange(stack.Count - (int)count.Number, (int)count.Number);
            if (returns.Count > 0)
            {
                returns.RemoveAt(returns.Count - 1);
            }

            stack.Add(new Slot(SlotKind.CallResult, 0));
            return k + 1;
        }

        private int Stop(int offset, int? procedure, string words)
        {
            Report(FalloutScriptConditionKind.FlowNotFollowed, offset, procedure, words);
            return -1;
        }

        private void Report(FalloutScriptConditionKind kind, int offset, int? procedure, string words)
        {
            if (_once.Add((kind, offset)))
            {
                Conditions.Add(new FalloutScriptCondition(kind, offset, procedure, words));
            }
        }
    }
}
