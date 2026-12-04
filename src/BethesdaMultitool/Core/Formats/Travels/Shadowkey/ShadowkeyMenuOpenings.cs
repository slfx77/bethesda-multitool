namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>A call whose first argument names a script (<see cref="ShadowkeyMenuOpenings" />).</summary>
internal enum ShadowkeyMenuNamingMethod
{
    /// <summary><c>OpenMenu</c>: the opening call.</summary>
    OpenMenu,

    /// <summary><c>CreateMenu</c>.</summary>
    CreateMenu,

    /// <summary><c>SetPrevMenu</c>.</summary>
    SetPrevMenu
}

/// <summary>
///     One call that names a script. Its line counts CR LF, LF and a lone CR each as one line end
///     (<see cref="ShadowkeySimkinLines" />). The scripts are Latin-1 text, one byte one character; the install's binary
///     files are LITTLE-endian (the N-Gage's ARM), which nothing here reads.
/// </summary>
/// <param name="Caller">The key of the script that holds the call.</param>
/// <param name="Member">The kept method that holds it; null in tokens the reader skipped.</param>
/// <param name="Line">The line of the call's name.</param>
/// <param name="Method">The naming method.</param>
/// <param name="Receiver">The receiver as the reader gives it (<c>GetPlayer()</c>); empty for none and in skipped tokens.</param>
/// <param name="NameAsRead">The string argument as the reader reads it (escapes taken).</param>
/// <param name="Target">The key <see cref="ShadowkeyMenuNames.Resolve" /> finds, or null when no file has it.</param>
/// <param name="Heads">
///     The stored heads of the blocks around the call, outermost first; empty in skipped tokens and in an unstructured
///     member.
/// </param>
/// <param name="InUnstructuredMember">Whether the call's method has no structure (<see cref="ShadowkeySimkinBody.Unstructured" />).</param>
/// <param name="InSkippedTokens">Whether the call lies in a run of tokens the reader skipped.</param>
internal sealed record ShadowkeyMenuNaming(
    string Caller, string? Member, int Line, ShadowkeyMenuNamingMethod Method, string Receiver, string NameAsRead,
    string? Target, IReadOnlyList<ShadowkeyMenuHead> Heads, bool InUnstructuredMember, bool InSkippedTokens)
{
    public string? RawName { get; init; }
    public string? DecodedName { get; init; }
    public string? Requested => DecodedName == null ? null : ShadowkeyMenuNames.RequestedPath(DecodedName);
    public bool FirstDeclaration { get; init; }
    public bool CompleteCall { get; init; }
}

/// <summary>
///     Every call of the given scripts that names a script, by BMT's source-reference rule: from each
///     kept method's Calls, every call named exactly OpenMenu, CreateMenu or SetPrevMenu, with any receiver, in a head or
///     not, closed or not, in an unstructured method too, whose first argument is one string; and from the kept tokens of
///     each run the reader skipped, every sequence of the identifier OpenMenu, <c>(</c>, one string token and <c>)</c>
///     (retail holds one: delfhide\blanden_grizzle.s line 44, measured 2026-11-17). Each name resolves by
///     <see cref="ShadowkeyMenuNames.Resolve" />; a name that resolves to no key is kept with a null target. The scripts
///     are Latin-1 text, one byte one character; the install's binary files are LITTLE-endian (the N-Gage's ARM), which
///     nothing here reads. See docs/formats/reference/shadowkey.md.
/// </summary>
internal static class ShadowkeyMenuOpenings
{
    private const string OpenMenuName = "OpenMenu";
    private const string CreateMenuName = "CreateMenu";
    private const string SetPrevMenuName = "SetPrevMenu";

    /// <summary>The naming calls of <paramref name="scripts" />: per script in order, its kept calls in method and call order, then its skipped ones.</summary>
    /// <param name="scripts">The parsed scripts, each with its bodies.</param>
    /// <param name="keys">The keys of the install's script index.</param>
    /// <param name="cancellationToken">Checked before each script.</param>
    /// <returns>The namings.</returns>
    public static List<ShadowkeyMenuNaming> Find(IReadOnlyList<ShadowkeyParsedScript> scripts,
        IReadOnlySet<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(keys);
        var namings = new List<ShadowkeyMenuNaming>();
        foreach (var script in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddKept(namings, script, keys);
            AddSkipped(namings, script, keys);
        }

        return namings;
    }

