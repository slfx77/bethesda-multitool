using EsmSchemaGen.Ir;
using EsmSchemaGen.Pascal;

namespace EsmSchemaGen;

/// <summary>
///     Walks a whole <c>wbDefinitions*.pas</c> file, lowering its top-level statements into IR. Two
///     statement shapes matter (everything else — interface decls, function bodies, control flow — is
///     skipped): a builder-symbol assignment <c>wbName := wbExpr;</c> (recorded in the
///     <see cref="IrBuilder" /> symbol table so later references resolve) and a record declaration
///     <c>wbRecord(...);</c>. Only paren-depth-0 statements are considered, so procedural content nested
///     inside a record's modifier callbacks (e.g. <c>.SetAfterLoad(function … begin … end)</c>) is
///     consumed by the record sub-parse and never mistaken for a top-level statement.
///     <para>
///         For the Starfield definitions (<see cref="IrBuilder.Game" /> <c>SF1</c>; SF-SCHEMA rule P11 keeps every other
///         game on the walk above, byte for byte) the walk reads the extended dialect and also: the signature-array and
///         <c>csX</c> string constants (P3, P10); function templates, top-level and inline (<c>var X [: T] :=
///         function ...</c>, a line break allowed after <c>:=</c>), whose bodies it does not rescan (P4); procedure
///         templates, top-level and inline (<c>var ReferenceRecord := procedure ...</c>), and their call statements,
///         which instantiate their records (P5); <c>wbRefRecord(</c> like <c>wbRecord(</c> (P5); and a symbol
///         assignment whose name follows <c>var</c> even without the <c>wb</c> prefix, or whose declared type is an
///         <c>Iwb...Def</c> interface.
///     </para>
/// </summary>
public sealed class DefinitionsFileParser
{
    /// <summary>The IR builder, carrying the accumulated symbol table and unknown-builder tally.</summary>
    public IrBuilder Builder { get; } = new();

    /// <summary>Records lowered from this file, in declaration order.</summary>
    public List<RecordDef> Records { get; } = [];

    /// <summary>Top-level <c>wbRecord</c> statements that failed to parse (should trend to zero).</summary>
    public int ParseFailures { get; private set; }

    /// <summary>
    ///     Build a parser for a per-game definitions file, first loading the sibling
    ///     <c>wbDefinitionsCommon.pas</c> (when present) so the game file's references to shared symbols
    ///     resolve. Calling <see cref="ParseFile" /> repeatedly accumulates into one symbol table.
    /// </summary>
    public static DefinitionsFileParser LoadWithCommon(string definitionsPath)
    {
        var parser = new DefinitionsFileParser();
        var dir = Path.GetDirectoryName(Path.GetFullPath(definitionsPath));
        var fileName = Path.GetFileName(definitionsPath);

        // Some engine structs changed shape at Fallout 4 (e.g. LEVELED_OBJECT's tail), which the xEdit source
        // encodes as IsFO4Plus(...). The definitions filename carries the game (wbDefinitionsFO4.pas /
        // wbDefinitionsFO76.pas), so derive the FO4+ bit once here and let CommonHelpers pick the right variant.
        var suffix = Path.GetFileNameWithoutExtension(fileName)
            .Replace("wbDefinitions", "", StringComparison.OrdinalIgnoreCase);
        var isStarfield = suffix.Equals("SF1", StringComparison.OrdinalIgnoreCase);

        // The game is known before Common is parsed, so Common's templates and conditionals see it (P6). xEdit's
        // IsFO4Plus includes Starfield (wbDefinitionsCommon.pas:4904-4909; C15); the other games keep HEAD's value.
        parser.Builder.Game = isStarfield ? "SF1" : suffix;
        parser.Builder.IsFo4Plus = suffix is "FO4" or "FO76" || isStarfield;
        if (dir is not null && !fileName.Equals("wbDefinitionsCommon.pas", StringComparison.OrdinalIgnoreCase))
        {
            var common = Path.Combine(dir, "wbDefinitionsCommon.pas");
            if (File.Exists(common))
            {
                parser.Builder.ParsingGameFile = false;
                parser.ParseFile(File.ReadAllText(common));
            }
        }

        parser.Builder.ParsingGameFile = true;
        parser.ParseFile(File.ReadAllText(definitionsPath));
        return parser;
    }

