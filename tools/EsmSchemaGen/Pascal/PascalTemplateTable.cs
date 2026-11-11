namespace EsmSchemaGen.Pascal;

/// <summary>
///     The Pascal routines of an xEdit definitions file that build record members procedurally, kept so a call site
///     can be expanded the way Delphi would evaluate it (SF-SCHEMA forms P4 and P5; Starfield only).
///     <list type="bullet">
///         <item>
///             A FUNCTION TEMPLATE is a function whose declared result type is an <c>Iwb...Def</c> interface
///             (<c>IwbValueDef</c>, <c>IwbRecordMemberDef</c>, <c>IwbIntegerDef</c> and the like), declared at the top
///             level (<c>function Name(params): Type; [overload;] begin ... end;</c>) or inline
///             (<c>var Name [: Type] := function(params): Type begin ... end;</c>, a line break allowed after
///             <c>:=</c>). Callbacks and deciders (any other result type: <c>Integer</c>, <c>TwbLinksToCallback</c>,
///             <c>string</c>) are consumed but never expanded, so a union keeps its decider's name.
///         </item>
///         <item>
///             A PROCEDURE TEMPLATE is a procedure with parameters whose body holds <c>wbRecord(</c> or
///             <c>wbRefRecord(</c> statements, top level or inline (<c>var ReferenceRecord := procedure(...) begin
///             wbRefRecord(aSignature, aName, ...); end;</c>, SF1.pas:7935-7940); each call statement
///             <c>ReferenceRecord(PGRE, 'Placed Projectile');</c> instantiates its records (SF1.pas:7998-8005).
///         </item>
///     </list>
///     A function body is kept as a small statement list: assignments to <c>Result</c>, to the function's own name and
///     to locals, <c>Result.Modifier(...)</c> statements, <c>begin ... end</c> blocks and <c>if ... then ... else</c>.
///     Expansion binds the call's arguments (defaults filled, a missing argument without a default is <c>nil</c>) and
///     runs the statements in order: an assignment substitutes the current bindings into its expression, so a later
///     <c>Result := ...</c> or <c>Result.SetX(...)</c> replaces or extends the earlier value, and an <c>if</c> takes its
///     branch by <see cref="PascalConditionEvaluator" />; an undecidable condition takes the THEN branch (stated
///     approximation). Any other statement is skipped. Overloads resolve by argument count, then by whether the first
///     argument is a signature identifier (four upper-case characters) or not, against whether the first parameter is
///     a <c>TwbSignature</c>.
/// </summary>
public sealed class PascalTemplateTable
{
    private readonly Dictionary<string, List<FunctionTemplate>> _commonFunctions =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<FunctionTemplate>> _gameFunctions =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, ProcedureTemplate> _procedures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Number of function templates read from the game file.</summary>
    public int GameFunctionCount => _gameFunctions.Values.Sum(list => list.Count);

    /// <summary>Number of function templates read from wbDefinitionsCommon.pas.</summary>
    public int CommonFunctionCount => _commonFunctions.Values.Sum(list => list.Count);

    /// <summary>Number of procedure templates.</summary>
    public int ProcedureCount => _procedures.Count;