    /// <summary>The method's name as the scripts write it.</summary>
    /// <param name="method">The naming method.</param>
    /// <returns><c>OpenMenu</c>, <c>CreateMenu</c> or <c>SetPrevMenu</c>.</returns>
    public static string NameOf(ShadowkeyMenuNamingMethod method)
    {
        return method switch
        {
            ShadowkeyMenuNamingMethod.OpenMenu => OpenMenuName,
            ShadowkeyMenuNamingMethod.CreateMenu => CreateMenuName,
            _ => SetPrevMenuName
        };
    }

    /// <summary>
    ///     The line of a call's name: its name token's offset when the parse kept the tokens, else the reader's line
    ///     (LF only).
    /// </summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="method">One of its kept methods.</param>
    /// <param name="call">The call's index in the method's Calls.</param>
    /// <returns>The line, 1 or more.</returns>
    public static int LineOfCall(ShadowkeyParsedScript script, ShadowkeySimkinMethod method, int call)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentOutOfRangeException.ThrowIfNegative(call);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(call, method.Calls.Count);
        var names = method.CallNameTokens;
        if (call < names.Count && names[call] >= 0 && names[call] < method.BodyTokens.Count)
        {
            return ShadowkeySimkinLines.LineOf(script.LineStarts, method.BodyTokens[names[call]].Offset);
        }