    public void ParseFile(string source)
    {
        if (Builder.IsStarfield)
        {
            ParseStarfieldFile(source);
            return;
        }

        var tokens = PascalLexer.Tokenize(source);
        var pos = 0;
        var depth = 0;

        while (tokens[pos].Kind != TokenKind.Eof)
        {
            var token = tokens[pos];

            switch (token.Kind)
            {
                case TokenKind.LParen:
                case TokenKind.LBracket:
                    depth++;
                    pos++;
                    continue;
                case TokenKind.RParen:
                case TokenKind.RBracket:
                    if (depth > 0)
                    {
                        depth--;
                    }

                    pos++;
                    continue;
            }

            if (depth == 0 && token.Kind == TokenKind.Ident)
            {
                if (token.Text == "wbRecord" && tokens[pos + 1].Kind == TokenKind.LParen)
                {
                    var p = pos;
                    try
                    {
                        if (WbExprParser.ParseValue(tokens, ref p) is WbCall { Name: "wbRecord" } call)
                        {
                            Records.Add(Builder.BuildRecord(call));
                        }

                        pos = p;
                        continue;
                    }
                    catch (FormatException)
                    {
                        ParseFailures++;
                    }
                }
                else if (token.Text.StartsWith("wb", StringComparison.Ordinal) &&
                         tokens[pos + 1].Kind == TokenKind.Assign)
                {
                    var p = pos + 2; // skip the identifier and ':='
                    try
                    {
                        var rhs = WbExprParser.ParseValue(tokens, ref p);
                        Builder.DefineSymbol(token.Text, rhs);
                        pos = p;
                        continue;
                    }
                    catch (FormatException)
                    {
                        // Not a builder assignment we can model (e.g. an expression RHS) — leave it.
                    }
                }
            }

            pos++;
        }
    }

    /// <summary>The Starfield walk (extended dialect; forms P3, P4, P5, P10). See the type remarks.</summary>
    private void ParseStarfieldFile(string source)
    {
        var tokens = PascalLexer.Tokenize(source, extended: true);
        var templates = Builder.Templates;
        var pos = 0;
        var depth = 0;

        while (tokens[pos].Kind != TokenKind.Eof)
        {
            var token = tokens[pos];

            switch (token.Kind)
            {
                case TokenKind.LParen:
                case TokenKind.LBracket:
                    depth++;
                    pos++;
                    continue;
                case TokenKind.RParen:
                case TokenKind.RBracket:
                    if (depth > 0)
                    {
                        depth--;
                    }

                    pos++;
                    continue;
            }

            if (depth == 0 && token.Kind == TokenKind.Ident)
            {
                if (TryReadConstant(tokens, ref pos))
                {
                    continue;
                }

                // A top-level routine with parameters or a result type: a template, a callback or a declaration.
                // A parameterless procedure (DefineSF1, DefineCommon) is walked into, as before.
                if ((IsWord(token, "function") || IsWord(token, "procedure")) &&
                    tokens[pos + 1].Kind == TokenKind.Ident &&
                    tokens[pos + 2].Kind is TokenKind.LParen or TokenKind.Colon &&
                    templates.TryReadRoutine(tokens, pos, null, Builder.ParsingGameFile, out var afterRoutine))
                {
                    pos = afterRoutine;
                    continue;
                }

                if (TryReadInlineRoutine(tokens, ref pos))
                {
                    continue;
                }

                if (templates.HasProcedure(token.Text) && tokens[pos + 1].Kind == TokenKind.LParen)
                {
                    var p = pos;
                    try
                    {
                        if (WbExprParser.ParseValue(tokens, ref p, extended: true) is WbCall call)
                        {
                            foreach (var record in templates.InstantiateProcedure(call.Name, call.Args))
                            {
                                Records.Add(Builder.BuildRecord(record));
                            }

                            pos = p;
                            continue;
                        }
                    }
                    catch (FormatException)
                    {
                        ParseFailures++;
                    }
                }

                if (token.Text is "wbRecord" or "wbRefRecord" && tokens[pos + 1].Kind == TokenKind.LParen)
                {
                    var p = pos;
                    try
                    {
                        if (WbExprParser.ParseValue(tokens, ref p, extended: true) is WbCall
                            {
                                Name: "wbRecord" or "wbRefRecord"
                            } call)
                        {
                            Records.Add(Builder.BuildRecord(call));
                        }

                        pos = p;
                        continue;
                    }
                    catch (FormatException)
                    {
                        ParseFailures++;
                    }
                }
                else if (TryDefineSymbol(tokens, ref pos))
                {
                    continue;
                }
            }

            pos++;
        }
    }

