using System.Globalization;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>What a dialogue event does.</summary>
internal enum VanBurenDialogueEventKind
{
    /// <summary><c>RegisterNodeText(id)</c>: a line the node registers.</summary>
    Line,

    /// <summary><c>RegisterReply(n, id, action, link)</c>: a reply the node's reply function registers.</summary>
    Reply,

    /// <summary>A <c>CALL</c> of a node function <c>N&lt;m&gt;</c>: a link leads to node m.</summary>
    Node,

    /// <summary><c>SetNodeTextFunction("EndDialogue")</c>: a link ends the conversation.</summary>
    End
}

/// <summary>
///     A script function a dialogue event is guarded by or runs, and what its body reads as: a function whose whole
///     body is <c>CONST.pri c</c> (or <c>ZERO.pri</c>) then <c>RETN</c> only returns that constant. The generated
///     scripts hold hundreds of such stubs (<c>RC1_N1</c>, <c>LA1_R1_N2</c>); a condition returning a non-zero
///     constant always holds and an action returning one does nothing, read from the code, never evaluated.
/// </summary>
/// <param name="Name">The function's name.</param>
/// <param name="Constant">The constant the body only returns, or null when the body does more (or is not held).</param>
internal sealed record VanBurenDialogueCall(string Name, int? Constant)
{
    /// <summary>As a condition: always true (a non-zero constant).</summary>
    public bool AlwaysHolds => Constant is not null and not 0;

    /// <summary>As a condition: never true (it returns 0).</summary>
    public bool NeverHolds => Constant == 0;

    /// <summary>As an action: no effect (it only returns a constant).</summary>
    public bool DoesNothing => Constant is not null;
}

/// <summary>
///     One event of a dialogue function, with the calls before it since the previous event: those whose result a
///     JZER or JNZ tests right after (its conditions) and the others (its actions), in code order.
/// </summary>
/// <param name="Kind">What the event does.</param>
/// <param name="Offset">The code offset of the call making it.</param>
/// <param name="Conditions">The tested calls before it.</param>
/// <param name="Actions">The untested calls before it.</param>
/// <param name="Otherwise">
///     Whether it lies in the else part of an earlier event's <c>if</c>: an earlier event is followed by a forward
///     JUMP past it (the editor's generated code chains its links and node lines as if, else if).
/// </param>
internal sealed record VanBurenDialogueEvent(
    VanBurenDialogueEventKind Kind,
    int Offset,
    IReadOnlyList<VanBurenDialogueCall> Conditions,
    IReadOnlyList<VanBurenDialogueCall> Actions,
    bool Otherwise)
{
    /// <summary>A line's or a reply's one-based English.stf id, or null when not a constant.</summary>
    public int? StringId { get; init; }

    /// <summary>A reply's number (RegisterReply's first argument), or null.</summary>
    public int? ReplyNumber { get; init; }

    /// <summary>A reply's action function name (its third argument), or null.</summary>
    public string? ActionFunction { get; init; }

    /// <summary>A reply's link function name (its fourth argument), or null.</summary>
    public string? LinkFunction { get; init; }

    /// <summary>A Node event's node number.</summary>
    public int? Node { get; init; }

    /// <summary>The conditions that do not always hold, in code order: the ones a view shows.</summary>
    public IEnumerable<VanBurenDialogueCall> ShownConditions => Conditions.Where(static call => !call.AlwaysHolds);

    /// <summary>The actions that do something, in code order: the ones a view shows.</summary>
    public IEnumerable<VanBurenDialogueCall> ShownActions => Actions.Where(static call => !call.DoesNothing);

    /// <summary>Whether no shown condition guards the event and it is no else part: it always happens.</summary>
    public bool Unconditional => !Otherwise && Conditions.All(static call => call.AlwaysHolds);
}