    /// <summary>Whether <paramref name="type" /> names an <c>Iwb...Def</c> interface (a member-building result).</summary>
    public static bool IsTemplateResultType(string? type)
    {
        return type is { Length: > 6 } &&
               type.StartsWith("Iwb", StringComparison.OrdinalIgnoreCase) &&
               type.EndsWith("Def", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a function template of that name exists in the game file (or in Common).</summary>
    public bool HasFunction(string name, bool fromGameFile)
    {
        return (fromGameFile ? _gameFunctions : _commonFunctions).ContainsKey(name);
    }

    /// <summary>Whether a procedure template of that name exists.</summary>
    public bool HasProcedure(string name)
    {
        return _procedures.ContainsKey(name);
    }

    /// <summary>
    ///     Reads the routine whose <c>function</c> or <c>procedure</c> keyword is at <paramref name="keywordIndex" />.
    ///     <paramref name="inlineName" /> is null for a top-level routine (its name follows the keyword) and the
    ///     variable's name for an inline one. Registers a template when the routine is one, and returns the index after
    ///     the routine in <paramref name="next" /> (after the header alone for a body-less declaration). Returns false
    ///     when the tokens are not a routine this reader understands (the caller then moves on token by token).
    /// </summary>
    public bool TryReadRoutine(List<Token> tokens, int keywordIndex, string? inlineName, bool fromGameFile,
        out int next)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        next = keywordIndex + 1;
        var isFunction = tokens[keywordIndex].Text.Equals("function", StringComparison.OrdinalIgnoreCase);
        var i = keywordIndex + 1;
        string name;
        if (inlineName is null)
        {
            if (tokens[i].Kind != TokenKind.Ident)
            {
                return false;
            }

            name = tokens[i].Text;
            i++;
        }
        else
        {
            name = inlineName;
        }

        var parameters = new List<Parameter>();
        if (tokens[i].Kind == TokenKind.LParen && !TryReadParameters(tokens, ref i, parameters))
        {
            return false;
        }

        string? resultType = null;
        if (tokens[i].Kind == TokenKind.Colon)
        {
            i++;
            if (tokens[i].Kind != TokenKind.Ident)
            {
                return false;
            }

            resultType = tokens[i].Text;
            i++;
            SkipGenericArguments(tokens, ref i);
        }

        int beginIndex;
        if (inlineName is null)
        {
            if (tokens[i].Kind != TokenKind.Semicolon)
            {
                return false;
            }

            i++;
            var forward = false;
            while (tokens[i].Kind == TokenKind.Ident && IsDirective(tokens[i].Text))
            {
                forward |= tokens[i].Text.Equals("forward", StringComparison.OrdinalIgnoreCase) ||
                           tokens[i].Text.Equals("external", StringComparison.OrdinalIgnoreCase);
                i++;
                if (tokens[i].Kind == TokenKind.Semicolon)
                {
                    i++;
                }
            }

            beginIndex = forward ? -1 : FindBodyBegin(tokens, i);
            if (beginIndex < 0)
            {
                next = i; // a declaration without a body (interface section, forward)
                return true;
            }
        }
        else
        {
            beginIndex = i;
            while (beginIndex < tokens.Count &&
                   !(tokens[beginIndex].Kind == TokenKind.Ident && IsWord(tokens[beginIndex], "begin")))
            {
                if (tokens[beginIndex].Kind is TokenKind.Eof or TokenKind.Semicolon)
                {
                    return false;
                }

                beginIndex++;
            }
        }

        int endIndex;
        try
        {
            endIndex = WbExprParser.FindBlockEnd(tokens, beginIndex);
        }
        catch (FormatException)
        {
            return false;
        }

        next = endIndex + 1;
        if (tokens[next].Kind == TokenKind.Semicolon)
        {
            next++;
        }

        if (isFunction)
        {
            if (IsTemplateResultType(resultType))
            {
                var body = ParseStatements(tokens, beginIndex + 1, endIndex);
                var table = fromGameFile ? _gameFunctions : _commonFunctions;
                if (!table.TryGetValue(name, out var overloads))
                {
                    overloads = [];
                    table[name] = overloads;
                }

                overloads.Add(new FunctionTemplate(name, parameters, body));
            }

            return true;
        }

        var records = CollectRecordCalls(tokens, beginIndex + 1, endIndex);
        if (records.Count > 0 && parameters.Count > 0)
        {
            _procedures[name] = new ProcedureTemplate(name, parameters, records);
        }

        return true;
    }

    /// <summary>
    ///     Expands a call of a function template: the value its body leaves in <c>Result</c>, or null when there is no
    ///     such template, no overload fits or the body assigns no result.
    /// </summary>
    public WbValue? TryExpand(string name, IReadOnlyList<WbValue> args, bool fromGameFile, string? game)
    {
        ArgumentNullException.ThrowIfNull(args);
        var table = fromGameFile ? _gameFunctions : _commonFunctions;
        if (!table.TryGetValue(name, out var overloads) || PickOverload(overloads, args) is not { } template)
        {
            return null;
        }

        var env = Bind(template.Parameters, args);
        WbValue? result = null;
        Execute(template.Body, env, template.Name, game, ref result);
        return result;
    }

    /// <summary>
    ///     The record calls a procedure template's call statement instantiates, its parameters substituted, or an empty
    ///     list when no such procedure exists.
    /// </summary>
    public IReadOnlyList<WbCall> InstantiateProcedure(string name, IReadOnlyList<WbValue> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (!_procedures.TryGetValue(name, out var procedure))
        {
            return [];
        }

        var env = Bind(procedure.Parameters, args);
        return procedure.Records.Select(record => (WbCall)Substitute(record, env)).ToList();
    }

    /// <summary>
    ///     Replaces every identifier bound in <paramref name="env" /> by its value. A zero-argument call of a bound name
    ///     (<c>aValue.Name</c>, <c>Struct.IncludeFlag(...)</c>) becomes the bound value with the modifiers appended.
    /// </summary>
    public static WbValue Substitute(WbValue value, IReadOnlyDictionary<string, WbValue> env)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(env);
        switch (value)
        {
            case WbIdent ident when env.TryGetValue(ident.Name, out var bound):
                return bound;
            case WbCall call:
            {
                var modifiers = call.Modifiers
                    .Select(m => new WbModifier(m.Name, m.Args.Select(a => Substitute(a, env)).ToList()))
                    .ToList();
                if (call.Args.Count == 0 && env.TryGetValue(call.Name, out var boundCall))
                {
                    return AppendModifiers(boundCall, modifiers);
                }

                return new WbCall(call.Name, call.Args.Select(a => Substitute(a, env)).ToList(), modifiers);
            }
            case WbList list:
                return new WbList(list.Items.Select(item => Substitute(item, env)).ToList());
            case WbSetSum sum:
            {
                var left = Substitute(sum.Left, env);
                var right = Substitute(sum.Right, env);
                return left is WbStr a && right is WbStr b ? new WbStr(a.Value + b.Value) : new WbSetSum(left, right);
            }
            case WbCondition condition:
                return new WbCondition(condition.Tokens.Select(token => SubstituteToken(token, env)).ToList());
            default:
                return value;
        }
    }

