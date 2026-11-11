using EsmSchemaGen.Pascal;

namespace EsmSchemaGen.Ir;

/// <summary>
///     Lowers the generic <see cref="WbValue" /> call AST into the typed schema <see cref="SchemaNode" />
///     IR. Unmapped <c>wb*</c> builders/symbols become <see cref="UnknownMemberDef" /> and are tallied
///     in <see cref="UnknownCalls" /> so coverage is visible rather than silently lost — the generator
///     can then fail (or report) on records that still contain unknown members.
///     <para>
///         The Starfield forms (SF-SCHEMA P3 to P10, see docs/formats/starfield-record-layouts-20261029.md) apply only
///         while <see cref="Game" /> is <c>SF1</c> (rule P11): every lowering that would differ from HEAD's (the member
///         list choice, the count-less array's Count 0, a signed <c>wbUnused</c>, template precedence over
///         <see cref="CommonHelpers" />, the it-type match, the bare builders, game conditionals, string constants,
///         <c>wbLenString</c>, <c>wbGUID</c>, <c>wbMarker</c>, <c>wbSubRecord</c>, <c>wbStructExSK</c>,
///         <c>wbRStructs</c>, <c>wbStructs</c>, <c>wbHalf</c>, <c>wbIsNotFlag</c>, <c>wbFromSize</c>,
///         <c>wbRecursive</c>, <c>aOptionalFromElement</c> and <c>SetCountPath</c>) tests it, so the seven committed
///         games lower exactly as before.
///     </para>
/// </summary>
public sealed class IrBuilder
{
    private const int MaxTemplateDepth = 25;

    /// <summary>The closed it-type list <see cref="MapItType" /> knows (IrBuilder at HEAD, lines 659-671).</summary>
    private static readonly string[] ItTypes =
        ["itU8", "itS8", "itU16", "itS16", "itU24", "itU32", "itS32", "itU64", "itS64"];

    /// <summary>xEdit game conditionals whose FIRST argument is Starfield's (wbDefinitionsCommon.pas IsSF1 and kin).</summary>
    private static readonly HashSet<string> StarfieldFirstArm = new(StringComparer.OrdinalIgnoreCase)
    {
        "IsSF1", "IsFO4Plus", "IsFO76SF1"
    };

    /// <summary>xEdit game conditionals whose SECOND argument is Starfield's (their first arm is another game's).</summary>
    private static readonly HashSet<string> StarfieldSecondArm = new(StringComparer.OrdinalIgnoreCase)
    {
        "IsTES3", "IsTES4", "IsTES4R", "IsTES4FO3", "IsFO3", "IsFNV", "IsTES5", "IsSSE", "IsFO76", "IsCS", "IsOBME",
        "IsVR", "IsVRESL"
    };

    /// <summary>P9: builders that may be named bare (no parentheses) and then take their default arguments.</summary>
    private static readonly HashSet<string> BareBuilders = new(StringComparer.OrdinalIgnoreCase)
    {
        "wbFloat", "wbDouble", "wbHalf", "wbUnknown", "wbByteArray", "wbFormID", "wbString", "wbLString", "wbGUID",
        "wbEmpty"
    };

    /// <summary>Count of each unmapped <c>wb*</c> call/symbol name encountered, for coverage reporting.</summary>
    public Dictionary<string, int> UnknownCalls { get; } = new(StringComparer.Ordinal);

    /// <summary>
    ///     True when emitting a Fallout 4 / 76 (or later) game, so Common helpers whose engine struct changed
    ///     shape at FO4 (e.g. <c>LEVELED_OBJECT</c>) pick the post-FO4 variant. Set per file by
    ///     <see cref="DefinitionsFileParser.LoadWithCommon" /> from the definitions filename.
    /// </summary>
    public bool IsFo4Plus { get; set; }

    /// <summary>
    ///     The game whose definitions are being lowered: the definitions file's suffix (<c>TES5</c>, <c>FO4</c>,
    ///     <c>SF1</c>, ...), set by <see cref="DefinitionsFileParser.LoadWithCommon" /> before
    ///     wbDefinitionsCommon.pas is parsed. Null when no file named the game. Only <c>SF1</c> changes the lowering
    ///     (P11).
    /// </summary>
    public string? Game { get; set; }

    /// <summary>Whether the Starfield forms apply (<see cref="Game" /> is <c>SF1</c>).</summary>
    public bool IsStarfield => string.Equals(Game, "SF1", StringComparison.Ordinal);

    /// <summary>
    ///     True while the game's own definitions file is parsed (false for wbDefinitionsCommon.pas), so a template
    ///     records where it was declared (P4 precedence: the game file's templates outrank <see cref="CommonHelpers" />,
    ///     Common's do not).
    /// </summary>
    public bool ParsingGameFile { get; set; }

    /// <summary>The function and procedure templates read by the Starfield walker (P4, P5).</summary>
    public PascalTemplateTable Templates { get; } = new();

    /// <summary>The signature-array and string constants read by the Starfield walker (P3, P10).</summary>
    public PascalConstTable Constants { get; } = new();

    // Pascal identifiers are case-insensitive, so all symbol/builder name matching is OrdinalIgnoreCase
    // (xEdit's sources mix casings, e.g. wbFormIDCk / wbFormIDCK / wbFormIDck for the same function).
    private readonly Dictionary<string, MemberDef> _symbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EnumDef> _enumSymbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FlagsDef> _flagsSymbols = new(StringComparer.OrdinalIgnoreCase);

    // Bare member-array assignments (wbConditionMembers := [ wbInteger(...), wbUnion(...), ... ]). xEdit passes
    // these by name into wbStructSK(SIG, [sortkeys], 'Name', wbConditionMembers, ...) and wbUnion(..., variants),
    // so they must resolve to a member list, not the single-member symbol table.
    private readonly Dictionary<string, IReadOnlyList<MemberDef>> _memberArraySymbols =
        new(StringComparer.OrdinalIgnoreCase);