/// <summary>A reply's link function and the ways on it holds: node calls and ends, in code order.</summary>
/// <param name="Function">The link function's name (<c>RL&lt;n&gt;_N&lt;k&gt;</c>).</param>
/// <param name="Exists">Whether the script holds a function of that name.</param>
/// <param name="Alternatives">Its Node and End events, in code order.</param>
internal sealed record VanBurenDialogueLink(
    string Function,
    bool Exists,
    IReadOnlyList<VanBurenDialogueEvent> Alternatives)
{
    /// <summary>
    ///     The one node the link always leads to: one alternative, a node call, unconditional; else null. A reply with
    ///     such a link steps straight into that node.
    /// </summary>
    public int? DirectNode => Alternatives is [{ Kind: VanBurenDialogueEventKind.Node, Unconditional: true } only]
        ? only.Node
        : null;

    /// <summary>Whether the link always ends the conversation: one alternative, an end, unconditional.</summary>
    public bool AlwaysEnds => Alternatives is [{ Kind: VanBurenDialogueEventKind.End, Unconditional: true }];
}

/// <summary>A reply a node offers: its registration and its link.</summary>
/// <param name="Registration">The RegisterReply event (its number, its id, its conditions).</param>
/// <param name="Action">The action function it names, read as a call, or null when it names none.</param>
/// <param name="Link">Its link.</param>
internal sealed record VanBurenDialogueReply(
    VanBurenDialogueEvent Registration,
    VanBurenDialogueCall? Action,
    VanBurenDialogueLink Link);

/// <summary>A node function <c>N&lt;k&gt;</c>: its name, its lines and its replies.</summary>
/// <param name="Number">k.</param>
/// <param name="Function">The function's name.</param>
/// <param name="Label">The node's name (SetCurrentNodeName's argument), or null.</param>
/// <param name="ReplyFunction">The reply function it names (SetNodeTextFunction's argument), or null.</param>
/// <param name="Actions">The calls it makes before naming itself (its node action, <c>NA&lt;k&gt;</c>).</param>
/// <param name="Lines">Its RegisterNodeText events, in code order.</param>
/// <param name="Replies">The replies its reply function registers, in code order.</param>
internal sealed record VanBurenDialogueNode(
    int Number,
    string Function,
    string? Label,
    string? ReplyFunction,
    IReadOnlyList<VanBurenDialogueCall> Actions,
    IReadOnlyList<VanBurenDialogueEvent> Lines,
    IReadOnlyList<VanBurenDialogueReply> Replies);

/// <summary>
///     The conversation a type-300 script holds, rebuilt from its code as F3.exe runs it, never emulated (READ 1.6
///     with VERIFY's corrections). <c>DialogueManager::BeginDialogue</c> (0x55edb0) loads <c>NAME.dlg</c> and runs
///     the public <c>OnStartDialogue</c>, which CALLs the start link <c>RL1_N1</c> (36 of 36; correction 46: no script
///     calls <c>N1</c>, the editor's "Starting Conditions" node). A link function tests its link conditions and CALLs
///     a node function <c>N&lt;m&gt;</c> or calls <c>SetNodeTextFunction("EndDialogue")</c>. A node function names
///     itself (<c>SetCurrentNodeName</c>), names its reply function
///     (<c>SetNodeTextFunction("NU&lt;k&gt;_N&lt;k&gt;")</c>) and registers its lines (<c>RegisterNodeText(id)</c>,
///     each behind its own condition); the reply function registers each reply behind its condition
///     (<c>RegisterReply(n, id, "RA&lt;n&gt;_N&lt;k&gt;", "RL&lt;n&gt;_N&lt;k&gt;")</c>: the number, the player's
///     line, the action and the link, F3.exe 0x5c4060).
///     Retail: 36 scripts, 504 nodes, 642 lines, 1,676 replies, every reply linked (608 naming EndDialogue, 602 of them
///     only it). Conditions are named, never evaluated.
/// </summary>
internal sealed class VanBurenDialogueScript
{
    /// <summary>The public the game runs first.</summary>
    public const string StartFunction = "OnStartDialogue";

    /// <summary>The reply function name that ends the conversation.</summary>
    public const string EndFunction = "EndDialogue";

