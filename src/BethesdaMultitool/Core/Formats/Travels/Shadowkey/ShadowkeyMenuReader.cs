using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>The form of the text argument of a menu item (<see cref="ShadowkeyMenuText" />).</summary>
internal enum ShadowkeyMenuTextKind
{
    /// <summary>An integer, read by BMT as a 0-based id of <c>stringtable.eng</c>.</summary>
    StringId,

    /// <summary>A string literal.</summary>
    Literal,

    /// <summary>One name whose last assignment before the item, on the item's path, is one literal.</summary>
    BareName,

    /// <summary>Anything else, kept as its source.</summary>
    Expression
}

/// <summary>
///     The text argument of an item: an integer id (Id, with the English entry of that id as Value, null when the id is
///     past the table or no table was read); a string literal (Value as the reader reads it, escapes taken); a bare name
///     (Name, with the Value or Id its last assignment on the item's path holds); or an expression (only Source). Source
///     is always the argument's one-line source (<see cref="ShadowkeySimkinLines.OneLine" />). NamedIds: the integer
///     first arguments of ParseActionText and GetLocalizedString calls inside an Expression.
/// </summary>
/// <param name="Kind">The argument's form.</param>
/// <param name="Id">The id of a StringId, or of a BareName whose assignment holds an integer; else null.</param>
/// <param name="Value">The text: the table entry of the id, the literal, or the bare name's literal; else null.</param>
/// <param name="Source">The argument's source on one line.</param>
/// <param name="Name">The bare name; else null.</param>
/// <param name="NamedIds">For an Expression, the ids its ParseActionText and GetLocalizedString calls name.</param>
internal sealed record ShadowkeyMenuText(
    ShadowkeyMenuTextKind Kind, int? Id, string? Value, string Source, string? Name, IReadOnlyList<int> NamedIds);

/// <summary>What the second argument of a choice names.</summary>
internal enum ShadowkeyMenuTargetKind
{
    /// <summary>A kept method of that exact name.</summary>
    Member,

    /// <summary>A name registered by the ordinary menu.</summary>
    NativeMenuMethod,

    /// <summary>A name registered only by the front-end menu hierarchy.</summary>
    RegisteredScreenMethod,

    /// <summary>A member the reader keeps no method of: a method with no body, an unfinished member or a field.</summary>
    SkippedMember,

    /// <summary>No member of the script has that name.</summary>
    NoMember,

    /// <summary>The argument is not a string literal, or there is none.</summary>
    NotLiteral
}

/// <summary>
///     The second argument of a choice: its kind, the name as the reader reads it (or the argument's one-line source when
///     it is not a string), the matched member's name and line (Member, SkippedMember, or an ordinary script fallback), and for
///     SkippedMember the matched member's kind. Lines count CR LF, LF and a lone CR each as one line end.
/// </summary>
/// <param name="Kind">What the argument names.</param>
/// <param name="Written">The name as read, or the argument's source; empty when there is no second argument.</param>
/// <param name="MemberName">The matched member's name; else null.</param>
/// <param name="MemberLine">The line of the matched member's name; else null.</param>
/// <param name="SkippedKind">For SkippedMember, what the walk made of the member; else null.</param>
internal sealed record ShadowkeyMenuTarget(
    ShadowkeyMenuTargetKind Kind, string Written, string? MemberName, int? MemberLine,
    ShadowkeySimkinMemberKind? SkippedKind)
{
    public ShadowkeyMenuRegistration? Native { get; init; }
    public ShadowkeyMenuReceiver Receiver { get; init; }
}

/// <summary>
///     One enclosing head as stored: the block's id (<see cref="ShadowkeySimkinBlock.Id" />), its kind, its one-line
///     head, its keyword's line, and for an else the one-line head of its if (null when unpaired), for a case the
///     one-line head of its switch (null outside a switch). Lines count CR LF, LF and a lone CR each as one line end.
/// </summary>
/// <param name="BlockId">The block's id in its method's body (0 is the body).</param>
/// <param name="Kind">The block's kind: If, Else, While, For, Foreach or Case.</param>
/// <param name="Head">The head between the parentheses, or a case's label, on one line; null for an else.</param>
/// <param name="Line">The line of the block's keyword.</param>
/// <param name="IfHead">For an else, the head of the if it follows; else null.</param>
/// <param name="SwitchHead">For a case, the head of its switch; else null.</param>
internal sealed record ShadowkeyMenuHead(
    int BlockId, ShadowkeySimkinBlockKind Kind, string? Head, int Line, string? IfHead, string? SwitchHead)
{
    /// <summary>
    ///     BMT's short reading of the head (<see cref="ShadowkeyMenuConditions" />): set by the menu reader on every head
    ///     it builds (<see cref="ShadowkeyMenuReading.None" /> where no rule reads it); null on a head built without one.
    /// </summary>
    public ShadowkeyMenuReading? Reading { get; init; }
}

/// <summary>What one entry of a menu member is.</summary>
internal enum ShadowkeyMenuEntryKind
{
    /// <summary>An AddStaticItem call statement.</summary>
    StaticItem,

    /// <summary>An AddMenuItem call statement.</summary>
    Choice,

    /// <summary>A statement BMT shows: calls of the player, the level, the opener, the menu calls, the script's own members, and returns.</summary>
    Effect
}

/// <summary>
///     One item or effect: Ordinal (its statement's ordinal in the member); its kind; its line (of its statement's first
///     token); its statement's one-line source; its text and target (items); After: the one-line source of each argument
///     after the text (an AddStaticItem's from its second argument on, an AddMenuItem's from its third); Within: the
///     heads between its variant's block and its own block, outermost first (for an entry in no variant: between the body
///     and its block); AfterReturnLine (the return the entry follows); Cleared (items only). Lines count CR LF, LF and a
///     lone CR each as one line end.
/// </summary>
/// <param name="Ordinal">The statement's ordinal in its method.</param>
/// <param name="Kind">Static item, choice or effect.</param>
/// <param name="Line">The line of the statement's first token.</param>
/// <param name="Source">The statement's source on one line.</param>
/// <param name="Text">An item's text; null for an effect.</param>
/// <param name="Target">A choice's target; else null.</param>
/// <param name="After">The arguments after the text, each on one line.</param>
/// <param name="Within">The heads around the entry inside its variant, outermost first.</param>
/// <param name="AfterReturnLine">The line of the return the entry follows in source order, or null.</param>
/// <param name="Cleared">Whether a ClearMenu call statement stands before the item in its block or an enclosing one.</param>
internal sealed record ShadowkeyMenuEntry(
    int Ordinal, ShadowkeyMenuEntryKind Kind, int Line, string Source, ShadowkeyMenuText? Text,
    ShadowkeyMenuTarget? Target, IReadOnlyList<string> After, IReadOnlyList<ShadowkeyMenuHead> Within,
    int? AfterReturnLine, bool Cleared)
{
    /// <summary>A preceding return in this statement's own block or an enclosing block.</summary>
    internal int? BlockingReturnLine { get; init; }
}