    private int _templateDepth;

    /// <summary>Resolved <c>wb* := …</c> builder-symbol assignments (the per-file / Common symbol table).</summary>
    public IReadOnlyDictionary<string, MemberDef> Symbols => _symbols;

    /// <summary>Named enum symbols (<c>wbXEnum := wbEnum([...])</c>), referenced by integer fields.</summary>
    public IReadOnlyDictionary<string, EnumDef> EnumSymbols => _enumSymbols;

    /// <summary>Named flags symbols (<c>wbXFlags := wbFlags([...])</c>), referenced by integer fields.</summary>
    public IReadOnlyDictionary<string, FlagsDef> FlagsSymbols => _flagsSymbols;

    /// <summary>
    ///     Record a <c>wbName := wbExpr</c> assignment so later references resolve. Enum/flags
    ///     assignments go to their own tables (they are field metadata, not members), so referencing
    ///     integer fields can resolve them by name and they never show up as unknown members.
    /// </summary>
    public void DefineSymbol(string name, WbValue rhs)
    {
        if (IsStarfield)
        {
            rhs = ReduceGameConditionals(rhs);
        }

        if (rhs is WbCall call)
        {
            if (IsBuilder(call.Name, "wbEnum"))
            {
                _enumSymbols[name] = BuildEnum(call.Args);
                return;
            }

            if (IsBuilder(call.Name, "wbFlags"))
            {
                _flagsSymbols[name] = BuildFlags(call.Args);
                return;
            }
        }

        // A bare list assignment is a member array (wbConditionMembers/wbConditionParameters/...). Built
        // eagerly: xEdit declares these before the structs/unions that reference them by name.
        if (rhs is WbList list)
        {
            _memberArraySymbols[name] = IsStarfield
                ? list.Items.Where(item => item is not WbNil).Select(BuildMember).ToList()
                : list.Items.Select(BuildMember).ToList();
            return;
        }

        _symbols[name] = BuildMember(rhs);
    }