    private readonly Dictionary<string, int> _functions;
    private readonly List<VanBurenSmallCall>[] _callsByFunction;

    private VanBurenDialogueScript(VanBurenSmallScript script)
    {
        Script = script;
        _functions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var j = 0; j < script.Functions.Count; j++)
        {
            _functions.TryAdd(script.Functions[j].Name, j);
        }

        _callsByFunction = new List<VanBurenSmallCall>[script.Functions.Count];
        for (var j = 0; j < _callsByFunction.Length; j++)
        {
            _callsByFunction[j] = [];
        }

        foreach (var call in script.Calls)
        {
            if (call.Function >= 0 && call.Function < _callsByFunction.Length)
            {
                _callsByFunction[call.Function].Add(call);
            }
        }
    }

    /// <summary>The script.</summary>
    public VanBurenSmallScript Script { get; }

    /// <summary>Whether the script holds <c>OnStartDialogue</c>, the public the game runs.</summary>
    public bool HasStart { get; private set; }

    /// <summary>The script functions <c>OnStartDialogue</c> calls, in code order (<c>RL1_N1</c> on 36 of 36).</summary>
    public IReadOnlyList<string> StartCalls { get; private set; } = [];

    /// <summary>The start links: each function OnStartDialogue calls that holds a node call or an end.</summary>
    public IReadOnlyList<VanBurenDialogueLink> Start { get; private set; } = [];

    /// <summary>The node functions, by number.</summary>
    public IReadOnlyList<VanBurenDialogueNode> Nodes { get; private set; } = [];

    /// <summary>How many lines the nodes register.</summary>
    public int LineCount => Nodes.Sum(static node => node.Lines.Count);

    /// <summary>How many replies the nodes register.</summary>
    public int ReplyCount => Nodes.Sum(static node => node.Replies.Count);

    /// <summary>Whether some code CALLs <c>N<paramref name="number" /></c> (a start or reply link).</summary>
    /// <param name="number">The node number.</param>
    /// <returns>True when a link leads to it.</returns>
    public bool IsCalled(int number)
    {
        foreach (var call in Script.Calls)
        {
            if (!call.Native && NodeNumber(call.Name) == number)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The node numbered <paramref name="number" />, or null.</summary>
    /// <param name="number">The node number.</param>
    /// <returns>The node, or null.</returns>
    public VanBurenDialogueNode? NodeNumbered(int number)
    {
        foreach (var node in Nodes)
        {
            if (node.Number == number)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>The calls a function's body makes, in code order; empty when the script holds no such one.</summary>
    /// <param name="function">The function's name.</param>
    /// <returns>The calls.</returns>
    public IReadOnlyList<VanBurenSmallCall> CallsIn(string function)
    {
        ArgumentNullException.ThrowIfNull(function);
        return _functions.TryGetValue(function, out var index) ? _callsByFunction[index] : [];
    }

    /// <summary>
    ///     The node number of a node function's name (<c>N12</c> is 12), or null for any other name.
    /// </summary>
    /// <param name="name">A function name.</param>
    /// <returns>The number, or null.</returns>
    public static int? NodeNumber(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length < 2 || name[0] != 'N')
        {
            return null;
        }

        for (var i = 1; i < name.Length; i++)
        {
            if (!char.IsAsciiDigit(name[i]))
            {
                return null;
            }
        }

        return int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>Reads the conversation a script holds (none when it holds no node function).</summary>
    /// <param name="script">A parsed script.</param>
    /// <returns>The conversation.</returns>
    public static VanBurenDialogueScript Read(VanBurenSmallScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var dialogue = new VanBurenDialogueScript(script);
        dialogue.Build();
        return dialogue;
    }

    private void Build()
    {
        var calls = new Dictionary<int, VanBurenSmallCall>();
        foreach (var call in Script.Calls)
        {
            calls[call.Instruction] = call;
        }

        if (_functions.TryGetValue(StartFunction, out var start))
        {
            HasStart = true;
            var names = _callsByFunction[start].Where(static call => !call.Native)
                .Select(static call => call.Name).ToList();
            StartCalls = names;
            var links = new List<VanBurenDialogueLink>();
            foreach (var name in names)
            {
                var link = Link(name, calls);
                if (link.Alternatives.Count > 0)
                {
                    links.Add(link);
                }
            }

            Start = links;
        }

        var nodes = new List<VanBurenDialogueNode>();
        for (var j = 0; j < Script.Functions.Count; j++)
        {
            var function = Script.Functions[j];
            if (NodeNumber(function.Name) is not { } number || _functions[function.Name] != j)
            {
                continue;
            }

            var scan = Scan(j, calls);
            var replies = new List<VanBurenDialogueReply>();
            if (scan.ReplyFunction is { } replyFunction && _functions.TryGetValue(replyFunction, out var replyIndex))
            {
                foreach (var registration in Scan(replyIndex, calls).Events)
                {
                    if (registration.Kind != VanBurenDialogueEventKind.Reply)
                    {
                        continue;
                    }

                    var action = registration.ActionFunction is { Length: > 0 } actionName
                        ? CallOf(actionName)
                        : null;
                    var link = registration.LinkFunction is { Length: > 0 } linkName
                        ? Link(linkName, calls)
                        : new VanBurenDialogueLink(string.Empty, false, []);
                    replies.Add(new VanBurenDialogueReply(registration, action, link));
                }
            }

            nodes.Add(new VanBurenDialogueNode(number, function.Name, scan.Label, scan.ReplyFunction, scan.Setup,
                [.. scan.Events.Where(static item => item.Kind == VanBurenDialogueEventKind.Line)], replies));
        }

        nodes.Sort(static (left, right) => left.Number.CompareTo(right.Number));
        Nodes = nodes;
    }

    /// <summary>A link function's alternatives (its node calls and ends).</summary>
    private VanBurenDialogueLink Link(string name, Dictionary<int, VanBurenSmallCall> calls)
    {
        if (!_functions.TryGetValue(name, out var index))
        {
            return new VanBurenDialogueLink(name, false, []);
        }

        var alternatives = Scan(index, calls).Events
            .Where(static item => item.Kind is VanBurenDialogueEventKind.Node or VanBurenDialogueEventKind.End)
            .ToList();
        return new VanBurenDialogueLink(name, true, alternatives);
    }

    /// <summary>A call of a function by name, with the constant its body only returns (when that is all).</summary>
    private VanBurenDialogueCall CallOf(string name)
    {
        return new VanBurenDialogueCall(name,
            _functions.TryGetValue(name, out var index) ? ConstantReturn(index) : null);
    }

    /// <summary>
    ///     The constant a function only returns: its body, debug records aside, is <c>CONST.pri c</c> or
    ///     <c>ZERO.pri</c>, then <c>RETN</c> or <c>RET</c>; else null.
    /// </summary>
    private int? ConstantReturn(int index)
    {
        var function = Script.Functions[index];
        int? value = null;
        var count = 0;
        for (var k = function.First + 1; k < function.End; k++)
        {
            var instruction = Script.Instructions[k];
            if (VanBurenSmallOpcode.IsDebug(instruction.Opcode))
            {
                continue;
            }

            count++;
            switch (count)
            {
                case 1 when instruction.Opcode == VanBurenSmallOpcode.ConstPri:
                    value = instruction.Operand;
                    break;
                case 1 when instruction.Opcode == VanBurenSmallOpcode.ZeroPri:
                    value = 0;
                    break;
                case 2 when instruction.Opcode is VanBurenSmallOpcode.Retn or VanBurenSmallOpcode.Ret:
                    break;
                default:
                    return null;
            }
        }

        return count == 2 ? value : null;
    }

    /// <summary>
    ///     Scans one function's body for its events (Line, Reply, Node, End) and, for a node function, its name, its
    ///     reply function and the calls before them. A script call whose result a JZER or JNZ tests right after
    ///     (debug records aside) is a condition, any other an action; a node function call is a Node event. A forward
    ///     JUMP right after an event (after the STACK that frees a native's arguments) opens an else part up to its
    ///     target.
    /// </summary>
    private ScanResult Scan(int index, Dictionary<int, VanBurenSmallCall> calls)
    {
        var function = Script.Functions[index];
        var instructions = Script.Instructions;
        var events = new List<VanBurenDialogueEvent>();
        var setup = new List<VanBurenDialogueCall>();
        var tested = new List<VanBurenDialogueCall>();
        var untested = new List<VanBurenDialogueCall>();
        string? label = null;
        string? replyFunction = null;
        var elseUntil = -1;
        for (var k = function.First + 1; k < function.End; k++)
        {
            if (!calls.TryGetValue(k, out var call))
            {
                continue;
            }

            var offset = instructions[k].Offset;
            VanBurenDialogueEvent? made = null;
            if (!call.Native)
            {
                if (NodeNumber(call.Name) is { } node)
                {
                    made = Event(VanBurenDialogueEventKind.Node, offset) with { Node = node };
                }
                else
                {
                    var next = NextInstruction(k, function.End, false);
                    var isTested = next < function.End &&
                                   instructions[next].Opcode is VanBurenSmallOpcode.Jzer or VanBurenSmallOpcode.Jnz;
                    (isTested ? tested : untested).Add(CallOf(call.Name));
                }
            }
            else
            {
                switch (call.Name)
                {
                    case "RegisterNodeText":
                        made = Event(VanBurenDialogueEventKind.Line, offset) with { StringId = call.Argument(0) };
                        break;
                    case "RegisterReply":
                        made = Event(VanBurenDialogueEventKind.Reply, offset) with
                        {
                            ReplyNumber = call.Argument(0),
                            StringId = call.Argument(1),
                            ActionFunction = Script.ReadString(call.Argument(2)),
                            LinkFunction = Script.ReadString(call.Argument(3))
                        };
                        break;
                    case "SetNodeTextFunction":
                        var text = Script.ReadString(call.Argument(0));
                        if (string.Equals(text, EndFunction, StringComparison.Ordinal))
                        {
                            made = Event(VanBurenDialogueEventKind.End, offset);
                        }
                        else
                        {
                            replyFunction ??= text;
                            Flush();
                        }

                        break;
                    case "SetCurrentNodeName":
                        label ??= Script.ReadString(call.Argument(0));
                        Flush();
                        break;
                }
            }

            if (made is null)
            {
                continue;
            }

            events.Add(made);
            tested.Clear();
            untested.Clear();
            var after = NextInstruction(k, function.End, call.Native);
            if (after < function.End && instructions[after].Opcode == VanBurenSmallOpcode.Jump &&
                instructions[after].Operand > offset)
            {
                elseUntil = Math.Max(elseUntil, instructions[after].Operand);
            }
        }

        return new ScanResult(events, label, replyFunction, setup);

        VanBurenDialogueEvent Event(VanBurenDialogueEventKind kind, int offset)
        {
            return new VanBurenDialogueEvent(kind, offset, [.. tested], [.. untested], elseUntil > offset);
        }

        // A node naming itself or its reply function: the calls before it are the node's own (NA<k>).
        void Flush()
        {
            setup.AddRange(untested);
            tested.Clear();
            untested.Clear();
        }
    }

    /// <summary>The index of the next instruction that is no debug record (and, when asked, no STACK either).</summary>
    private int NextInstruction(int k, int end, bool skipStack)
    {
        var instructions = Script.Instructions;
        k++;
        while (k < end && VanBurenSmallOpcode.IsDebug(instructions[k].Opcode))
        {
            k++;
        }

        if (!skipStack || k >= end || instructions[k].Opcode != VanBurenSmallOpcode.Stack)
        {
            return k;
        }

        k++;
        while (k < end && VanBurenSmallOpcode.IsDebug(instructions[k].Opcode))
        {
            k++;
        }

        return k;
    }

    private sealed record ScanResult(
        List<VanBurenDialogueEvent> Events,
        string? Label,
        string? ReplyFunction,
        List<VanBurenDialogueCall> Setup);
}