    private static Token SubstituteToken(Token token, IReadOnlyDictionary<string, WbValue> env)
    {
        if (token.Kind != TokenKind.Ident || !env.TryGetValue(token.Text, out var bound))
        {
            return token;
        }

        return bound switch
        {
            WbBool b => new Token(TokenKind.Ident, b.Value ? "True" : "False"),
            WbNil => new Token(TokenKind.Ident, "nil"),
            WbNum { IsFloat: false } n => new Token(TokenKind.Int, n.IntValue.ToString(
                System.Globalization.CultureInfo.InvariantCulture), n.IntValue),
            WbIdent i => new Token(TokenKind.Ident, i.Name),
            _ => token
        };
    }

    private static WbValue AppendModifiers(WbValue bound, IReadOnlyList<WbModifier> modifiers)
    {
        if (modifiers.Count == 0)
        {
            return bound;
        }

        return bound switch
        {
            WbCall call => call with { Modifiers = call.Modifiers.Concat(modifiers).ToList() },
            WbIdent ident => new WbCall(ident.Name, [], modifiers),
            _ => bound
        };
    }

    private static Dictionary<string, WbValue> Bind(IReadOnlyList<Parameter> parameters, IReadOnlyList<WbValue> args)
    {
        var env = new Dictionary<string, WbValue>(StringComparer.OrdinalIgnoreCase);
        for (var k = 0; k < parameters.Count; k++)
        {
            env[parameters[k].Name] = k < args.Count ? args[k] : parameters[k].Default ?? new WbNil();
        }

        return env;
    }

    private static FunctionTemplate? PickOverload(List<FunctionTemplate> overloads, IReadOnlyList<WbValue> args)
    {
        var fitting = overloads
            .Where(o => o.RequiredCount <= args.Count && args.Count <= o.Parameters.Count)
            .ToList();
        switch (fitting.Count)
        {
            case 0:
                return overloads.Count == 1 ? overloads[0] : null;
            case 1:
                return fitting[0];
        }

        var firstIsSignature = args.Count > 0 && LooksLikeSignature(args[0]);
        return fitting.FirstOrDefault(o => o.Parameters.Count > 0 &&
                                           IsSignatureType(o.Parameters[0].TypeName) == firstIsSignature)
               ?? fitting[0];
    }

    private static bool LooksLikeSignature(WbValue value)
    {
        return value is WbIdent { Name.Length: 4 } ident &&
               ident.Name.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');
    }

    private static bool IsSignatureType(string? type)
    {
        return string.Equals(type, "TwbSignature", StringComparison.OrdinalIgnoreCase);
    }