        return method.Calls[call].Line;
    }

    private static void AddKept(List<ShadowkeyMenuNaming> namings, ShadowkeyParsedScript script,
        IReadOnlySet<string> keys)
    {
        var methods = script.Script.Methods;
        Dictionary<string, ShadowkeySimkinMember>? first = null;
        for (var m = 0; m < methods.Count; m++)
        {
            var method = methods[m];
            var body = m < script.Bodies.Count ? script.Bodies[m] : null;
            var unstructured = body?.Unstructured is not null;
            for (var c = 0; c < method.Calls.Count; c++)
            {
                var call = method.Calls[c];
                if (MethodOf(call.Method) is not { } kind || call.Arguments.Count == 0 ||
                    call.Arguments[0].Kind != ShadowkeySimkinArgumentKind.String)
                {
                    continue;
                }

                if (first == null)
                {
                    first = new Dictionary<string, ShadowkeySimkinMember>(StringComparer.Ordinal);
                    foreach (var child in script.Script.Members)
                    {
                        first.TryAdd(child.Name, child);
                    }
                }

                var name = call.Arguments[0].Text;
                var raw = StoredToken(script, method, c);
                namings.Add(new ShadowkeyMenuNaming(script.Key, method.Name, LineOfCall(script, method, c), kind,
                    call.Receiver, name, ShadowkeyMenuNames.Resolve(name, keys), HeadsAround(script, method, body, c),
                    unstructured, false)
                {
                    RawName = raw,
                    CompleteCall = body != null && c < body.CallPlaces.Count && body.CallPlaces[c].IsClosed,
                    DecodedName = raw == null ? null : ShadowkeyMenuNames.DecodeStoredName(raw),
                    FirstDeclaration = first.TryGetValue(method.Name, out var member) &&
                                       member.Kind == ShadowkeySimkinMemberKind.Method && member.SourceStart == method.SourceStart
                });
            }
        }
    }

    private static string? StoredToken(ShadowkeyParsedScript script, ShadowkeySimkinMethod method, int ordinal)
    {
        if (ordinal >= method.CallNameTokens.Count)
        {
            return null;
        }

        var name = method.CallNameTokens[ordinal];
        var tokens = method.BodyTokens;
        if (name < 0 || name + 2 >= tokens.Count || !tokens[name + 1].Is("(") ||
            tokens[name + 2].Kind != ShadowkeySimkinTokenKind.String)
        {
            return null;
        }

        var literal = tokens[name + 2];
        return script.Text.Substring(literal.Offset, literal.Length);
    }

    private static void AddSkipped(List<ShadowkeyMenuNaming> namings, ShadowkeyParsedScript script,
        IReadOnlySet<string> keys)
    {
        foreach (var run in script.Script.SkippedRuns)
        {
            var tokens = run.Tokens;
            for (var i = 0; i + 3 < tokens.Count; i++)
            {
                if (tokens[i].Kind != ShadowkeySimkinTokenKind.Identifier ||
                    !string.Equals(tokens[i].Text, OpenMenuName, StringComparison.Ordinal) || !tokens[i + 1].Is("(") ||
                    tokens[i + 2].Kind != ShadowkeySimkinTokenKind.String || !tokens[i + 3].Is(")"))
                {
                    continue;
                }

                var name = tokens[i + 2].Text;
                namings.Add(new ShadowkeyMenuNaming(script.Key, null,
                    ShadowkeySimkinLines.LineOf(script.LineStarts, tokens[i].Offset), ShadowkeyMenuNamingMethod.OpenMenu,
                    string.Empty, name, ShadowkeyMenuNames.Resolve(name, keys), [], false, true));
            }
        }
    }

    private static ShadowkeyMenuNamingMethod? MethodOf(string name)
    {
        return name switch
        {
            OpenMenuName => ShadowkeyMenuNamingMethod.OpenMenu,
            CreateMenuName => ShadowkeyMenuNamingMethod.CreateMenu,
            SetPrevMenuName => ShadowkeyMenuNamingMethod.SetPrevMenu,
            _ => null
        };
    }

    /// <summary>
    ///     The heads around one call, outermost first, as the menu reader states a block's head: a call in a statement
    ///     starts at the statement's block, a call in a head at the parent of the block that head opens (the head itself
    ///     is the call's place, not around it); the body, a switch and a plain block give none, and an unstructured method
    ///     or a missing body gives none at all.
    /// </summary>
    private static List<ShadowkeyMenuHead> HeadsAround(ShadowkeyParsedScript script, ShadowkeySimkinMethod method,
        ShadowkeySimkinBody? body, int call)
    {
        var heads = new List<ShadowkeyMenuHead>();
        if (body is null || body.Unstructured is not null || call >= body.CallPlaces.Count)
        {
            return heads;
        }

        var place = body.CallPlaces[call];
        var blocks = body.Blocks;
        int start;
        if (place.StatementOrdinal is { } statement && statement >= 0 && statement < body.Statements.Count)
        {
            start = body.Statements[statement].BlockId;
        }
        else if (place.HeadBlockId is { } headBlock && headBlock >= 0 && headBlock < blocks.Count)
        {
            start = blocks[headBlock].ParentId;
        }
        else
        {
            return heads;
        }

        var chain = new List<int>();
        for (var id = start; id >= 0 && id < blocks.Count && chain.Count < blocks.Count; id = blocks[id].ParentId)
        {
            chain.Add(id);
        }

        for (var i = chain.Count - 1; i >= 0; i--)
        {
            if (HeadOf(script, method.BodyTokens, blocks, blocks[chain[i]]) is { } head)
            {
                heads.Add(head);
            }
        }

        return heads;
    }

    /// <summary>A block's head with its keyword's line (if, while, for, foreach; an else with its if's head; a case with its switch's), or null.</summary>
    private static ShadowkeyMenuHead? HeadOf(ShadowkeyParsedScript script, IReadOnlyList<ShadowkeySimkinToken> tokens,
        IReadOnlyList<ShadowkeySimkinBlock> blocks, ShadowkeySimkinBlock block)
    {
        if (block.KeywordToken < 0 || block.KeywordToken >= tokens.Count)
        {
            return null;
        }

        var line = ShadowkeySimkinLines.LineOf(script.LineStarts, tokens[block.KeywordToken].Offset);
        return block.Kind switch
        {
            ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.While or ShadowkeySimkinBlockKind.For
                or ShadowkeySimkinBlockKind.Foreach => new ShadowkeyMenuHead(block.Id, block.Kind,
                    HeadSource(script, block), line, null, null),
            ShadowkeySimkinBlockKind.Else => new ShadowkeyMenuHead(block.Id, block.Kind, null, line,
                block.ElseOf is { } ifId && ifId >= 0 && ifId < blocks.Count ? HeadSource(script, blocks[ifId]) : null,
                null),
            ShadowkeySimkinBlockKind.Case => new ShadowkeyMenuHead(block.Id, block.Kind, HeadSource(script, block), line,
                null,
                block.CaseOf is { } switchId && switchId >= 0 && switchId < blocks.Count
                    ? HeadSource(script, blocks[switchId])
                    : null),
            _ => null
        };
    }

    private static string HeadSource(ShadowkeyParsedScript script, ShadowkeySimkinBlock block)
    {
        return block.HeadStart < 0
            ? string.Empty
            : ShadowkeySimkinLines.OneLine(script.Text, block.HeadStart, block.HeadLength);
    }
}