    /// <summary>
    ///     P3 and P10: <c>name : TwbSignatures = [ ... ];</c> and <c>csName = 'text';</c> at the top level.
    /// </summary>
    private bool TryReadConstant(List<Token> tokens, ref int pos)
    {
        var name = tokens[pos].Text;
        if (tokens[pos + 1].Kind == TokenKind.Colon &&
            tokens[pos + 2].Kind == TokenKind.Ident &&
            tokens[pos + 2].Text.Equals("TwbSignatures", StringComparison.OrdinalIgnoreCase) &&
            tokens[pos + 3].Kind == TokenKind.Equal &&
            tokens[pos + 4].Kind == TokenKind.LBracket)
        {
            var p = pos + 4;
            try
            {
                if (WbExprParser.ParseValue(tokens, ref p, extended: true) is WbList list)
                {
                    Builder.Constants.AddSignatureArray(name, list.Items);
                    pos = tokens[p].Kind == TokenKind.Semicolon ? p + 1 : p;
                    return true;
                }
            }
            catch (FormatException)
            {
                return false;
            }
        }

        if (name.StartsWith("cs", StringComparison.Ordinal) &&
            tokens[pos + 1].Kind == TokenKind.Equal &&
            tokens[pos + 2].Kind == TokenKind.Str &&
            tokens[pos + 3].Kind == TokenKind.Semicolon)
        {
            Builder.Constants.AddString(name, tokens[pos + 2].Text);
            pos += 4;
            return true;
        }

        return false;
    }

    /// <summary>P4 and P5: <c>[var] Name [: Type] := function|procedure(...) ... end;</c>.</summary>
    private bool TryReadInlineRoutine(List<Token> tokens, ref int pos)
    {
        var i = pos + 1;
        if (tokens[i].Kind == TokenKind.Colon)
        {
            while (tokens[i].Kind is not (TokenKind.Assign or TokenKind.Semicolon or TokenKind.Eof))
            {
                i++;
            }
        }

        if (tokens[i].Kind != TokenKind.Assign ||
            !(IsWord(tokens[i + 1], "function") || IsWord(tokens[i + 1], "procedure")) ||
            !Builder.Templates.TryReadRoutine(tokens, i + 1, tokens[pos].Text, Builder.ParsingGameFile,
                out var next))
        {
            return false;
        }

        pos = next;
        return true;
    }

    /// <summary>
    ///     A symbol assignment: <c>wbName := expr;</c> (HEAD's form), <c>var Name := expr;</c>, or
    ///     <c>var Name : IwbXxxDef := expr;</c>. A value that is not a member (a number, a string, a boolean, nil) is
    ///     not a symbol.
    /// </summary>
    private bool TryDefineSymbol(List<Token> tokens, ref int pos)
    {
        var name = tokens[pos].Text;
        var isVar = pos > 0 && IsWord(tokens[pos - 1], "var");
        var i = pos + 1;
        if (tokens[i].Kind == TokenKind.Colon)
        {
            var type = tokens[i + 1].Kind == TokenKind.Ident ? tokens[i + 1].Text : null;
            if (!PascalTemplateTable.IsTemplateResultType(type))
            {
                return false;
            }

            while (tokens[i].Kind is not (TokenKind.Assign or TokenKind.Semicolon or TokenKind.Eof))
            {
                i++;
            }
        }

        if (tokens[i].Kind != TokenKind.Assign || !(name.StartsWith("wb", StringComparison.Ordinal) || isVar))
        {
            return false;
        }

        var p = i + 1;
        try
        {
            var rhs = WbExprParser.ParseValue(tokens, ref p, extended: true);
            if (rhs is not (WbNum or WbStr or WbBool or WbNil or WbCallback))
            {
                Builder.DefineSymbol(name, rhs);
            }

            pos = p;
            return true;
        }
        catch (FormatException)
        {
            // Not a builder assignment we can model (an expression outside the builder grammar): leave it.
            return false;
        }
    }

    private static bool IsWord(Token token, string word)
    {
        return token.Kind == TokenKind.Ident && token.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    }
}