    private static void Execute(IReadOnlyList<Statement> body, Dictionary<string, WbValue> env, string functionName,
        string? game, ref WbValue? result)
    {
        foreach (var statement in body)
        {
            switch (statement)
            {
                case AssignStatement assign:
                {
                    var value = Substitute(assign.Value, env);
                    if (assign.Target.Equals("Result", StringComparison.OrdinalIgnoreCase) ||
                        assign.Target.Equals(functionName, StringComparison.OrdinalIgnoreCase))
                    {
                        result = value;
                        env["Result"] = value;
                    }
                    else
                    {
                        env[assign.Target] = value;
                    }

                    break;
                }
                case BlockStatement block:
                    Execute(block.Body, env, functionName, game, ref result);
                    break;
                case IfStatement conditional:
                {
                    var bindings = env;
                    var decided = PascalConditionEvaluator.Evaluate(conditional.Condition, game,
                        name => bindings.TryGetValue(name, out var bound) ? bound : null);
                    if (decided is false)
                    {
                        if (conditional.Else is not null)
                        {
                            Execute([conditional.Else], env, functionName, game, ref result);
                        }
                    }
                    else if (conditional.Then is not null)
                    {
                        Execute([conditional.Then], env, functionName, game, ref result);
                    }

                    break;
                }
            }
        }
    }

    // ---- reading ----