    /// <summary>Case-insensitive builder-name comparison (Pascal identifier semantics).</summary>
    private static bool IsBuilder(string actual, string expected)
        => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Build a top-level record from a <c>wbRecord(...)</c> call (and, for Starfield, a <c>wbRefRecord(...)</c>
    ///     call, P5: its flags argument is skipped as <c>wbRecord</c>'s is).
    /// </summary>
    public RecordDef BuildRecord(WbCall call)
    {
        var isRecord = call.Name.Equals("wbRecord", StringComparison.Ordinal) ||
                       (IsStarfield && call.Name.Equals("wbRefRecord", StringComparison.Ordinal));
        if (!isRecord)
        {
            throw new ArgumentException($"Expected wbRecord, got {call.Name}.", nameof(call));
        }

        var args = IsStarfield ? ReduceArguments(call.Args) : call.Args;
        var signature = SignatureOf(args) ?? "????";
        var name = FirstString(args);
        var members = BuildMembers(args);
        return new RecordDef(signature, members) { Name = name };
    }

    /// <summary>Convenience: parse a single record from raw Pascal source text.</summary>
    public RecordDef BuildRecord(string source) => BuildRecord((WbCall)WbExprParser.Parse(source, IsStarfield));

    /// <summary>Convenience: parse and lower a single member expression from raw Pascal source text.</summary>
    public MemberDef BuildMember(string source) => BuildMember(WbExprParser.Parse(source, IsStarfield));

    private IReadOnlyList<MemberDef> BuildMembers(IReadOnlyList<WbValue> args)
    {
        // Members may be passed by name — wbStructSK(SIG, [sort-keys], 'Name', wbConditionMembers, ...) — in
        // which case the only inline list is the sort-key indices. A referenced member-array symbol wins.
        foreach (var arg in args)
        {
            if (arg is WbIdent id && _memberArraySymbols.TryGetValue(id.Name, out var spliced))
            {
                return spliced;
            }
        }

        if (IsStarfield)
        {
            // P7: the member list is the last list that holds members (a call, an identifier or nil); a list of
            // numbers or strings only, or an empty list, is an index list. A nil member is dropped (P8).
            var memberList = MemberList(args);
            return memberList is null
                ? []
                : memberList.Items.Where(item => item is not WbNil).Select(BuildMember).ToList();
        }

        // The member list is the LAST bracketed list: builders like wbStructSK(SIG, 'Name',
        // [sort-key indices], [members]) carry an earlier index list that must not be mistaken for members.
        var list = LastList(args);
        if (list is null)
        {
            return [];
        }

        var members = new List<MemberDef>(list.Items.Count);
        foreach (var item in list.Items)
        {
            members.Add(BuildMember(item));
        }

        return members;
    }

    private static WbList? MemberList(IReadOnlyList<WbValue> args)
    {
        return args.OfType<WbList>().LastOrDefault(list => list.Items.Any(IsMemberLike));
    }

    private static bool IsMemberLike(WbValue item) => item is WbCall or WbIdent or WbNil;

    private MemberDef BuildMember(WbValue value)
    {
        if (IsStarfield)
        {
            return BuildStarfieldMember(value);
        }

        switch (value)
        {
            case WbIdent ident:
                return MapNamedSymbol(ident.Name);
            case WbCall call:
            {
                var member = MapCall(call);
                return ApplyModifiers(member, call.Modifiers);
            }
            default:
                return Unknown(value.GetType().Name);
        }
    }

    private MemberDef BuildStarfieldMember(WbValue value)
    {
        value = ReduceGameConditionals(value);
        switch (value)
        {
            case WbIdent ident:
                return MapNamedSymbol(ident.Name);
            case WbCall call:
            {
                call = call with { Args = ReduceArguments(call.Args) };
                var member = MapCall(call);
                return ApplyModifiers(member, call.Modifiers);
            }
            case WbCallback:
                return Unknown("<callback>");
            default:
                return Unknown(value.GetType().Name);
        }
    }

    /// <summary>
    ///     P6 and P10 on a call's arguments: game conditionals are replaced by Starfield's arm wherever they occur (so
    ///     <c>IsTES4(ENAM, EITM)</c> passed as a signature is <c>EITM</c>), and a string constant named as an argument
    ///     (<c>wbInteger(csPropertyCount, itU32)</c>) is its string.
    /// </summary>
    private List<WbValue> ReduceArguments(IReadOnlyList<WbValue> args)
    {
        var reduced = new List<WbValue>(args.Count);
        foreach (var arg in args)
        {
            var value = ReduceGameConditionals(arg);
            reduced.Add(value is WbIdent ident && Constants.StringOrNull(ident.Name) is { } text
                ? new WbStr(text)
                : value);
        }

        return reduced;
    }

    /// <summary>
    ///     P6: replaces <c>IsSF1(a, b)</c> (and the other xEdit game conditionals) by Starfield's arm and an
    ///     <c>IfThen(condition, a, b)</c> whose condition evaluates by its arm, recursively through call arguments and
    ///     lists. An undecidable <c>IfThen</c> stays and lowers as unknown.
    /// </summary>
    private WbValue ReduceGameConditionals(WbValue value)
    {
        switch (value)
        {
            case WbCall call when call.Args.Count >= 2 && StarfieldFirstArm.Contains(call.Name):
                return ReduceGameConditionals(WithModifiers(call.Args[0], call.Modifiers));
            case WbCall call when call.Args.Count >= 2 && StarfieldSecondArm.Contains(call.Name):
                return ReduceGameConditionals(WithModifiers(call.Args[1], call.Modifiers));
            case WbCall { Args: [WbCondition condition, _, _] } call when IsBuilder(call.Name, "IfThen"):
            {
                var decided = PascalConditionEvaluator.Evaluate(condition.Tokens, Game);
                return decided is { } taken
                    ? ReduceGameConditionals(WithModifiers(call.Args[taken ? 1 : 2], call.Modifiers))
                    : call;
            }
            case WbCall call:
                return call with { Args = call.Args.Select(ReduceGameConditionals).ToList() };
            case WbList list:
                return new WbList(list.Items.Select(ReduceGameConditionals).ToList());
            default:
                return value;
        }
    }

    private static WbValue WithModifiers(WbValue value, IReadOnlyList<WbModifier> modifiers)
    {
        if (modifiers.Count == 0)
        {
            return value;
        }

        return value switch
        {
            WbCall call => call with { Modifiers = call.Modifiers.Concat(modifiers).ToList() },
            WbIdent ident => new WbCall(ident.Name, [], modifiers),
            _ => value
        };
    }

    private MemberDef MapCall(WbCall call)
    {
        var args = call.Args;
        if (IsStarfield && TryMapStarfieldBuilder(call, out var starfieldMember))
        {
            return starfieldMember;
        }

        // Lowercased dispatch — Pascal identifiers are case-insensitive (see IsBuilder).
        switch (call.Name.ToLowerInvariant())
        {
            case "wbinteger":
                return BuildInteger(args);
            case "wbfloat":
            case "wbfloatangle":
                return Field(PrimType.Float, args);
            case "wbdouble":
                return Field(PrimType.Double, args);
            case "wbhalffloat":
                return Field(PrimType.Half, args);
            case "wbstring":
            case "wbstringforward":
            case "wbstringlc":
            case "wbstringscript":
                return Field(PrimType.ZString, args);
            case "wbstringkc":
                return Field(PrimType.StringKC, args);
            case "wblstring":
            case "wblstringkc":
                return Field(PrimType.LString, args);
            case "wbbytearray":
            case "wbbytearraykc":
                return Field(PrimType.ByteArray, args);
            case "wbformid":
            case "wbformidck":
            case "wbformidcknoreach":
            case "wbformidnoreach":
                return BuildFormId(args);
            case "wbstruct":
            case "wbstructsk":
            case "wbstructz":
                return BuildStruct(args);
            case "wbrstruct":
            case "wbrstructsk":
            case "wbrstructexsk":
            case "wbrstructs":
                return BuildStruct(args);
            case "wbarray":
            case "wbarrays":
                return BuildArray(args, greedy: false);
            case "wbrarray":
            case "wbrarrays":
                return BuildArray(args, greedy: true);
            case "wbunion":
            case "wbrunion":
                return BuildUnion(args);
            case "wbunused":
                return new UnusedDef(FirstInt(args) is { } sz ? (int)sz : 0);
            case "wbempty":
                return new EmptyDef { Signature = SignatureOf(args), Name = FirstString(args) };
            case "wbtexturedmodel":
                return BuildTexturedModel(args);
            case "wbunknown":
                // xEdit's explicit "unmapped bytes" subrecord — model as an opaque byte array.
                return Field(PrimType.ByteArray, args);
            case "wbfromversion":
                return BuildFromVersion(args);
            case "wbbelowversion":
                return BuildBelowVersion(args);
            default:
                if (IsStarfield)
                {
                    return MapStarfieldFunction(call);
                }

                // A reference to a defined symbol (e.g. `wbModel.SetRequired` — no args), or a
                // Common helper function (e.g. `wbByteColors('Sunrise')`), else genuinely unknown.
                if (args.Count == 0 && _symbols.TryGetValue(call.Name, out var symbol))
                {
                    return symbol;
                }

                return CommonHelpers.TryBuild(call.Name, args, IsFo4Plus) ?? Unknown(call.Name);
        }
    }

    /// <summary>
    ///     The Starfield-only builders (P6 IfThen left undecided, P8, and the P10 struct, array and union changes). The
    ///     HEAD builders the switch in <see cref="MapCall" /> handles are not repeated here unless their Starfield
    ///     lowering differs.
    /// </summary>
    private bool TryMapStarfieldBuilder(WbCall call, out MemberDef member)
    {
        var args = call.Args;
        member = null!;
        switch (call.Name.ToLowerInvariant())
        {
            case "ifthen":
                // Reached only when the condition could not be decided (ReduceGameConditionals took the rest).
                member = Unknown("IfThen(?)");
                return true;
            case "wblenstring":
            {
                // wbLenString([aSignature,] aName = 'Unknown', aPrefix = 4, ...) (wbInterface.pas:3494-3509).
                var rest = SkipSignature(args).ToList();
                var prefix = rest.Count > 1 && rest[1] is WbNum { IsFloat: false } width ? (int)width.IntValue : 4;
                member = new FieldDef(PrimType.LenString)
                {
                    Signature = SignatureOf(args), Name = FirstString(args), LengthPrefix = prefix
                };
                return true;
            }
            case "wbguid":
                member = new FieldDef(PrimType.ByteArray)
                {
                    Signature = SignatureOf(args), Name = FirstString(args), FixedSize = 16
                };
                return true;
            case "wbmarker":
            case "wbmarkerreq":
                member = new EmptyDef { Signature = SignatureOf(args), Name = FirstString(args) };
                return true;
            case "wbunused":
            {
                var size = FirstInt(SkipSignature(args)) is { } sz ? (int)sz : 0;
                member = new UnusedDef(size) { Signature = SignatureOf(args) };
                return true;
            }
            case "wbsubrecord":
            {
                var inner = SkipSignature(args)
                    .FirstOrDefault(a => a is WbCall || (a is WbIdent id && !IsItType(id.Name)));
                if (inner is null)
                {
                    member = Unknown("wbSubRecord");
                    return true;
                }

                var built = BuildMember(inner);
                member = built with { Signature = SignatureOf(args), Name = FirstString(args) ?? built.Name };
                return true;
            }
            case "wbstruct":
            case "wbstructsk":
                member = BuildStruct(args) with { OptionalFromElement = OptionalFromElement(args) };
                return true;
            case "wbstructexsk":
                member = BuildStruct(args);
                return true;
            case "wbrstruct":
                // wbInterface.pas:4388-4422: aSkipSigs follows aMembers. It is not another member list.
                member = BuildStruct(args.Take(2).ToArray());
                return true;
            case "wbrstructsk":
                member = BuildStruct(args.Take(3).ToArray());
                return true;
            case "wbrstructexsk":
                member = BuildStruct(args.Take(4).ToArray());
                return true;
            case "wbrunion":
            {
                // xEdit picks a wbRUnion's member by the next subrecord's signature: the first member that can handle
                // it (wbInterface.pas:12707-12722, :12256-12264; C9). The runtime decoder implements that by name.
                // A wbRUnion with its own named decider (SCEN's wbSceneActionTypeDecider) keeps that name.
                var union = BuildUnion(args);
                member = union.DeciderName == "<unknown-decider>"
                    ? union with { DeciderName = "wbRUnionBySignature" }
                    : union;
                return true;
            }
            case "wbrstructs":
            case "wbrstructssk":
            {
                // wbRStructs(aName, aElementName, [members]) = wbRArray(aName, wbRStruct(aElementName, members)).
                var names = args.OfType<WbStr>().ToList();
                var element = new StructDef(BuildMembers(args)) { Name = names.Count > 1 ? names[1].Value : null };
                member = new ArrayDef(element) { Name = FirstString(args), Count = 0 };
                return true;
            }
            case "wbstructs":
            {
                // wbStructs([aSignature,] aName, aElementName, [members]) = wbArray(sig, name, wbStruct(...), 0).
                var names = args.OfType<WbStr>().ToList();
                var element = new StructDef(BuildMembers(args)) { Name = names.Count > 1 ? names[1].Value : null };
                member = new ArrayDef(element) { Signature = SignatureOf(args), Name = FirstString(args), Count = 0 };
                return true;
            }
            case "wbhalf":
                member = Field(PrimType.Half, args);
                return true;
            case "wbisnotflag":
            case "wbfromsize":
            {
                // wbIsNotFlag(aFlag, [aSignature,] aValue, aIsUnused) and wbFromSize(aSize, [aSignature,] aValue, ...).
                var inner = args.Skip(1).FirstOrDefault(a =>
                    a is WbCall || (a is WbIdent id && !IsItType(id.Name) && !LooksLikeSignature(id)));
                if (inner is null)
                {
                    member = Unknown(call.Name);
                    return true;
                }

                var built = BuildMember(inner);
                member = args.Count >= 3 && args[1] is WbIdent signature && LooksLikeSignature(signature)
                    ? built with { Signature = ResolveSignature(signature.Name) }
                    : built;
                return true;
            }
            case "wbrecursive":
                // Every use is inside VMAD, which stays opaque (SA-6). Declared opaque, so it is not tallied.
                member = new UnknownMemberDef("wbRecursive") { Name = FirstString(args) };
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    ///     Starfield's lookup for a call no builder handles, in the P4 precedence: the game file's templates,
    ///     <see cref="CommonHelpers" />, Common's templates, then the symbol table.
    /// </summary>
    private MemberDef MapStarfieldFunction(WbCall call)
    {
        if (TryExpandTemplate(call.Name, call.Args, fromGameFile: true, out var fromGame))
        {
            return fromGame;
        }

        if (CommonHelpers.TryBuild(call.Name, call.Args, IsFo4Plus) is { } helper)
        {
            return helper;
        }

        if (TryExpandTemplate(call.Name, call.Args, fromGameFile: false, out var fromCommon))
        {
            return fromCommon;
        }

        if (call.Args.Count == 0 && _symbols.TryGetValue(call.Name, out var symbol))
        {
            return symbol;
        }

        return Unknown(call.Name);
    }

    private bool TryExpandTemplate(string name, IReadOnlyList<WbValue> args, bool fromGameFile, out MemberDef member)
    {
        member = null!;
        if (!Templates.HasFunction(name, fromGameFile))
        {
            return false;
        }

        if (_templateDepth >= MaxTemplateDepth)
        {
            member = Unknown(name);
            return true;
        }

        _templateDepth++;
        try
        {
            var expanded = Templates.TryExpand(name, args, fromGameFile, Game);
            member = expanded switch
            {
                null => Unknown(name),
                WbNil => Unknown(name),
                _ => BuildMember(expanded)
            };
            return true;
        }
        finally
        {
            _templateDepth--;
        }
    }

    private FieldDef BuildInteger(IReadOnlyList<WbValue> args)
    {
        string? sig = null;
        string? name = null;
        PrimType prim;
        WbValue? enumArg;

        if (args.Count > 0 && args[0] is WbIdent id0 && !IsItType(id0.Name))
        {
            // signature-first: wbInteger(SIG, 'Name', itXX, enum?)
            sig = ResolveSignature(id0.Name);
            name = (args.ElementAtOrDefault(1) as WbStr)?.Value;
            prim = MapItType((args.ElementAtOrDefault(2) as WbIdent)?.Name);
            enumArg = args.ElementAtOrDefault(3);
        }
        else if (args.Count > 0 && args[0] is WbIdent itOnly && IsItType(itOnly.Name))
        {
            // type-first inline: wbInteger(itXX, enum?)
            prim = MapItType(itOnly.Name);
            enumArg = args.ElementAtOrDefault(1);
        }
        else
        {
            // name-first: wbInteger('Name', itXX, enum?)
            name = (args.ElementAtOrDefault(0) as WbStr)?.Value;
            prim = MapItType((args.ElementAtOrDefault(1) as WbIdent)?.Name);
            enumArg = args.ElementAtOrDefault(2);
        }

        var field = new FieldDef(prim) { Signature = sig, Name = name };
        return ApplyIntegerEnum(field, enumArg);
    }

    private FieldDef ApplyIntegerEnum(FieldDef field, WbValue? enumArg)
    {
        if (enumArg is WbCall call)
        {
            if (IsBuilder(call.Name, "wbEnum"))
            {
                return field with { InlineEnum = BuildEnum(call.Args) };
            }

            if (IsBuilder(call.Name, "wbFlags"))
            {
                return field with { InlineFlags = BuildFlags(call.Args) };
            }
        }

        if (enumArg is WbIdent r)
        {
            return field with { EnumRefName = r.Name };
        }

        return field;
    }

    private FieldDef Field(PrimType type, IReadOnlyList<WbValue> args)
    {
        return new FieldDef(type)
        {
            Signature = SignatureOf(args),
            Name = FirstString(args),
            // Only byte/string builders use an integer argument as a physical width. Numeric scalar
            // builders also accept presentation metadata (scale, precision), including expressions
            // such as 1/24 and 180/pi; treating those as a byte width corrupts the runtime schema.
            FixedSize = type is PrimType.ZString or PrimType.LString or PrimType.StringKC or PrimType.ByteArray
                ? (int?)FirstInt(SkipSignature(args))
                : null
        };
    }

    private FormIdDef BuildFormId(IReadOnlyList<WbValue> args)
    {
        if (IsStarfield)
        {
            // P3: the target list may be a list, a named signature array or a set expression joining them.
            var targetArg = SkipSignature(args).FirstOrDefault(a =>
                a is WbList or WbSetSum || (a is WbIdent id && Constants.SignatureArrays.ContainsKey(id.Name)));
            return new FormIdDef
            {
                Signature = SignatureOf(args),
                Name = FirstString(args),
                Targets = targetArg is null ? [] : TargetSignatures(targetArg).ToList()
            };
        }

        var targets = FirstList(args)?.Items
            .OfType<WbIdent>()
            .Select(i => ResolveSignature(i.Name))
            .ToList() ?? [];

        return new FormIdDef
        {
            Signature = SignatureOf(args),
            Name = FirstString(args),
            Targets = targets
        };
    }

    private IEnumerable<string> TargetSignatures(WbValue value)
    {
        switch (value)
        {
            case WbSetSum sum:
                foreach (var signature in TargetSignatures(sum.Left).Concat(TargetSignatures(sum.Right)))
                {
                    yield return signature;
                }

                break;
            case WbList list:
                foreach (var item in list.Items)
                {
                    foreach (var signature in TargetSignatures(item))
                    {
                        yield return signature;
                    }
                }

                break;
            case WbIdent ident when Constants.SignatureArrays.TryGetValue(ident.Name, out var items):
                foreach (var item in items)
                {
                    foreach (var signature in TargetSignatures(item))
                    {
                        yield return signature;
                    }
                }

                break;
            case WbIdent ident:
                yield return ResolveSignature(ident.Name);
                break;
            case WbStr text:
                yield return ResolveSignature(text.Value);
                break;
        }
    }

    private StructDef BuildStruct(IReadOnlyList<WbValue> args)
    {
        return new StructDef(BuildMembers(args))
        {
            Signature = SignatureOf(args),
            Name = FirstString(args)
        };
    }

    /// <summary>
    ///     P10: <c>wbStruct</c>/<c>wbStructSK</c>'s <c>aOptionalFromElement</c>, the fourth argument after the member list
    ///     (aPriority, aRequired, aDontShow, aOptionalFromElement), one later when the member list is followed by
    ///     <c>wbStructSK</c>'s numbers-only <c>aElementMap</c> (wbInterface.pas:4249-4261). A nil member dropped before
    ///     that index (P8) lowers it by one. Null when absent or negative (xEdit's default -1: no optional members).
    /// </summary>
    private int? OptionalFromElement(IReadOnlyList<WbValue> args)
    {
        var memberIndex = -1;
        WbList? memberList = null;
        for (var k = 0; k < args.Count; k++)
        {
            if (args[k] is WbList list && list.Items.Any(IsMemberLike))
            {
                memberIndex = k;
                memberList = list;
            }
            else if (args[k] is WbIdent id && _memberArraySymbols.ContainsKey(id.Name))
            {
                memberIndex = k;
                memberList = null;
            }
        }

        if (memberIndex < 0)
        {
            return null;
        }

        var shift = memberIndex + 1 < args.Count && args[memberIndex + 1] is WbList elementMap &&
                    elementMap.Items.All(item => item is WbNum)
            ? 1
            : 0;
        var position = memberIndex + 4 + shift;
        if (position >= args.Count || args[position] is not WbNum { IsFloat: false } optional ||
            optional.IntValue < 0)
        {
            return null;
        }

        var index = (int)optional.IntValue;
        var droppedBefore = memberList?.Items.Take(index).Count(item => item is WbNil) ?? 0;
        return index - droppedBefore;
    }

    /// <summary>
    ///     The Common <c>wbTexturedModel(aName, [signatures], [textureSubRecords])</c> helper: an RStruct
    ///     grouping the model-filename string + model-info data (the signatures) followed by the texture
    ///     subrecords. Lives here (not <see cref="CommonHelpers" />) because it lowers nested member
    ///     arguments. Field types are approximate — the oracle only needs the subrecord signatures
    ///     captured (so the completeness gate knows MODL/MODB/MODT/MODS etc. are modeled).
    /// </summary>
    private MemberDef BuildTexturedModel(IReadOnlyList<WbValue> args)
    {
        var name = args.OfType<WbStr>().FirstOrDefault()?.Value ?? "Model";
        var lists = args.OfType<WbList>().ToList();
        var signatures = lists.Count > 0
            ? lists[0].Items.OfType<WbIdent>().Select(i => ResolveSignature(i.Name)).ToList()
            : [];

        var members = new List<MemberDef>();
        for (var i = 0; i < signatures.Count; i++)
        {
            members.Add(i == 0
                ? new FieldDef(PrimType.ZString) { Signature = signatures[i], Name = "Model Filename" }
                : new FieldDef(PrimType.ByteArray) { Signature = signatures[i], Name = "Model Info" });
        }

        if (lists.Count > 1)
        {
            foreach (var textureMember in lists[1].Items)
            {
                members.Add(BuildMember(textureMember));
            }
        }

        return new StructDef(members) { Name = name };
    }

    /// <summary>
    ///     <c>wbFromVersion(formVersion, member)</c> — a form-version gate around a single member. The
    ///     threshold is retained on the lowered member so the runtime decoder can skip it without
    ///     consuming bytes from an older record layout.
    /// </summary>
    private MemberDef BuildFromVersion(IReadOnlyList<WbValue> args)
    {
        if (!TryGetVersionThreshold(args, out var threshold))
        {
            return Unknown("wbFromVersion");
        }

        // Two overloads occur in the xEdit oracle:
        //   wbFromVersion(version, member)
        //   wbFromVersion(version, signature, inlineMember)
        // Select the LAST member-like argument so the signature identifier in the three-argument
        // overload is not mistaken for the value being wrapped.
        var inner = args.LastOrDefault(a => a is WbCall || (a is WbIdent id && !IsItType(id.Name)));
        if (inner is null)
        {
            return Unknown("wbFromVersion");
        }

        var member = BuildMember(inner);
        if (args.Count >= 3 && args[1] is WbIdent explicitSignature && !IsItType(explicitSignature.Name))
        {
            member = member with { Signature = ResolveSignature(explicitSignature.Name) };
        }

        var minimum = member.MinFormVersion is { } existing
            ? Math.Max(existing, threshold)
            : threshold;
        return member with { MinFormVersion = minimum };
    }

    /// <summary>
    ///     <c>wbBelowVersion(formVersion, member)</c> — an exclusive upper form-version gate around a
    ///     single member. The threshold is retained on the lowered member so the runtime decoder can
    ///     skip it without consuming bytes from the newer record layout.
    /// </summary>
    private MemberDef BuildBelowVersion(IReadOnlyList<WbValue> args)
    {
        if (!TryGetVersionThreshold(args, out var threshold))
        {
            return Unknown("wbBelowVersion");
        }

        // xEdit exposes the same two overload shapes as wbFromVersion. Select the last member-like
        // argument so an explicit signature in the three-argument form is not mistaken for the value.
        var inner = args.LastOrDefault(a => a is WbCall || (a is WbIdent id && !IsItType(id.Name)));
        if (inner is null)
        {
            return Unknown("wbBelowVersion");
        }

        var member = BuildMember(inner);
        if (args.Count >= 3 && args[1] is WbIdent explicitSignature && !IsItType(explicitSignature.Name))
        {
            member = member with { Signature = ResolveSignature(explicitSignature.Name) };
        }

        var maximumExclusive = member.MaxFormVersionExclusive is { } existing
            ? Math.Min(existing, threshold)
            : threshold;
        return member with { MaxFormVersionExclusive = maximumExclusive };
    }

    private static bool TryGetVersionThreshold(IReadOnlyList<WbValue> args, out ushort threshold)
    {
        // The version is specifically argument zero. Do not search later numeric arguments: the wrapped
        // member commonly contains widths/formatting values that must never masquerade as a threshold.
        if (args.Count > 0 &&
            args[0] is WbNum { IsFloat: false } numeric &&
            numeric.IntValue is >= ushort.MinValue and <= ushort.MaxValue)
        {
            threshold = (ushort)numeric.IntValue;
            return true;
        }

        threshold = default;
        return false;
    }

    private MemberDef BuildArray(IReadOnlyList<WbValue> args, bool greedy)
    {
        // The element is the first member-like argument after any leading signature: a wb* call OR a
        // symbol reference (WbIdent). (Previously only calls were considered, so symbol-ref elements —
        // e.g. wbArray('x', wbSomeSymbol) — fell through to an unknown element.)
        var rest = SkipSignature(args).ToList();
        var elementValue = rest.FirstOrDefault(a => a is WbCall || (a is WbIdent id && !IsItType(id.Name)));
        var element = elementValue is not null ? BuildMember(elementValue) : Unknown("array-element");
        var count = greedy ? 0 : (int?)FirstInt(rest) ?? (IsStarfield ? StarfieldArrayCount(rest) : -1);
        return new ArrayDef(element)
        {
            Signature = SignatureOf(args),
            Name = FirstString(args),
            Count = count
        };
    }

    /// <summary>
    ///     P10: a count-less <c>wbArray</c> takes xEdit's default count 0 (to the end of its data), and the
    ///     <c>arcU32</c>/<c>arcU16</c>/<c>arcU8</c> counts are xEdit's -1/-2/-4 prefixes (wbInterface.pas:13933-13950).
    /// </summary>
    private static int StarfieldArrayCount(IReadOnlyList<WbValue> rest)
    {
        foreach (var arg in rest)
        {
            if (arg is not WbIdent id)
            {
                continue;
            }

            if (id.Name.Equals("arcU32", StringComparison.OrdinalIgnoreCase))
            {
                return -1;
            }

            if (id.Name.Equals("arcU16", StringComparison.OrdinalIgnoreCase))
            {
                return -2;
            }

            if (id.Name.Equals("arcU8", StringComparison.OrdinalIgnoreCase))
            {
                return -4;
            }
        }

        return 0;
    }

    private UnionDef BuildUnion(IReadOnlyList<WbValue> args)
    {
        // Variants are usually an inline list, but a union like wbUnion('Parameter #1', decider,
        // wbConditionParameters) passes them by name (the decider is also an ident — only the member-array
        // symbol resolves here, so it is not mistaken for the decider).
        var variantList = FirstList(args);
        var variants = (IsStarfield && variantList is not null
                           ? variantList.Items.Where(item => item is not WbNil).Select(BuildMember).ToList()
                           : variantList?.Items.Select(BuildMember).ToList())
                       ?? args.OfType<WbIdent>()
                           .Select(i => _memberArraySymbols.GetValueOrDefault(i.Name))
                           .FirstOrDefault(v => v is not null)?.ToList()
                       ?? [];

        var decider = SkipSignature(args).OfType<WbIdent>().FirstOrDefault(i => !IsItType(i.Name))?.Name
                      ?? "<unknown-decider>";
        if (IsStarfield && decider == "<unknown-decider>" && args.Any(a => a is WbCallback))
        {
            // P2: an inline anonymous decider is opaque.
            decider = "<callback>";
        }

        // xEdit's one-argument wbFormVersionDecider returns arm 0 below the literal threshold and
        // arm 1 at or above it. Lower only that exact, two-arm shape into complementary version gates.
        // The other overloads (ranges/version arrays), symbolic thresholds, and arbitrary deciders
        // remain opaque unions rather than being guessed from payload length or argument position.
        if (TryGetDirectFormVersionThreshold(args, variants.Count, out var threshold))
        {
            decider = "wbFormVersionDecider";
            variants[0] = variants[0] with
            {
                MaxFormVersionExclusive = variants[0].MaxFormVersionExclusive is { } existingMaximum
                    ? Math.Min(existingMaximum, threshold)
                    : threshold
            };
            variants[1] = variants[1] with
            {
                MinFormVersion = variants[1].MinFormVersion is { } existingMinimum
                    ? Math.Max(existingMinimum, threshold)
                    : threshold
            };
        }

        return new UnionDef(decider, variants)
        {
            Signature = SignatureOf(args),
            Name = FirstString(args)
        };
    }

    private bool TryGetDirectFormVersionThreshold(
        IReadOnlyList<WbValue> args, int variantCount, out ushort threshold)
    {
        threshold = default;
        if (variantCount != 2)
        {
            return false;
        }

        var deciderCalls = SkipSignature(args).OfType<WbCall>().ToArray();
        return deciderCalls is [{ } decider] &&
               IsBuilder(decider.Name, "wbFormVersionDecider") &&
               decider.Args.Count == 1 &&
               TryGetVersionThreshold(decider.Args, out threshold);
    }

    private MemberDef MapNamedSymbol(string name)
    {
        if (IsStarfield)
        {
            return MapStarfieldNamedSymbol(name);
        }

        // The per-game / Common symbol table (wb* := …) resolves the vast majority of references.
        if (_symbols.TryGetValue(name, out var symbol))
        {
            return symbol;
        }

        // A bare helper reference — a Common function invoked with all-default args and no parens
        // (Pascal allows `wbOBND` / `wbGenericModel` without `()`), so it parses as an identifier.
        if (CommonHelpers.TryBuild(name, [], IsFo4Plus) is { } helper)
        {
            return helper;
        }

        return FallbackSymbol(name);
    }

    /// <summary>
    ///     Starfield's lookup for a bare identifier: a bare builder (P9), the game file's templates,
    ///     <see cref="CommonHelpers" />, Common's templates, the symbol table, then HEAD's fallbacks.
    /// </summary>
    private MemberDef MapStarfieldNamedSymbol(string name)
    {
        if (BareBuilders.Contains(name) && TryMapBareBuilder(name, out var bare))
        {
            return bare;
        }

        if (TryExpandTemplate(name, [], fromGameFile: true, out var fromGame))
        {
            return fromGame;
        }

        if (CommonHelpers.TryBuild(name, [], IsFo4Plus) is { } helper)
        {
            return helper;
        }

        if (TryExpandTemplate(name, [], fromGameFile: false, out var fromCommon))
        {
            return fromCommon;
        }

        if (_symbols.TryGetValue(name, out var symbol))
        {
            return symbol;
        }

        return FallbackSymbol(name);
    }

    private bool TryMapBareBuilder(string name, out MemberDef member)
    {
        member = MapCall(new WbCall(name, [], []));
        return member is not UnknownMemberDef;
    }

    private MemberDef FallbackSymbol(string name)
    {
        // Fallback for the ubiquitous TES4-family symbols before a symbol table is populated.
        switch (name)
        {
            case "wbEDID":
                return new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID" };
            case "wbEDIDReq":
                return new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID", Required = true };
            case "wbFULL":
                return new FieldDef(PrimType.StringKC) { Signature = "FULL", Name = "Name" };
            default:
                return Unknown(name);
        }
    }

    private static EnumDef BuildEnum(IReadOnlyList<WbValue> args)
    {
        var list = (args.FirstOrDefault(a => a is WbList) as WbList)?.Items ?? [];
        var members = new List<EnumMember>();
        long value = 0;
        foreach (var item in list)
        {
            switch (item)
            {
                case WbNum num:
                    value = num.IntValue;
                    break;
                case WbStr s:
                    members.Add(new EnumMember(value, s.Value));
                    value++;
                    break;
            }
        }

        return new EnumDef(null, members);
    }

    private static FlagsDef BuildFlags(IReadOnlyList<WbValue> args)
    {
        // wbFlags([...]) or wbFlags(wbFlagsList([...])) — dig for the first bracketed list.
        var list = FindFirstList(args);
        var bits = new List<FlagMember>();
        var bit = 0;
        foreach (var item in list)
        {
            switch (item)
            {
                case WbNum num:
                    bit = (int)num.IntValue;
                    break;
                case WbStr s:
                    bits.Add(new FlagMember(bit, s.Value));
                    bit++;
                    break;
            }
        }

        return new FlagsDef(null, bits);
    }

    private static IReadOnlyList<WbValue> FindFirstList(IReadOnlyList<WbValue> args)
    {
        foreach (var a in args)
        {
            switch (a)
            {
                case WbList list:
                    return list.Items;
                case WbCall call:
                {
                    var nested = FindFirstList(call.Args);
                    if (nested.Count > 0)
                    {
                        return nested;
                    }

                    break;
                }
            }
        }

        return [];
    }

    private MemberDef ApplyModifiers(MemberDef member, IReadOnlyList<WbModifier> modifiers)
    {
        var required = member.Required;
        var def = member.DefaultValue;
        string? countRef = null;
        foreach (var mod in modifiers)
        {
            switch (mod.Name)
            {
                case "SetRequired":
                    required = true;
                    break;
                case "SetDefaultNativeValue" when mod.Args.Count > 0 && mod.Args[0] is WbNum num:
                    def = num.IntValue;
                    break;
                case "SetCountPath" when IsStarfield && mod.Args.Count > 0:
                    // P10: the count path names a sibling (a string, a string constant or a signature).
                    // SetCountPathOnValue is not a count path and sets nothing (SF1.pas:8738, DIAL TIFL).
                    countRef = mod.Args[0] switch
                    {
                        WbStr text => text.Value,
                        WbIdent ident => Constants.StringOrNull(ident.Name) ?? ident.Name,
                        _ => countRef
                    };
                    break;
            }
        }

        var result = member with { Required = required, DefaultValue = def };
        return countRef is not null && result is ArrayDef array ? array with { CountRef = countRef } : result;
    }

    private MemberDef Unknown(string name)
    {
        UnknownCalls[name] = UnknownCalls.GetValueOrDefault(name) + 1;
        return new UnknownMemberDef(name);
    }

    // --- small extraction helpers ---

    private string? SignatureOf(IReadOnlyList<WbValue> args)
        => args.Count > 0 && args[0] is WbIdent id && !IsItType(id.Name) ? ResolveSignature(id.Name) : null;

    private IEnumerable<WbValue> SkipSignature(IReadOnlyList<WbValue> args)
        => args.Count > 0 && args[0] is WbIdent id && !IsItType(id.Name) ? args.Skip(1) : args;

    private static string? FirstString(IEnumerable<WbValue> args)
        => args.OfType<WbStr>().FirstOrDefault()?.Value;

    private static long? FirstInt(IEnumerable<WbValue> args)
        => args.OfType<WbNum>().Select(n => (long?)n.IntValue).FirstOrDefault();

    private static WbList? FirstList(IReadOnlyList<WbValue> args)
        => args.OfType<WbList>().FirstOrDefault();

    private static WbList? LastList(IReadOnlyList<WbValue> args)
        => args.OfType<WbList>().LastOrDefault();

    /// <summary>
    ///     HEAD's it-type test is an ordinal "it" prefix. For Starfield (P10, C4) it is an exact match against the closed
    ///     list ignoring case (<c>itu8</c> is <c>itU8</c>), never a prefix: a case-insensitive prefix would take the
    ///     signatures ITMC, ITXT and ITID for it-types.
    /// </summary>
    private bool IsItType(string name)
        => IsStarfield
            ? ItTypes.Any(t => t.Equals(name, StringComparison.OrdinalIgnoreCase))
            : name.StartsWith("it", StringComparison.Ordinal);

    private static bool LooksLikeSignature(WbIdent ident)
        => ident.Name.Length == 4 &&
           ident.Name.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');

    /// <summary>
    ///     Resolve a signature constant identifier to its 4-char value. The xEdit signature consts are
    ///     overwhelmingly their own literal value (<c>WEAP = 'WEAP'</c>); a proper lookup against
    ///     <c>wbDefinitionsSignatures.pas</c> is wired in a later stage. <c>NULL</c> maps to empty.
    /// </summary>
    private static string ResolveSignature(string ident) => ident == "NULL" ? "" : ident;

    private PrimType MapItType(string? itType)
    {
        if (IsStarfield && itType is not null &&
            ItTypes.FirstOrDefault(t => t.Equals(itType, StringComparison.OrdinalIgnoreCase)) is { } canonical)
        {
            itType = canonical;
        }

        return itType switch
        {
            "itU8" => PrimType.U8,
            "itS8" => PrimType.S8,
            "itU16" => PrimType.U16,
            "itS16" => PrimType.S16,
            "itU24" => PrimType.U24,
            "itU32" => PrimType.U32,
            "itS32" => PrimType.S32,
            "itU64" => PrimType.U64,
            "itS64" => PrimType.S64,
            _ => PrimType.U32
        };
    }
}