/// <summary>
///     A variant: its block Id; its Line, the line of its block's opening <c>{</c>, or for the body the line of its first
///     entry; its heads (the variant block's and its ancestors', outermost first, the body none); its entries in ordinal
///     order; the other statements it holds.
/// </summary>
/// <param name="BlockId">The block that directly holds an item (0 for the body).</param>
/// <param name="Line">The line of its <c>{</c>, or of the body's first entry.</param>
/// <param name="Heads">The heads of its block and the blocks around it, outermost first.</param>
/// <param name="Entries">Its items and effects in statement order.</param>
/// <param name="OtherStatements">Its statements that are neither an entry nor a ClearMenu before its first item.</param>
internal sealed record ShadowkeyMenuVariant(
    int BlockId, int Line, IReadOnlyList<ShadowkeyMenuHead> Heads, IReadOnlyList<ShadowkeyMenuEntry> Entries,
    int OtherStatements);

/// <summary>
///     A kept method as the menu record prints it: a page (Variants not empty) or another member (Outside holds its
///     effects and OutsideOther its other statements); for a page, Outside holds the effects that stand in no variant;
///     Unstructured holds the reason of an unstructured method (then nothing else is read).
/// </summary>
/// <param name="Name">The method's name.</param>
/// <param name="Line">The line of its name.</param>
/// <param name="Variants">Its variants, in the order of their blocks; empty for a member that adds no item.</param>
/// <param name="Outside">Its effects that stand in no variant.</param>
/// <param name="OutsideOther">Its other statements that stand in no variant.</param>
/// <param name="Unstructured">The reason the method is unstructured, or null.</param>
internal sealed record ShadowkeyMenuMember(
    string Name, int Line, IReadOnlyList<ShadowkeyMenuVariant> Variants, IReadOnlyList<ShadowkeyMenuEntry> Outside,
    int OutsideOther, string? Unstructured);

/// <summary>The menu reading of one script: members in print order (Init, else OnDisplay, first), the entry's name, and the notes.</summary>
/// <param name="Key">The script's key.</param>
/// <param name="Members">The kept methods read, in print order.</param>
/// <param name="Entry">The entry member's name (Init, else OnDisplay), or null.</param>
/// <param name="Notes">The later-member, id, else and bound sentences, in that order.</param>
internal sealed record ShadowkeyMenuScript(
    string Key, IReadOnlyList<ShadowkeyMenuMember> Members, string? Entry, IReadOnlyList<string> Notes);

/// <summary>
///     BMT's reading of a menu script's text, member by member, over the blocks, statements and call places the records
///     cut once per file (<see cref="ShadowkeyParsedScript.Bodies" />): no second cut, no second lexer, nothing
///     evaluated; the game's own rules are not read. The scripts are Latin-1 text, one byte one character, so a
///     character offset is a byte offset; the install's binary files are LITTLE-endian (the N-Gage's ARM), which nothing
///     here reads. Every line it gives counts CR LF, LF and a lone CR each as one line end. See
///     docs/formats/reference/shadowkey.md.
/// </summary>
/// <remarks>
///     <para>
///         Items: a receiver-less AddStaticItem or AddMenuItem call (exact name) of a kept method whose place is closed,
///         in a statement and in no head. A page is a kept method holding an item; a variant is a block that directly
///         holds an item's statement and has no ancestor that directly holds one; a body that directly holds one is the
///         page's only variant. A variant's entries are its items and effects in statement order; its other statements
///         are counted; the statements of a page in no variant are its Outside entries and count.
///     </para>
///     <para>
///         Text: an integer is a string id; a string a literal; one name that is not a parameter is a bare name when its
///         last assignment before the item (an assignment, or a call assigned to it) stands in the item's block or an
///         enclosing one and assigns one string or integer literal, and no while, for or foreach block around the item
///         assigns it again; anything else is an expression. Cleared: a receiver-less ClearMenu call statement stands
///         earlier in the item's block or an enclosing one; a ClearMenu that precedes a variant's first item and stands
///         in its block or an enclosing one is neither an entry nor counted. Target: native lookup by ASCII case, then the first child of the exact script name;
///         not a string: not literal. Effect: a return; a call statement not assigned whose chain starts with
///         <c>GetPlayer ( )</c>, <c>Level</c> or <c>GetOpener ( )</c>; a call of Quit, QuitAndDestroyOpener,
///         QueryDestroy, OpenMenu, CreateMenu, SetPrevMenu, ClearMenu or a kept method of the script (receiver-less,
///         assigned or not, names compared exactly); <c>self.</c> and a kept method; an assignment, or an assigned call,
///         whose target starts with one of the three owners and a dot. After the return: the first return, in source
///         order, held by a block inside the entry's variant that closed before the entry, unless an if on the return's
///         path has an else that holds the entry. Print order: the first exact child Init if it is a kept method, else OnDisplay under the same rule, then every other kept method in file order. An unstructured method is named with its
///         reason only.
///     </para>
///     <para>
///         Bounds: at most <see cref="MaximumMembers" /> members, <see cref="MaximumVariants" /> variants per member and
///         <see cref="MaximumEntries" /> entries per variant (and per member outside its variants); past each the rest
///         are not read (no entry past its bound is built) and a note says how many. A bare-name text looks its name up
///         in a per-member index of assignments; an after-the-return check walks the member's earlier returns, each with
///         its block chain (at most 64 deep), only for an entry its bound admits.
///     </para>
///     <para>
///         Readings: every head the reader builds carries BMT's short reading of it by
///         <see cref="ShadowkeyMenuConditions" /> (one <see cref="ShadowkeyMenuConditionReader" /> per member), or none;
///         the stored head beside it never changes.
///     </para>
/// </remarks>
internal static class ShadowkeyMenuReader
{
    /// <summary>The most kept methods of one script read.</summary>
    public const int MaximumMembers = 1024;