    private static bool IsWord(Token token, string word)
    {
        return token.Kind == TokenKind.Ident && token.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDirective(string word)
    {
        return word.Equals("overload", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("inline", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("forward", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("external", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("stdcall", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("register", StringComparison.OrdinalIgnoreCase) ||
               word.Equals("deprecated", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The <c>begin</c> of a top-level routine's body after its header (local <c>var</c>/<c>const</c> sections
    ///     between them are passed over), or -1 when another routine or a unit section starts first (a declaration).
    /// </summary>
    private static int FindBodyBegin(List<Token> tokens, int from)
    {
        for (var i = from; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == TokenKind.Eof)
            {
                return -1;
            }

            if (token.Kind != TokenKind.Ident)
            {
                continue;
            }

            if (IsWord(token, "begin"))
            {
                return i;
            }

            if (IsWord(token, "function") || IsWord(token, "procedure") || IsWord(token, "implementation") ||
                IsWord(token, "initialization") || IsWord(token, "finalization") || IsWord(token, "type"))
            {
                return -1;
            }
        }

        return -1;
    }

    private static void SkipGenericArguments(List<Token> tokens, ref int i)
    {
        if (tokens[i].Kind != TokenKind.Less)
        {
            return;
        }

        var depth = 0;
        for (; i < tokens.Count && tokens[i].Kind != TokenKind.Eof; i++)
        {
            if (tokens[i].Kind == TokenKind.Less)
            {
                depth++;
            }
            else if (tokens[i].Kind == TokenKind.Greater)
            {
                depth--;
                if (depth == 0)
                {
                    i++;
                    return;
                }
            }
        }
    }

    private static bool TryReadParameters(List<Token> tokens, ref int i, List<Parameter> parameters)
    {
        // tokens[i] is '('. Groups are separated by ';' at depth 1: "[const|var|out] a, b: Type [= default]".
        var groups = new List<List<Token>> { new() };
        var depth = 0;
        for (; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == TokenKind.Eof)
            {
                return false;
            }

            if (token.Kind is TokenKind.LParen or TokenKind.LBracket)
            {
                depth++;
                if (depth == 1)
                {
                    continue;
                }
            }
            else if (token.Kind is TokenKind.RParen or TokenKind.RBracket)
            {
                depth--;
                if (depth == 0)
                {
                    i++;
                    break;
                }
            }
            else if (token.Kind == TokenKind.Semicolon && depth == 1)
            {
                groups.Add([]);
                continue;
            }

            groups[^1].Add(token);
        }

        foreach (var group in groups)
        {
            var g = group.Where(t => !(IsWord(t, "const") || IsWord(t, "var") || IsWord(t, "out") ||
                                       IsWord(t, "constref"))).ToList();
            if (g.Count == 0 || g[0].Kind != TokenKind.Ident)
            {
                continue;
            }

            var names = new List<string> { g[0].Text };
            var q = 1;
            while (q + 1 < g.Count && g[q].Kind == TokenKind.Comma && g[q + 1].Kind == TokenKind.Ident)
            {
                names.Add(g[q + 1].Text);
                q += 2;
            }

            string? type = null;
            if (q < g.Count && g[q].Kind == TokenKind.Colon)
            {
                q++;
                var typeTokens = new List<string>();
                while (q < g.Count && g[q].Kind != TokenKind.Equal)
                {
                    typeTokens.Add(g[q].Text);
                    q++;
                }

                type = string.Concat(typeTokens);
            }

            var hasDefault = false;
            WbValue? defaultValue = null;
            if (q < g.Count && g[q].Kind == TokenKind.Equal)
            {
                hasDefault = true;
                var expression = g.Skip(q + 1).ToList();
                expression.Add(new Token(TokenKind.Eof, ""));
                try
                {
                    var p = 0;
                    defaultValue = WbExprParser.ParseValue(expression, ref p, extended: true);
                }
                catch (FormatException)
                {
                    defaultValue = new WbNil();
                }
            }

            foreach (var parameterName in names)
            {
                parameters.Add(new Parameter(parameterName, type, hasDefault, defaultValue));
            }
        }

        return true;
    }

    private static List<WbCall> CollectRecordCalls(List<Token> tokens, int start, int end)
    {
        var records = new List<WbCall>();
        for (var i = start; i < end; i++)
        {
            var token = tokens[i];
            if (token.Kind != TokenKind.Ident || token.Text is not ("wbRecord" or "wbRefRecord") ||
                tokens[i + 1].Kind != TokenKind.LParen)
            {
                continue;
            }

            var p = i;
            try
            {
                if (WbExprParser.ParseValue(tokens, ref p, extended: true) is WbCall call)
                {
                    records.Add(call);
                    i = p - 1;
                }
            }
            catch (FormatException)
            {
                // Not a record statement this reader understands; keep scanning.
            }
        }

        return records;
    }

    private static List<Statement> ParseStatements(List<Token> tokens, int start, int end)
    {
        var statements = new List<Statement>();
        var i = start;
        while (i < end)
        {
            var before = i;
            if (ParseStatement(tokens, ref i, end) is { } statement)
            {
                statements.Add(statement);
            }

            if (i <= before)
            {
                i = before + 1;
            }
        }

        return statements;
    }

    private static Statement? ParseStatement(List<Token> tokens, ref int i, int end)
    {
        if (i >= end)
        {
            return null;
        }

        var token = tokens[i];
        if (token.Kind == TokenKind.Semicolon)
        {
            i++;
            return null;
        }

        if (token.Kind == TokenKind.Ident)
        {
            if (IsWord(token, "begin"))
            {
                int close;
                try
                {
                    close = WbExprParser.FindBlockEnd(tokens, i);
                }
                catch (FormatException)
                {
                    i = end;
                    return null;
                }

                var inner = ParseStatements(tokens, i + 1, Math.Min(close, end));
                i = close + 1;
                return new BlockStatement(inner);
            }

            if (IsWord(token, "if"))
            {
                return ParseIf(tokens, ref i, end);
            }

            if (IsWord(token, "var"))
            {
                i++;
                if (i >= end || tokens[i].Kind != TokenKind.Ident)
                {
                    SkipStatement(tokens, ref i, end);
                    return null;
                }

                var name = tokens[i].Text;
                i++;
                if (i < end && tokens[i].Kind == TokenKind.Colon)
                {
                    while (i < end && tokens[i].Kind is not (TokenKind.Assign or TokenKind.Semicolon))
                    {
                        i++;
                    }
                }

                if (i < end && tokens[i].Kind == TokenKind.Assign)
                {
                    i++;
                    return ParseAssignment(name, tokens, ref i, end);
                }

                SkipStatement(tokens, ref i, end);
                return null;
            }

            if (i + 1 < end && tokens[i + 1].Kind == TokenKind.Assign)
            {
                var target = token.Text;
                i += 2;
                return ParseAssignment(target, tokens, ref i, end);
            }

            if (i + 1 < end && tokens[i + 1].Kind == TokenKind.Dot)
            {
                // Result.SetToStr(...).IncludeFlag(...): extends the bound value with the modifiers.
                var p = i;
                try
                {
                    if (WbExprParser.ParseValue(tokens, ref p, extended: true) is WbCall { Args.Count: 0 } call &&
                        call.Modifiers.Count > 0 && p <= end && EndsStatement(tokens, p, end))
                    {
                        i = p < end && tokens[p].Kind == TokenKind.Semicolon ? p + 1 : p;
                        return new AssignStatement(token.Text, call);
                    }
                }
                catch (FormatException)
                {
                    // fall through to skipping the statement
                }
            }
        }

        SkipStatement(tokens, ref i, end);
        return null;
    }

    private static IfStatement? ParseIf(List<Token> tokens, ref int i, int end)
    {
        i++; // 'if'
        var condition = new List<Token>();
        var depth = 0;
        while (i < end && !(depth == 0 && IsWord(tokens[i], "then")))
        {
            if (tokens[i].Kind is TokenKind.LParen or TokenKind.LBracket)
            {
                depth++;
            }
            else if (tokens[i].Kind is TokenKind.RParen or TokenKind.RBracket)
            {
                depth--;
            }

            condition.Add(tokens[i]);
            i++;
        }

        if (i >= end)
        {
            return null;
        }

        i++; // 'then'
        var then = ParseBranch(tokens, ref i, end);
        Statement? otherwise = null;
        if (i < end && IsWord(tokens[i], "else"))
        {
            i++;
            otherwise = ParseBranch(tokens, ref i, end);
        }

        return new IfStatement(condition, then, otherwise);
    }

    private static Statement? ParseBranch(List<Token> tokens, ref int i, int end)
    {
        // An empty branch ("then ;" or "then else") is legal Pascal.
        if (i < end && (tokens[i].Kind == TokenKind.Semicolon || IsWord(tokens[i], "else")))
        {
            return null;
        }

        return ParseStatement(tokens, ref i, end);
    }

    private static AssignStatement? ParseAssignment(string target, List<Token> tokens, ref int i, int end)
    {
        var start = i;
        var p = i;
        try
        {
            var value = WbExprParser.ParseValue(tokens, ref p, extended: true);
            if (p <= end && EndsStatement(tokens, p, end))
            {
                i = p < end && tokens[p].Kind == TokenKind.Semicolon ? p + 1 : p;
                return new AssignStatement(target, value);
            }
        }
        catch (FormatException)
        {
            // an expression outside the builder grammar (div, mod, comparisons): skipped below
        }

        i = start;
        SkipStatement(tokens, ref i, end);
        return null;
    }

    private static bool EndsStatement(List<Token> tokens, int p, int end)
    {
        return p >= end || tokens[p].Kind == TokenKind.Semicolon || IsWord(tokens[p], "else") ||
               IsWord(tokens[p], "end");
    }

    /// <summary>Moves past one statement: to after its ';', or to an 'else' or 'end' that closes it.</summary>
    private static void SkipStatement(List<Token> tokens, ref int i, int end)
    {
        var depth = 0;
        while (i < end)
        {
            var token = tokens[i];
            if (token.Kind == TokenKind.Eof)
            {
                i = end;
                return;
            }

            if (token.Kind is TokenKind.LParen or TokenKind.LBracket)
            {
                depth++;
            }
            else if (token.Kind is TokenKind.RParen or TokenKind.RBracket)
            {
                depth--;
            }
            else if (depth == 0 && token.Kind == TokenKind.Semicolon)
            {
                i++;
                return;
            }
            else if (depth == 0 && (IsWord(token, "else") || IsWord(token, "end")))
            {
                return;
            }
            else if (token.Kind == TokenKind.Ident && WbExprParser.IsBlockOpen(token.Text))
            {
                try
                {
                    i = WbExprParser.FindBlockEnd(tokens, i) + 1;
                }
                catch (FormatException)
                {
                    i = end;
                }

                continue;
            }
            else if (token.Kind == TokenKind.Ident && (IsWord(token, "function") || IsWord(token, "procedure")))
            {
                try
                {
                    i = WbExprParser.SkipRoutine(tokens, i);
                }
                catch (FormatException)
                {
                    i = end;
                }

                continue;
            }

            i++;
        }
    }

    private sealed record Parameter(string Name, string? TypeName, bool HasDefault, WbValue? Default);

    private sealed record FunctionTemplate(string Name, IReadOnlyList<Parameter> Parameters,
        IReadOnlyList<Statement> Body)
    {
        public int RequiredCount => Parameters.Count(p => !p.HasDefault);
    }

    private sealed record ProcedureTemplate(string Name, IReadOnlyList<Parameter> Parameters,
        IReadOnlyList<WbCall> Records);

    private abstract record Statement;

    private sealed record AssignStatement(string Target, WbValue Value) : Statement;

    private sealed record BlockStatement(IReadOnlyList<Statement> Body) : Statement;

    private sealed record IfStatement(IReadOnlyList<Token> Condition, Statement? Then, Statement? Else) : Statement;
}