    /// <summary>The most variants of one member read.</summary>
    public const int MaximumVariants = 256;

    /// <summary>The most entries of one variant (or of one member outside its variants) read.</summary>
    public const int MaximumEntries = 1024;

    private const string StaticItemName = "AddStaticItem";
    private const string ChoiceName = "AddMenuItem";
    private const string ClearMenuName = "ClearMenu";
    private const string SelfName = "self";

    /// <summary>The receiver-less calls whose call statement is an effect (besides the script's own methods).</summary>
    private static readonly HashSet<string> MenuCalls = new(
        ["Quit", "QuitAndDestroyOpener", "QueryDestroy", "OpenMenu", "CreateMenu", "SetPrevMenu", ClearMenuName],
        StringComparer.Ordinal);

    /// <summary>The calls whose integer first argument an Expression text names.</summary>
    private static readonly HashSet<string> NamingTextCalls =
        new(["ParseActionText", "GetLocalizedString"], StringComparer.Ordinal);

    /// <summary>Whether a kept method of the script holds an item call (see <see cref="IsAnchor" />).</summary>
    /// <param name="script">The file as the records parsed it, with its bodies.</param>
    /// <returns>True when the script adds an item.</returns>
    public static bool HasAnchor(ShadowkeyParsedScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var methods = script.Script.Methods;
        var count = Math.Min(methods.Count, script.Bodies.Count);
        for (var m = 0; m < count; m++)
        {
            var calls = methods[m].Calls;
            foreach (var place in script.Bodies[m].CallPlaces)
            {
                if (place.CallOrdinal < calls.Count && IsAnchor(calls[place.CallOrdinal], place))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a call is an item: AddStaticItem or AddMenuItem, receiver-less, closed, in a statement.</summary>
    /// <param name="call">The call.</param>
    /// <param name="place">Where it stands.</param>
    /// <returns>True for an item call.</returns>
    public static bool IsAnchor(ShadowkeySimkinCall call, ShadowkeySimkinCallPlace place)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(place);
        return place.IsClosed && place.HeadBlockId is null && place.StatementOrdinal is not null &&
               call.Receiver.Length == 0 &&
               (string.Equals(call.Method, StaticItemName, StringComparison.Ordinal) ||
                string.Equals(call.Method, ChoiceName, StringComparison.Ordinal));
    }

    /// <summary>The members of a parsed script with its bodies (see the type remarks); never throws for content.</summary>
    /// <param name="script">The file as the records parsed it, with one body per kept method.</param>
    /// <param name="english">The English texts by id, or null when no table was read.</param>
    /// <param name="cancellationToken">Checked before each member and while statements are walked.</param>
    /// <param name="receiver">The established menu receiver, or Unknown when only the authored script is known.</param>
    /// <param name="rollHost">Receiver evidence for native Random in conditions.</param>
    /// <returns>The menu reading.</returns>
    /// <exception cref="ArgumentException"><paramref name="script" /> does not hold one body per kept method.</exception>
    public static ShadowkeyMenuScript Read(
        ShadowkeyParsedScript script, IReadOnlyList<string>? english, CancellationToken cancellationToken,
        ShadowkeyMenuReceiver receiver = ShadowkeyMenuReceiver.Unknown, ShadowkeyRollHost rollHost = ShadowkeyRollHost.Unknown)
    {
        ArgumentNullException.ThrowIfNull(script);
        cancellationToken.ThrowIfCancellationRequested();
        var simkin = script.Script;
        if (script.Bodies.Count != simkin.Methods.Count)
        {
            throw new ArgumentException("the parsed script needs one body per kept method", nameof(script));
        }

        var context = new ScriptContext(script, english, receiver, rollHost);
        var order = PrintOrder(simkin, out var entry);
        var read = Math.Min(order.Length, MaximumMembers);
        var members = new List<ShadowkeyMenuMember>(read);
        var elseNotes = new List<string>();
        var boundNotes = new List<string>();
        for (var i = 0; i < read; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var m = order[i];
            var body = script.Bodies[m];
            elseNotes.AddRange(body.Notes);
            members.Add(new MemberReading(context, simkin.Methods[m], body, boundNotes, cancellationToken).Read());
        }

        if (order.Length > read)
        {
            var rest = order.Length - read;
            boundNotes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{rest} more {Plural(rest, "member", "members")} not read (the {MaximumMembers}-member bound)"));
        }

        var notes = new List<string>();
        notes.AddRange(LaterMemberNotes(context));
        notes.AddRange(context.IdNotes());
        notes.AddRange(elseNotes);
        notes.AddRange(boundNotes);
        return new ShadowkeyMenuScript(script.Key, members.AsReadOnly(), entry, notes.AsReadOnly());
    }

    /// <summary>The singular for 1, else the plural.</summary>
    internal static string Plural(long count, string singular, string plural)
    {
        return count == 1 ? singular : plural;
    }

    /// <summary>
    ///     The exact entry method first, then every other kept method in file order.
    /// </summary>
    private static int[] PrintOrder(ShadowkeySimkinScript simkin, out string? entry)
    {
        var methods = simkin.Methods;
        var first = FirstMethodIndex(simkin, "Init");
        if (first < 0)
        {
            first = FirstMethodIndex(simkin, "OnDisplay");
        }

        entry = first >= 0 ? methods[first].Name : null;
        var order = new int[methods.Count];
        var n = 0;
        if (first >= 0)
        {
            order[n] = first;
            n++;
        }

        for (var m = 0; m < methods.Count; m++)
        {
            if (m != first)
            {
                order[n] = m;
                n++;
            }
        }

        return order;
    }

    internal static int FirstMethodIndex(ShadowkeySimkinScript script, string name)
    {
        var child = script.Members.FirstOrDefault(member => string.Equals(member.Name, name, StringComparison.Ordinal));
        if (child?.Kind == ShadowkeySimkinMemberKind.Method)
        {
            for (var index = 0; index < script.Methods.Count; index++)
            {
                if (script.Methods[index].SourceStart == child.SourceStart)
                {
                    return index;
                }
            }
        }

        return -1;
    }

    /// <summary>One sentence per later method of a kept name, with both lines.</summary>
    private static List<string> LaterMemberNotes(ScriptContext context)
    {
        var notes = new List<string>();
        var members = context.Script.Script.Members;
        foreach (var member in members)
        {
            if (member.Kind != ShadowkeySimkinMemberKind.LaterMethod)
            {
                continue;
            }

            context.FirstChild.TryGetValue(member.Name, out var kept);
            if (kept is null)
            {
                continue;
            }

            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"a later member '{member.Name}' (line {context.LineOf(member.SourceStart)}) is not read; the first declaration is at line {context.LineOf(kept.SourceStart)}"));
        }

        return notes;
    }

    /// <summary>The first index of <paramref name="values" /> (ascending) whose value is at least <paramref name="value" />.</summary>
    private static int LowerBound(IReadOnlyList<int> values, int value)
    {
        var low = 0;
        var high = values.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (values[middle] < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>What every member of one script reads: its text, lines, names, the table and the id notes.</summary>
    private sealed class ScriptContext
    {
        private readonly List<int> _pastIds = [];
        private readonly HashSet<int> _pastSeen = [];
        private bool _noTable;

        public ScriptContext(ShadowkeyParsedScript script, IReadOnlyList<string>? english, ShadowkeyMenuReceiver receiver,
            ShadowkeyRollHost rollHost)
        {
            Script = script;
            English = english;
            Receiver = receiver;
            RollHost = rollHost;
            foreach (var method in script.Script.Methods)
            {
                Kept.Add(method.Name);
            }

            foreach (var member in script.Script.Members)
            {
                FirstChild.TryAdd(member.Name, member);
            }
        }

        public ShadowkeyParsedScript Script { get; }

        public IReadOnlyList<string>? English { get; }

        public HashSet<string> Kept { get; } = new(StringComparer.Ordinal);

        public ShadowkeyMenuReceiver Receiver { get; }
        public ShadowkeyRollHost RollHost { get; }

        public Dictionary<string, ShadowkeySimkinMember> FirstChild { get; } = new(StringComparer.Ordinal);

        public int LineOf(int offset)
        {
            return ShadowkeySimkinLines.LineOf(Script.LineStarts, offset);
        }

        public string OneLine(int start, int length)
        {
            return ShadowkeySimkinLines.OneLine(Script.Text, start, length);
        }

        /// <summary>The English text of an id, or null (past the table, or no table), noting why once.</summary>
        public string? TextOf(int id)
        {
            if (English is null)
            {
                _noTable = true;
                return null;
            }

            if (id >= 0 && id < English.Count)
            {
                return English[id];
            }

            if (_pastSeen.Add(id))
            {
                _pastIds.Add(id);
            }

            return null;
        }

        /// <summary>The id sentences, in the order the ids were met.</summary>
        public List<string> IdNotes()
        {
            var notes = new List<string>(_pastIds.Count + 1);
            var count = English?.Count ?? 0;
            foreach (var id in _pastIds)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"string {id} is past the table's {count} {Plural(count, "entry", "entries")}"));
            }

            if (_noTable)
            {
                notes.Add("no string table was read");
            }

            return notes;
        }
    }

    /// <summary>The reading of one kept method over its body (see the type remarks).</summary>
    private sealed class MemberReading
    {
        private readonly ScriptContext _context;
        private readonly ShadowkeySimkinMethod _method;
        private readonly ShadowkeySimkinBody _body;
        private readonly List<string> _boundNotes;
        private readonly CancellationToken _cancellationToken;
        private readonly IReadOnlyList<ShadowkeySimkinToken> _tokens;
        private readonly IReadOnlyList<ShadowkeySimkinBlock> _blocks;
        private readonly IReadOnlyList<ShadowkeySimkinStatement> _statements;
        private readonly ShadowkeyMenuHead?[] _heads;
        private readonly bool[] _headRead;
        private readonly int[] _elseFor;
        private readonly bool[] _clearedIn;
        private readonly List<ShadowkeySimkinStatement> _returns = [];
        private readonly ShadowkeyMenuConditionReader _conditions;
        private Dictionary<string, List<int>>? _assignments;
        private int[]? _firstTokens;

        public MemberReading(ScriptContext context, ShadowkeySimkinMethod method, ShadowkeySimkinBody body,
            List<string> boundNotes, CancellationToken cancellationToken)
        {
            _context = context;
            _method = method;
            _body = body;
            _boundNotes = boundNotes;
            _cancellationToken = cancellationToken;
            _tokens = method.BodyTokens;
            _blocks = body.Blocks;
            _statements = body.Statements;
            _heads = new ShadowkeyMenuHead?[_blocks.Count];
            _headRead = new bool[_blocks.Count];
            _elseFor = new int[_blocks.Count];
            Array.Fill(_elseFor, -1);
            _clearedIn = new bool[_blocks.Count];
            _conditions = new ShadowkeyMenuConditionReader(method, body, context.RollHost);
            foreach (var block in _blocks)
            {
                if (block.ElseOf is { } ifId && ifId >= 0 && ifId < _elseFor.Length)
                {
                    _elseFor[ifId] = block.Id;
                }
            }

            foreach (var statement in _statements)
            {
                if (statement.Kind == ShadowkeySimkinStatementKind.Return)
                {
                    _returns.Add(statement);
                }
            }
        }

        public ShadowkeyMenuMember Read()
        {
            var name = _method.Name;
            var line = _context.LineOf(_method.SourceStart);
            if (_body.Unstructured is { } reason)
            {
                return new ShadowkeyMenuMember(name, line, [], [], 0, reason);
            }

            var anchors = Anchors();
            var holds = new bool[_blocks.Count];
            for (var s = 0; s < _statements.Count; s++)
            {
                if (anchors[s] is not null)
                {
                    holds[_statements[s].BlockId] = true;
                }
            }

            // Blocks are numbered in the order of their opening braces, so a parent's Id is below its child's.
            var variantOf = new int[_blocks.Count];
            var variantIds = new List<int>();
            for (var id = 0; id < _blocks.Count; id++)
            {
                var parent = _blocks[id].ParentId;
                variantOf[id] = parent >= 0 ? variantOf[parent] : -1;
                if (variantOf[id] < 0 && holds[id])
                {
                    variantOf[id] = id;
                }

                if (variantOf[id] == id)
                {
                    variantIds.Add(id);
                }
            }

            var variantIndex = new int[_blocks.Count];
            Array.Fill(variantIndex, -1);
            for (var k = 0; k < variantIds.Count; k++)
            {
                variantIndex[variantIds[k]] = k;
            }

            var readVariants = Math.Min(variantIds.Count, MaximumVariants);
            if (variantIds.Count > readVariants)
            {
                var rest = variantIds.Count - readVariants;
                _boundNotes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{name}: {rest} more {Plural(rest, "variant", "variants")} not read (the {MaximumVariants}-variant bound)"));
            }

            var firstItem = new int[variantIds.Count];
            Array.Fill(firstItem, int.MaxValue);
            for (var s = 0; s < _statements.Count; s++)
            {
                if (anchors[s] is not null)
                {
                    var v = variantIndex[variantOf[_statements[s].BlockId]];
                    if (firstItem[v] == int.MaxValue)
                    {
                        firstItem[v] = s;
                    }
                }
            }

            // For each block, the latest first item of the variants it holds or is: a ClearMenu standing in it before
            // that item is the fact "no ClearMenu before" is about, neither an entry nor counted.
            var latestFirst = new int[_blocks.Count];
            Array.Fill(latestFirst, -1);
            for (var v = 0; v < variantIds.Count; v++)
            {
                for (var id = variantIds[v]; id >= 0; id = _blocks[id].ParentId)
                {
                    latestFirst[id] = Math.Max(latestFirst[id], firstItem[v]);
                }
            }

            var entries = new List<ShadowkeyMenuEntry>[readVariants];
            var others = new int[readVariants];
            var dropped = new int[readVariants];
            for (var k = 0; k < readVariants; k++)
            {
                entries[k] = [];
            }

            var outside = new List<ShadowkeyMenuEntry>();
            var outsideOther = 0;
            var outsideDropped = 0;
            for (var s = 0; s < _statements.Count; s++)
            {
                if ((s & 255) == 0)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                }

                var statement = _statements[s];
                var block = statement.BlockId;
                var variantBlock = variantOf[block];
                var v = variantBlock >= 0 ? variantIndex[variantBlock] : -1;
                var stop = variantBlock >= 0 ? variantBlock : 0;
                var isClear = IsClearMenu(statement);

                // A statement of a variant past the bound is not read; a ClearMenu before a variant's first item in
                // its block or an enclosing one is neither an entry nor another statement. An entry past its bound is
                // counted, never built.
                var isFact = isClear && statement.Ordinal < latestFirst[block];
                if (v < readVariants && anchors[s] is { } calls)
                {
                    foreach (var call in calls)
                    {
                        if (entries[v].Count < MaximumEntries)
                        {
                            entries[v].Add(Item(call, statement, stop));
                        }
                        else
                        {
                            dropped[v]++;
                        }
                    }
                }
                else if (v < readVariants && !isFact && IsEffect(statement))
                {
                    var list = v >= 0 ? entries[v] : outside;
                    if (list.Count < MaximumEntries)
                    {
                        list.Add(Effect(statement, stop));
                    }
                    else if (v >= 0)
                    {
                        dropped[v]++;
                    }
                    else
                    {
                        outsideDropped++;
                    }
                }
                else if (v < readVariants && !isFact)
                {
                    if (v >= 0)
                    {
                        others[v]++;
                    }
                    else
                    {
                        outsideOther++;
                    }
                }

                if (isClear)
                {
                    _clearedIn[block] = true;
                }
            }

            var variants = new List<ShadowkeyMenuVariant>(readVariants);
            for (var k = 0; k < readVariants; k++)
            {
                var id = variantIds[k];
                int variantLine;
                if (id == 0)
                {
                    variantLine = entries[k].Count > 0 ? entries[k][0].Line : line;
                }
                else
                {
                    variantLine = _context.LineOf(_tokens[_blocks[id].OpenToken].Offset);
                }

                variants.Add(new ShadowkeyMenuVariant(id, variantLine, Within(id, -1), entries[k].AsReadOnly(),
                    others[k]));
                if (dropped[k] > 0)
                {
                    _boundNotes.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{name}, variant {k + 1}: {dropped[k]} more {Plural(dropped[k], "entry", "entries")} not read (the {MaximumEntries}-entry bound)"));
                }
            }

            if (outsideDropped > 0)
            {
                _boundNotes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{name}, outside its variants: {outsideDropped} more {Plural(outsideDropped, "entry", "entries")} not read (the {MaximumEntries}-entry bound)"));
            }

            return new ShadowkeyMenuMember(name, line, variants.AsReadOnly(), outside.AsReadOnly(), outsideOther, null);
        }

        /// <summary>Per statement, the ordinals of the item calls it holds, in call order; null when none.</summary>
        private List<int>?[] Anchors()
        {
            var anchors = new List<int>?[_statements.Count];
            var calls = _method.Calls;
            foreach (var place in _body.CallPlaces)
            {
                if (place.CallOrdinal < calls.Count && IsAnchor(calls[place.CallOrdinal], place) &&
                    place.StatementOrdinal is { } s && s >= 0 && s < anchors.Length)
                {
                    var list = anchors[s];
                    if (list is null)
                    {
                        list = [];
                        anchors[s] = list;
                    }

                    list.Add(place.CallOrdinal);
                }
            }

            return anchors;
        }

        private ShadowkeyMenuEntry Item(int call, ShadowkeySimkinStatement statement, int stop)
        {
            var isChoice = string.Equals(_method.Calls[call].Method, ChoiceName, StringComparison.Ordinal);
            var spans = Spans(_method.CallNameTokens[call]);
            var after = new List<string>();
            for (var a = isChoice ? 2 : 1; a < spans.Count; a++)
            {
                after.Add(SpanSource(spans[a]));
            }

            return new ShadowkeyMenuEntry(
                statement.Ordinal,
                isChoice ? ShadowkeyMenuEntryKind.Choice : ShadowkeyMenuEntryKind.StaticItem,
                _context.LineOf(statement.SourceStart),
                _context.OneLine(statement.SourceStart, statement.SourceLength),
                Text(call, statement, spans),
                isChoice ? Target(call, spans) : null,
                after.AsReadOnly(),
                Within(statement.BlockId, stop),
                AfterReturnLine(statement, stop),
                Cleared(statement.BlockId))
            {
                BlockingReturnLine = BlockingReturnLine(statement)
            };
        }

        private ShadowkeyMenuEntry Effect(ShadowkeySimkinStatement statement, int stop)
        {
            return new ShadowkeyMenuEntry(
                statement.Ordinal,
                ShadowkeyMenuEntryKind.Effect,
                _context.LineOf(statement.SourceStart),
                _context.OneLine(statement.SourceStart, statement.SourceLength),
                null,
                null,
                [],
                Within(statement.BlockId, stop),
                AfterReturnLine(statement, stop),
                false)
            {
                BlockingReturnLine = BlockingReturnLine(statement)
            };
        }

        /// <summary>The text of an item's first argument (see the type remarks).</summary>
        private ShadowkeyMenuText Text(int call, ShadowkeySimkinStatement statement, List<(int First, int End)> spans)
        {
            var arguments = _method.Calls[call].Arguments;
            if (arguments.Count == 0 || spans.Count == 0)
            {
                return new ShadowkeyMenuText(ShadowkeyMenuTextKind.Expression, null, null, string.Empty, null, []);
            }

            var argument = arguments[0];
            var span = spans[0];
            var source = SpanSource(span);
            if (argument.Kind == ShadowkeySimkinArgumentKind.Integer && TryId(argument.Value, out var id))
            {
                return new ShadowkeyMenuText(ShadowkeyMenuTextKind.StringId, id, _context.TextOf(id), source, null, []);
            }

            if (argument.Kind == ShadowkeySimkinArgumentKind.String)
            {
                return new ShadowkeyMenuText(ShadowkeyMenuTextKind.Literal, null, argument.Text, source, null, []);
            }

            if (argument.Kind == ShadowkeySimkinArgumentKind.Expression && span.End - span.First == 1 &&
                _tokens[span.First].Kind == ShadowkeySimkinTokenKind.Identifier &&
                !IsParameter(_tokens[span.First].Text) &&
                BareName(_tokens[span.First].Text, statement, source) is { } bare)
            {
                return bare;
            }

            return new ShadowkeyMenuText(ShadowkeyMenuTextKind.Expression, null, null, source, null,
                NamedIds(call, span));
        }

        private bool IsParameter(string name)
        {
            foreach (var parameter in _method.Parameters)
            {
                if (string.Equals(parameter, name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     The bare-name text, or null when the text is an expression: the last assignment to the name before the
        ///     item (an assignment, or a call assigned to it) stands in the item's block or an enclosing one, assigns one
        ///     string or integer literal, and no while, for or foreach block around the item assigns the name again.
        /// </summary>
        private ShadowkeyMenuText? BareName(string name, ShadowkeySimkinStatement statement, string source)
        {
            if (!Assignments().TryGetValue(name, out var ordinals))
            {
                return null;
            }

            var before = LowerBound(ordinals, statement.Ordinal) - 1;
            if (before < 0)
            {
                return null;
            }

            var last = _statements[ordinals[before]];
            if (!IsWithin(statement.BlockId, last.BlockId))
            {
                return null;
            }

            var value = LiteralOf(last);
            if (value is null)
            {
                return null;
            }

            for (var id = statement.BlockId; id >= 0; id = _blocks[id].ParentId)
            {
                if (_blocks[id].Kind is not (ShadowkeySimkinBlockKind.While or ShadowkeySimkinBlockKind.For
                    or ShadowkeySimkinBlockKind.Foreach))
                {
                    continue;
                }

                // The statements inside a block are those whose first token lies between its braces: one range.
                var low = LowerBound(FirstTokens(), _blocks[id].OpenToken + 1);
                var high = LowerBound(FirstTokens(), _blocks[id].CloseToken);
                var inLoop = LowerBound(ordinals, high) - LowerBound(ordinals, low);
                var lastInLoop = last.Ordinal >= low && last.Ordinal < high ? 1 : 0;
                if (inLoop > lastInLoop)
                {
                    return null;
                }
            }

            return value.Value.Id is { } number
                ? new ShadowkeyMenuText(ShadowkeyMenuTextKind.BareName, number, _context.TextOf(number), source, name, [])
                : new ShadowkeyMenuText(ShadowkeyMenuTextKind.BareName, null, value.Value.Text, source, name, []);
        }

        /// <summary>The literal of an assignment: its string text, or its integer.</summary>
        private readonly record struct AssignedLiteral(string? Text, int? Id);

        /// <summary>
        ///     Per name, the ordinals (ascending) of the statements that assign it: an Assignment whose Target is the name,
        ///     or a Call whose AssignedTo is the name (both compared ordinal). Built once per member, when first asked.
        /// </summary>
        private Dictionary<string, List<int>> Assignments()
        {
            if (_assignments is not null)
            {
                return _assignments;
            }

            var assignments = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var statement in _statements)
            {
                var target = statement.Kind switch
                {
                    ShadowkeySimkinStatementKind.Assignment => statement.Target,
                    ShadowkeySimkinStatementKind.Call => statement.AssignedTo,
                    _ => null
                };
                if (target is null)
                {
                    continue;
                }

                if (!assignments.TryGetValue(target, out var list))
                {
                    list = [];
                    assignments.Add(target, list);
                }

                list.Add(statement.Ordinal);
            }

            _assignments = assignments;
            return assignments;
        }

        /// <summary>The first token of every statement, in statement order (ascending).</summary>
        private int[] FirstTokens()
        {
            if (_firstTokens is not null)
            {
                return _firstTokens;
            }

            var firstTokens = new int[_statements.Count];
            for (var s = 0; s < firstTokens.Length; s++)
            {
                firstTokens[s] = _statements[s].FirstToken;
            }

            _firstTokens = firstTokens;
            return firstTokens;
        }

        /// <summary>The one string or integer literal an Assignment assigns, or null (also for an assigned call).</summary>
        private AssignedLiteral? LiteralOf(ShadowkeySimkinStatement assignment)
        {
            if (assignment.Kind != ShadowkeySimkinStatementKind.Assignment)
            {
                return null;
            }

            // The free = is the first token at or after the end of the Target's source.
            var valueStart = assignment.SourceStart + (assignment.Target?.Length ?? 0);
            var end = assignment.FirstToken + assignment.TokenCount;
            var equals = -1;
            for (var t = assignment.FirstToken; t < end; t++)
            {
                if (_tokens[t].Offset >= valueStart)
                {
                    equals = t;
                    break;
                }
            }

            if (equals < 0 || !_tokens[equals].Is("="))
            {
                return null;
            }

            var last = end;
            if (last > equals + 1 && _tokens[last - 1].Is(";"))
            {
                last--;
            }

            if (last - equals != 2)
            {
                return null;
            }

            var token = _tokens[equals + 1];
            if (token.Kind == ShadowkeySimkinTokenKind.String)
            {
                return new AssignedLiteral(token.Text, null);
            }

            if (token.Kind == ShadowkeySimkinTokenKind.Number && token.Text.All(char.IsAsciiDigit) &&
                int.TryParse(token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return new AssignedLiteral(null, number);
            }

            return null;
        }

        /// <summary>A folded integer argument as an int id, when it fits.</summary>
        private static bool TryId(long value, out int id)
        {
            if (value < int.MinValue || value > int.MaxValue)
            {
                id = 0;
                return false;
            }

            id = (int)value;
            return true;
        }

        /// <summary>The integer first arguments of ParseActionText and GetLocalizedString calls inside the argument.</summary>
        private List<int> NamedIds(int call, (int First, int End) span)
        {
            var ids = new List<int>();
            var calls = _method.Calls;
            var names = _method.CallNameTokens;
            for (var c = call + 1; c < calls.Count && c < names.Count; c++)
            {
                var nameToken = names[c];
                if (nameToken >= span.End)
                {
                    break;
                }

                if (nameToken < span.First || !NamingTextCalls.Contains(calls[c].Method))
                {
                    continue;
                }

                var arguments = calls[c].Arguments;
                if (arguments.Count > 0 && arguments[0].Kind == ShadowkeySimkinArgumentKind.Integer &&
                    TryId(arguments[0].Value, out var id))
                {
                    ids.Add(id);
                    _ = _context.TextOf(id);
                }
            }

            return ids;
        }

        /// <summary>What an AddMenuItem's second argument names (see the type remarks).</summary>
        private ShadowkeyMenuTarget Target(int call, List<(int First, int End)> spans)
        {
            var arguments = _method.Calls[call].Arguments;
            if (arguments.Count < 2 || spans.Count < 2)
            {
                return new ShadowkeyMenuTarget(ShadowkeyMenuTargetKind.NotLiteral, string.Empty, null, null, null);
            }

            var argument = arguments[1];
            if (argument.Kind != ShadowkeySimkinArgumentKind.String)
            {
                return new ShadowkeyMenuTarget(ShadowkeyMenuTargetKind.NotLiteral, SpanSource(spans[1]), null, null,
                    null);
            }

            var name = argument.Text;
            var registration = ShadowkeyMenuNativeMethods.Find(name);
            _context.FirstChild.TryGetValue(name, out var child);
            int? line = child == null ? null : _context.LineOf(child.SourceStart);
            var skipped = child is { Kind: not ShadowkeySimkinMemberKind.Method } ? child.Kind : (ShadowkeySimkinMemberKind?)null;
            var receiver = _context.Receiver;
            if (registration?.Ordinary != null)
            {
                return new(ShadowkeyMenuTargetKind.NativeMenuMethod, name, null, null, null)
                    { Native = registration, Receiver = receiver };
            }

            if (registration != null && receiver != ShadowkeyMenuReceiver.Ordinary)
            {
                var fallback = receiver == ShadowkeyMenuReceiver.Unknown ? child : null;
                return new(ShadowkeyMenuTargetKind.RegisteredScreenMethod, name, fallback?.Name,
                    fallback == null ? null : line, fallback == null ? null : skipped)
                    { Native = registration, Receiver = receiver };
            }

            var kind = child == null ? ShadowkeyMenuTargetKind.NoMember :
                skipped == null ? ShadowkeyMenuTargetKind.Member : ShadowkeyMenuTargetKind.SkippedMember;
            return new(kind, name, child?.Name, line, skipped) { Native = registration, Receiver = receiver };
        }

        /// <summary>
        ///     The token spans of a call's arguments, split at the call's own commas as the reader splits them: every
        ///     span between two commas is kept, the last only when it holds a token.
        /// </summary>
        private List<(int First, int End)> Spans(int nameToken)
        {
            var spans = new List<(int First, int End)>();
            var open = nameToken + 1;
            if (nameToken < 0 || open >= _tokens.Count || !_tokens[open].Is("("))
            {
                return spans;
            }

            var depth = 1;
            var start = open + 1;
            for (var k = open + 1; k < _tokens.Count; k++)
            {
                var token = _tokens[k];
                if (token.Is("("))
                {
                    depth++;
                }
                else if (token.Is(")"))
                {
                    depth--;
                    if (depth == 0)
                    {
                        if (k > start)
                        {
                            spans.Add((start, k));
                        }

                        return spans;
                    }
                }
                else if (token.Is(",") && depth == 1)
                {
                    spans.Add((start, k));
                    start = k + 1;
                }
            }

            if (_tokens.Count > start)
            {
                spans.Add((start, _tokens.Count));
            }

            return spans;
        }

        private string SpanSource((int First, int End) span)
        {
            if (span.End <= span.First)
            {
                return string.Empty;
            }

            var start = _tokens[span.First].Offset;
            var last = _tokens[span.End - 1];
            return _context.OneLine(start, last.Offset + last.Length - start);
        }

        /// <summary>A receiver-less ClearMenu call statement.</summary>
        private bool IsClearMenu(ShadowkeySimkinStatement statement)
        {
            if (statement.Kind != ShadowkeySimkinStatementKind.Call || statement.CallOrdinal is not { } c ||
                c >= _method.Calls.Count)
            {
                return false;
            }

            var call = _method.Calls[c];
            return call.Receiver.Length == 0 && string.Equals(call.Method, ClearMenuName, StringComparison.Ordinal);
        }

        /// <summary>Whether the statement is an effect (see the type remarks).</summary>
        private bool IsEffect(ShadowkeySimkinStatement statement)
        {
            var first = statement.FirstToken;
            var end = statement.FirstToken + statement.TokenCount;
            switch (statement.Kind)
            {
                case ShadowkeySimkinStatementKind.Return:
                    return true;
                case ShadowkeySimkinStatementKind.Assignment:
                    return StartsWithOwner(first, end, true);
                case ShadowkeySimkinStatementKind.Call when statement.CallOrdinal is { } c && c < _method.Calls.Count:
                    var call = _method.Calls[c];
                    var menuOrOwn = call.Receiver.Length == 0 &&
                                    (MenuCalls.Contains(call.Method) || _context.Kept.Contains(call.Method));
                    if (statement.AssignedTo is not null)
                    {
                        return menuOrOwn || StartsWithOwner(first, end, true);
                    }

                    return menuOrOwn || StartsWithOwner(first, end, false) ||
                           (string.Equals(call.Receiver, SelfName, StringComparison.Ordinal) &&
                            _context.Kept.Contains(call.Method));
                default:
                    return false;
            }
        }

        /// <summary>Whether tokens[first..end) start with <c>GetPlayer ( )</c>, <c>Level</c> or <c>GetOpener ( )</c>, then a dot when asked.</summary>
        private bool StartsWithOwner(int first, int end, bool withDot)
        {
            if (first >= end)
            {
                return false;
            }

            int next;
            if (IsWord(first, "GetPlayer") || IsWord(first, "GetOpener"))
            {
                if (first + 2 >= end || !_tokens[first + 1].Is("(") || !_tokens[first + 2].Is(")"))
                {
                    return false;
                }

                next = first + 3;
            }
            else if (IsWord(first, "Level"))
            {
                next = first + 1;
            }
            else
            {
                return false;
            }

            return !withDot || (next < end && _tokens[next].Is("."));
        }

        private bool IsWord(int token, string word)
        {
            return _tokens[token].Kind == ShadowkeySimkinTokenKind.Identifier &&
                   string.Equals(_tokens[token].Text, word, StringComparison.Ordinal);
        }

        /// <summary>Whether <paramref name="block" /> is <paramref name="ancestor" /> or lies inside it.</summary>
        private bool IsWithin(int block, int ancestor)
        {
            for (var id = block; id >= 0; id = _blocks[id].ParentId)
            {
                if (id == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a ClearMenu call statement stood earlier in the block or an enclosing one.</summary>
        private bool Cleared(int block)
        {
            for (var id = block; id >= 0; id = _blocks[id].ParentId)
            {
                if (_clearedIn[id])
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     The heads of the blocks from <paramref name="block" /> up to <paramref name="stop" /> (exclusive; -1: all
        ///     the way), outermost first; the body, a switch and a plain block give none.
        /// </summary>
        private List<ShadowkeyMenuHead> Within(int block, int stop)
        {
            var chain = new List<int>();
            for (var id = block; id >= 0 && id != stop; id = _blocks[id].ParentId)
            {
                chain.Add(id);
            }

            var heads = new List<ShadowkeyMenuHead>(chain.Count);
            for (var i = chain.Count - 1; i >= 0; i--)
            {
                if (HeadOf(chain[i]) is { } head)
                {
                    heads.Add(head);
                }
            }

            return heads;
        }

        private ShadowkeyMenuHead? HeadOf(int id)
        {
            if (_headRead[id])
            {
                return _heads[id];
            }

            _headRead[id] = true;
            var block = _blocks[id];
            if (block.KeywordToken < 0 || block.KeywordToken >= _tokens.Count)
            {
                return null;
            }

            var line = _context.LineOf(_tokens[block.KeywordToken].Offset);
            ShadowkeyMenuHead? head = block.Kind switch
            {
                ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.While or ShadowkeySimkinBlockKind.For
                    or ShadowkeySimkinBlockKind.Foreach => new ShadowkeyMenuHead(block.Id, block.Kind,
                        HeadSource(block), line, null, null),
                ShadowkeySimkinBlockKind.Else => new ShadowkeyMenuHead(block.Id, block.Kind, null, line,
                    block.ElseOf is { } ifId ? HeadSource(_blocks[ifId]) : null, null),
                ShadowkeySimkinBlockKind.Case => new ShadowkeyMenuHead(block.Id, block.Kind, HeadSource(block), line,
                    null, block.CaseOf is { } switchId ? HeadSource(_blocks[switchId]) : null),
                _ => null
            };
            _heads[id] = head is null ? null : head with { Reading = _conditions.Read(block) };
            return _heads[id];
        }

        private string HeadSource(ShadowkeySimkinBlock block)
        {
            return block.HeadStart < 0 ? string.Empty : _context.OneLine(block.HeadStart, block.HeadLength);
        }

        private int? BlockingReturnLine(ShadowkeySimkinStatement statement)
        {
            foreach (var candidate in _returns)
            {
                if (candidate.Ordinal >= statement.Ordinal)
                {
                    break;
                }

                if (IsWithin(statement.BlockId, candidate.BlockId))
                {
                    return _context.LineOf(candidate.SourceStart);
                }
            }

            return null;
        }

        /// <summary>
        ///     The line of the first return, in source order, that the statement follows: held by a block strictly inside
        ///     <paramref name="stop" /> that closed before the statement, and with no if on the return's path whose else
        ///     holds or encloses the statement (an item in such an else cannot follow that return); null when there is none.
        /// </summary>
        private int? AfterReturnLine(ShadowkeySimkinStatement statement, int stop)
        {
            foreach (var candidate in _returns)
            {
                if (candidate.Ordinal >= statement.Ordinal)
                {
                    break;
                }

                var inside = false;
                var closedBefore = false;
                var inElse = false;
                for (var id = candidate.BlockId; id >= 0; id = _blocks[id].ParentId)
                {
                    if (id == stop)
                    {
                        inside = true;
                        break;
                    }

                    var block = _blocks[id];
                    if (block.CloseToken < statement.FirstToken)
                    {
                        closedBefore = true;
                    }

                    if (block.Kind == ShadowkeySimkinBlockKind.If && _elseFor[id] >= 0 &&
                        IsWithin(statement.BlockId, _elseFor[id]))
                    {
                        inElse = true;
                    }
                }

                if (inside && closedBefore && !inElse)
                {
                    return _context.LineOf(candidate.SourceStart);
                }
            }

            return null;
        }
    }
}
