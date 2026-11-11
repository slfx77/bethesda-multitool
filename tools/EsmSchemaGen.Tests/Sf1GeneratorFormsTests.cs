using EsmSchemaGen;
using EsmSchemaGen.Emit;
using EsmSchemaGen.Ir;
using EsmSchemaGen.Pascal;
using Xunit;

namespace EsmSchemaGen.Tests;

/// <summary>
///     SF-SCHEMA generator forms P1 to P10 (G1 to G17 of the design): each case lowers a synthetic Pascal snippet the way
///     wbDefinitionsSF1.pas uses the construct, with the generator in Starfield mode (<see cref="IrBuilder.Game" />
///     <c>SF1</c>), and asserts the near miss on the same text: HEAD's lowering (any other game, rule P11) or the
///     plausible wrong rule the form replaces.
/// </summary>
public class Sf1GeneratorFormsTests
{
    // ---- G1 (P1): exponent floats ----

    [Theory]
    [InlineData("5.972E24", 5.972e24)]
    [InlineData("1E-3", 0.001)]
    [InlineData("1.98847E+30", 1.98847e30)]
    public void Lexer_ReadsAnExponentFloat_AsOneToken(string text, double expected)
    {
        var tokens = PascalLexer.Tokenize(text, extended: true);

        Assert.Equal([TokenKind.Float, TokenKind.Eof], tokens.Select(t => t.Kind));
        Assert.Equal(expected, tokens[0].FloatValue, 6);
    }

    [Fact]
    public void Lexer_DefaultDialect_SplitsTheExponent_AsHead()
    {
        var tokens = PascalLexer.Tokenize("5.972E24");

        Assert.Equal([TokenKind.Float, TokenKind.Ident, TokenKind.Eof], tokens.Select(t => t.Kind));
        Assert.Equal("5.972", tokens[0].Text);
        Assert.Equal("E24", tokens[1].Text);
    }

    [Fact]
    public void Lexer_ExtendedDialect_DoesNotTakeAnIdentifierForAnExponent()
    {
        // "2 Each" is a number and an identifier: only a digit or a signed digit after the 'e' is an exponent.
        var tokens = PascalLexer.Tokenize("2 Each 3e", extended: true);

        Assert.Equal([TokenKind.Int, TokenKind.Ident, TokenKind.Int, TokenKind.Ident, TokenKind.Eof],
            tokens.Select(t => t.Kind));
    }

    [Fact]
    public void Record_WithAnExponentDivisor_Parses()
    {
        const string source = "wbRecord(PNDT, 'Planet', [wbFloat(MASS, 'Mass', cpNormal, False, 1/5.972E24, 3)]);";

        var sf1 = Sf1(source);
        var head = Head(source);

        var mass = Assert.IsType<FieldDef>(Assert.Single(Assert.Single(sf1.Records).Members));
        Assert.Equal(PrimType.Float, mass.Type);
        Assert.Equal("MASS", mass.Signature);
        Assert.Equal(0, sf1.ParseFailures);
        Assert.Empty(head.Records); // HEAD: "E24" ends the argument list (C2, the PNDT failure)
        Assert.Equal(1, head.ParseFailures);
    }

    // ---- G2 (P2): inline anonymous routines ----

    [Fact]
    public void InlineFunctionDecider_IsAnOpaqueCallback()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              wbUnion(DATA, 'x', function(aBasePtr: Pointer; aEndPtr: Pointer; const aElement: IwbElement): Integer
                begin
                  Result := 0;
                end, [wbFloat('a'), wbInteger('b', itU32)])
            ]);
            """;

        var union = Assert.IsType<UnionDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));

        Assert.Equal("<callback>", union.DeciderName);
        Assert.Equal(2, union.Variants.Count);
        Assert.Equal(PrimType.Float, Assert.IsType<FieldDef>(union.Variants[0]).Type);
        var head = Head(source);
        Assert.Empty(head.Records); // HEAD: FormatException at "Pointer"
        Assert.Equal(1, head.ParseFailures);
    }

    // ---- G3 (P3): set expressions over named signature arrays ----

    [Fact]
    public void SetExpression_JoinsANamedSignatureArrayAndAList()
    {
        const string source = """
            const
              sigX : TwbSignatures = ['STAT', 'MISC'];
            procedure DefineX;
            begin
              wbRecord(TEST, 'Test', [wbFormIDCk(CNAM, 'Item', sigX + [FLST])]);
            end;
            """;

        var item = Assert.IsType<FormIdDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));

        Assert.Equal(["STAT", "MISC", "FLST"], item.Targets);
        Assert.Equal("CNAM", item.Signature);
        Assert.Empty(Head(source).Records); // HEAD: the record is lost (FormatException at '[')
    }

    // ---- G4 (P4): function templates, top level and inline, with overloads ----

    [Fact]
    public void FunctionTemplates_ExpandAtTheCallSite()
    {
        const string source = """
            function wbFoo(const aName: string = 'Foo'): IwbValueDef; overload;
            begin
              Result := wbStruct(aName, [wbFloat('A'), wbFloat('B')]);
            end;

            function wbFoo(const aSignature: TwbSignature; const aName: string = 'Foo'): IwbRecordMemberDef; overload;
            begin
              Result := wbSubRecord(aSignature, aName, wbFoo(''));
            end;

            procedure DefineX;
            begin
              var wbBar := function(aName: string = 'Bar'): IwbIntegerDef
              begin
                Result := wbInteger(aName, itU16);
              end;

              wbRecord(TEST, 'Test', [wbFoo('X'), wbFoo(ABCD, 'Y'), wbBar]);
            end;
            """;

        var record = Assert.Single(Sf1(source).Records);

        var x = Assert.IsType<StructDef>(record.Members[0]);
        Assert.Equal("X", x.Name);
        Assert.Null(x.Signature);
        Assert.Equal(2, x.Members.Count);
        var y = Assert.IsType<StructDef>(record.Members[1]);
        Assert.Equal("ABCD", y.Signature);
        Assert.Equal("Y", y.Name);
        Assert.Equal(2, y.Members.Count);
        var bar = Assert.IsType<FieldDef>(record.Members[2]);
        Assert.Equal(PrimType.U16, bar.Type);
        Assert.Equal("Bar", bar.Name);

        var head = Assert.Single(Head(source).Records);
        Assert.Equal("wbFoo", Assert.IsType<UnknownMemberDef>(head.Members[0]).CallName);
        Assert.Equal("wbBar", Assert.IsType<UnknownMemberDef>(head.Members[2]).CallName);
    }

    [Fact]
    public void Template_SequentialStatements_TakeTheBranchTheGameSelects()
    {
        // wbWeatherTimeOfDay's shape (wbDefinitionsCommon.pas:6001-6050): a local assigned in game branches, then the
        // function's own name assigned from it with modifiers; and wbEnchantment's (Common:5689): a later conditional
        // Result replaces the first when its parameter is True.
        const string source = """
            function wbTimes(const aName: string): IwbValueDef;
            var
              Struct : IwbValueDef;
            begin
              if wbIsFalloutNV then
                Struct := wbStruct(aName, [wbFloat('NV')])
              else if wbIsFallout4 or wbIsFallout76 or wbIsStarfield then
                Struct := wbStruct(aName, [wbFloat('A'), wbFloat('B')])
              else
                Struct := wbStruct(aName, [wbFloat('Old')]);

              wbTimes :=
                Struct.IncludeFlag(dfSummaryMembersNoName)
            end;

            function wbEnch(aCapacity: Boolean = False): IwbRecordMemberDef;
            begin
              var aSig1 := IsTES4(ENAM, EITM);
              Result := wbFormIDCk(aSig1, 'Effect', [ENCH]);
              if aCapacity then
                Result :=
                  wbRStruct('Enchantment', [
                    wbFormIDCk(aSig1, 'Effect', [ENCH]),
                    wbInteger(EAMT, 'Capacity', itU16)
                  ]);
            end;

            procedure DefineX;
            begin
              wbRecord(TEST, 'Test', [wbStruct(TNAM, 'Times', [wbTimes('Colors')]), wbEnch(True)]);
              wbRecord(TES2, 'Test', [wbEnch]);
            end;
            """;

        var parser = Sf1(source);

        var times = Assert.IsType<StructDef>(Assert.IsType<StructDef>(parser.Records[0].Members[0]).Members[0]);
        Assert.Equal(["A", "B"], times.Members.Select(m => m.Name));
        var enchantment = Assert.IsType<StructDef>(parser.Records[0].Members[1]);
        Assert.Equal(["EITM", "EAMT"], enchantment.Members.Select(m => m.Signature));
        // Near miss: without the parameter the first Result stands (one FormID, EITM: IsTES4's second arm).
        var single = Assert.IsType<FormIdDef>(Assert.Single(parser.Records[1].Members));
        Assert.Equal("EITM", single.Signature);
    }

    // ---- G5 (P4 precedence; C15) ----

    [Fact]
    public void GameFileTemplate_OutranksCommonHelpers_AndCommonHelpers_OutrankCommonTemplates()
    {
        var folder = Directory.CreateTempSubdirectory("sf1-precedence-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "wbDefinitionsCommon.pas"), """
                function wbGenericModel(aRequired: Boolean = False): IwbRecordMemberDef;
                begin
                  Result := wbRStruct('Model', [wbString(MODL, 'Model FileName'), wbByteArray(MODB, 'Unknown')]);
                end;

                function wbByteColors(const aName: string = 'Color'): IwbValueDef;
                begin
                  Result := wbStruct(aName, [wbInteger('Red', itU8), wbInteger('Green', itU8)]);
                end;
                """);
            var sf1 = Path.Combine(folder.FullName, "wbDefinitionsSF1.pas");
            File.WriteAllText(sf1, """
                procedure DefineSF1;
                begin
                  var wbGenericModel :=
                    function(aRequired: Boolean = False): IwbRecordMemberDef
                    begin
                      Result :=
                        wbRStructSK([0], 'Model', [
                          wbString(MODL, 'Model FileName'),
                          wbArrayS(MOLM, 'Material Swaps', wbFormIDCk('Layered Material Swap', [LMSW]), -2),
                          wbByteArray(FLLD, 'Unknown'),
                          wbByteArray(MODC, 'Unknown'),
                          wbInteger(XFLG, 'Flags', itU8)
                        ], [], cpNormal, aRequired);
                    end;

                  wbRecord(STAT, 'Static', [wbGenericModel, wbStruct(DATA, 'Data', [wbByteColors('Tint')])]);
                end;
                """);

            var parser = DefinitionsFileParser.LoadWithCommon(sf1);

            var record = Assert.Single(parser.Records);
            var model = Assert.IsType<StructDef>(record.Members[0]);
            Assert.Equal(["MODL", "MOLM", "FLLD", "MODC", "XFLG"], model.Members.Select(m => m.Signature));
            Assert.Equal(-2, Assert.IsType<ArrayDef>(model.Members[1]).Count);
            var helperModel = Assert.IsType<StructDef>(CommonHelpers.TryBuild("wbGenericModel", []));
            Assert.Equal(["MODL", "MODB", "MODT", "MODS", "MODD"], helperModel.Members.Select(m => m.Signature));

            // CommonHelpers' wbByteColors (RGB + unused, 4 bytes) wins over Common's two-byte template.
            var tint = Assert.IsType<StructDef>(Assert.IsType<StructDef>(record.Members[1]).Members[0]);
            Assert.Equal(4, tint.Members.Count);
            Assert.IsType<UnusedDef>(tint.Members[3]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // ---- G6 / G6b (P5): wbRefRecord and procedure templates ----

    [Fact]
    public void InlineProcedureTemplate_InSf1sExactForm_InstantiatesItsRecords()
    {
        const string source = """
            procedure DefineSF1;
            begin
              var ReferenceRecord :=
                procedure(aSignature: TwbSignature; const aName: string)
                begin
                  {subrecords checked against Starfield.esm}
                  wbRefRecord(aSignature, aName,
                    wbFlags(wbFlagsList([
                      {0x00000400} 10, 'Persistent'
                    ])), [
                    wbEDID
                  ]);
                end;

              ReferenceRecord(PGRE, 'Placed Projectile');
              ReferenceRecord(PHZD, 'Placed Hazard');

              wbRefRecord(REFR, 'Placed Object', wbFlags(wbFlagsList([])), [wbEDID]);
            end;
            """;

        var parser = Sf1(source);

        Assert.Equal(["PGRE", "PHZD", "REFR"], parser.Records.Select(r => r.Signature));
        Assert.Equal(["Placed Projectile", "Placed Hazard", "Placed Object"], parser.Records.Select(r => r.Name));
        Assert.All(parser.Records, r => Assert.Equal("EDID", Assert.Single(r.Members).Signature));
        Assert.Equal(1, parser.Builder.Templates.ProcedureCount);
        // Near miss: HEAD reads neither form, so none of the three exists.
        Assert.Empty(Head(source).Records);
    }

    [Fact]
    public void TopLevelProcedureTemplate_InstantiatesItsRecords()
    {
        const string source = """
            procedure Ref2(aSignature: TwbSignature);
            begin
              wbRecord(aSignature, 'Placed', [wbEDID]);
            end;

            procedure DefineX;
            begin
              Ref2(PMIS);
            end;
            """;

        Assert.Equal("PMIS", Assert.Single(Sf1(source).Records).Signature);
        // Near miss: HEAD reads the template's own statement as a record named by the parameter.
        Assert.DoesNotContain(Head(source).Records, r => r.Signature == "PMIS");
    }

    // ---- G7 (P6): game conditionals ----

    [Fact]
    public void GameConditionals_TakeStarfieldsArm()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              IsSF1(wbFloat(AAAA, 'a'), wbInteger(AAAA, 'b', itU8)),
              IsFO4Plus(wbFloat(BBBB, 'c'), wbInteger(BBBB, 'd', itU8)),
              IfThen(wbIsStarfield, wbFloat(CCCC, 'e'), wbInteger(CCCC, 'f', itU8)),
              IsTES5(wbInteger(DDDD, 'g', itU8), wbFloat(DDDD, 'h')),
              IfThen(wbSimpleRecords, wbByteArray(EEEE, 'i'), wbFloat(EEEE, 'j'))
            ]);
            """;

        var members = Assert.Single(Sf1(source).Records).Members;

        Assert.All(members, m => Assert.Equal(PrimType.Float, Assert.IsType<FieldDef>(m).Type));
        Assert.Equal(["a", "c", "e", "h", "j"], members.Select(m => m.Name));
        // Near miss (P11): any other game lowers these as HEAD does, as unknown members.
        Assert.All(Assert.Single(Head(source).Records).Members, m => Assert.IsType<UnknownMemberDef>(m));
    }

    [Theory]
    [InlineData("wbIsStarfield", true)]
    [InlineData("wbIsOblivion or wbIsFallout3", false)]
    [InlineData("(wbGameMode > gmTES4R)", true)]
    [InlineData("wbGameMode < gmTES5", false)]
    [InlineData("wbGameMode > gmFNV", true)]
    [InlineData("wbIsFallout4 or wbIsFallout76", false)]
    [InlineData("wbSimpleRecords", false)]
    [InlineData("not wbIsStarfield", false)]
    [InlineData("wbGameMode >= gmSF1", true)]
    [InlineData("wbGameMode <> gmSF1", false)]
    public void ConditionEvaluator_DecidesStarfieldsConditions(string condition, bool expected)
    {
        var tokens = PascalLexer.Tokenize(condition, extended: true).Where(t => t.Kind != TokenKind.Eof).ToList();

        Assert.Equal(expected, PascalConditionEvaluator.Evaluate(tokens, "SF1"));
        Assert.Null(PascalConditionEvaluator.Evaluate(tokens, "FO4")); // only SF1 is modeled
    }

    [Theory]
    [InlineData("Assigned(SCTX)")]
    [InlineData("wbGetScriptObjFormat(ObjectUnion) = 0")]
    [InlineData("lCoord >= 0")]
    public void ConditionEvaluator_LeavesWhatItCannotDecideUnknown(string condition)
    {
        var tokens = PascalLexer.Tokenize(condition, extended: true).Where(t => t.Kind != TokenKind.Eof).ToList();

        Assert.Null(PascalConditionEvaluator.Evaluate(tokens, "SF1"));
    }

    // ---- G8 (P7): the member list is the last list holding members ----

    [Fact]
    public void TrailingIndexAndEmptyLists_AreNotMemberLists()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              wbRStruct('Object', [wbFloat(XNAM, 'a')], [2, 1, 0]),
              wbStruct(DATA, 'd', [wbFloat('a')], cpNormal, False, nil, -1, nil, nil, [])
            ]);
            """;

        var members = Assert.Single(Sf1(source).Records).Members;

        Assert.Equal("XNAM", Assert.Single(Assert.IsType<StructDef>(members[0]).Members).Signature);
        Assert.Single(Assert.IsType<StructDef>(members[1]).Members);
        var head = Assert.Single(Head(source).Records).Members;
        Assert.Equal(3, Assert.IsType<StructDef>(head[0]).Members.Count(m => m is UnknownMemberDef));
        Assert.Empty(Assert.IsType<StructDef>(head[1]).Members); // C3: HEAD's empty struct
    }

    // ---- G9 (P8): builders ----

    [Fact]
    public void Builders_LenStringGuidMarkerUnusedStructsRecursive()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              wbStruct(DATA, 'd', [wbLenString('Rule', 1), wbGUID('g'), wbRecursive('Struct', 3)]),
              wbLenString(ABCD, 'x'),
              wbMarker(MRKR),
              wbUnused(UNUS, 4),
              wbStructs(SSSS, 'S', 'e', [wbFloat('f')], 0),
              wbRStructs('Things', 'Thing', [wbFloat(TNAM, 't')])
            ]);
            """;

        var members = Assert.Single(Sf1(source).Records).Members;

        var data = Assert.IsType<StructDef>(members[0]);
        var rule = Assert.IsType<FieldDef>(data.Members[0]);
        Assert.Equal(PrimType.LenString, rule.Type);
        Assert.Equal(1, rule.LengthPrefix);
        var guid = Assert.IsType<FieldDef>(data.Members[1]);
        Assert.Equal(PrimType.ByteArray, guid.Type);
        Assert.Equal(16, guid.FixedSize);
        Assert.Equal("wbRecursive", Assert.IsType<UnknownMemberDef>(data.Members[2]).CallName);
        var signed = Assert.IsType<FieldDef>(members[1]);
        Assert.Equal("ABCD", signed.Signature);
        Assert.Equal(PrimType.LenString, signed.Type);
        Assert.Equal(4, signed.LengthPrefix);
        Assert.Equal("MRKR", Assert.IsType<EmptyDef>(members[2]).Signature);
        var unused = Assert.IsType<UnusedDef>(members[3]);
        Assert.Equal(("UNUS", 4), (unused.Signature, unused.Size));
        var structs = Assert.IsType<ArrayDef>(members[4]);
        Assert.Equal(("SSSS", 0), (structs.Signature, structs.Count));
        Assert.Equal("e", Assert.IsType<StructDef>(structs.Element).Name);
        var things = Assert.IsType<ArrayDef>(members[5]);
        Assert.Null(things.Signature);
        Assert.Equal("TNAM", Assert.Single(Assert.IsType<StructDef>(things.Element).Members).Signature);

        var head = Assert.Single(Head(source).Records).Members;
        Assert.IsType<UnknownMemberDef>(head[1]);
        Assert.Null(Assert.IsType<UnusedDef>(head[3]).Signature); // HEAD drops the signature
    }

    // ---- G10 (P9): bare builders ----

    [Fact]
    public void BareBuilders_TakeTheirDefaults()
    {
        const string source = "wbRecord(TEST, 'Test', [wbStruct(DATA, 's', [wbFloat, wbHalf])]);";

        var data = Assert.IsType<StructDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));

        Assert.Equal([PrimType.Float, PrimType.Half], data.Members.Select(m => Assert.IsType<FieldDef>(m).Type));
        var head = Assert.IsType<StructDef>(Assert.Single(Assert.Single(Head(source).Records).Members));
        Assert.All(head.Members, m => Assert.IsType<UnknownMemberDef>(m));
    }

    // ---- G11 (P10; C4): it-types ----

    [Fact]
    public void ItTypes_MatchTheClosedListIgnoringCase_NeverAPrefix()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              wbStruct(DATA, 'd', [wbInteger('Min Level', itu8)]),
              wbInteger(ITMC, 'Count', itU32),
              wbInteger(ITXT, 'Text', itU16)
            ]);
            """;

        var members = Assert.Single(Sf1(source).Records).Members;

        Assert.Equal(PrimType.U8,
            Assert.IsType<FieldDef>(Assert.Single(Assert.IsType<StructDef>(members[0]).Members)).Type);
        var count = Assert.IsType<FieldDef>(members[1]);
        Assert.Equal(("ITMC", PrimType.U32), (count.Signature, count.Type));
        var text = Assert.IsType<FieldDef>(members[2]);
        Assert.Equal(("ITXT", PrimType.U16), (text.Signature, text.Type));

        // Near misses: HEAD's case-sensitive match reads itu8 as U32 (the GRAS DNAM 41 / LCTN DATA 14 sizes), and a
        // case-insensitive PREFIX rule in IrBuilder.IsItType would take ITMC and ITXT for it-types and drop their
        // signatures, which the signature assertions on ITMC and ITXT above would catch.
        var head = Assert.Single(Head(source).Records).Members;
        Assert.Equal(PrimType.U32,
            Assert.IsType<FieldDef>(Assert.Single(Assert.IsType<StructDef>(head[0]).Members)).Type);
    }

    // ---- G12 (P10): counts ----

    [Fact]
    public void ArrayCounts_FollowXEdit()
    {
        const string source = """
            const
              csCount = 'Count';
            procedure DefineX;
            begin
              wbRecord(TEST, 'Test', [
                wbArray(AAAA, 'a', wbFloat('x')),
                wbArray(BBBB, 'b', wbFloat('x'), arcU16),
                wbStruct(CCCC, 'c', [
                  wbInteger(csCount, itU32),
                  wbArray('Items', wbFloat('x')).SetCountPath(csCount, True)
                ]),
                wbArray(TIFL, 'Topic Info List', wbFormIDCk('Topic', [INFO])).SetCountPathOnValue(TIFC, False)
              ]);
            end;
            """;

        var members = Assert.Single(Sf1(source).Records).Members;

        Assert.Equal(0, Assert.IsType<ArrayDef>(members[0]).Count);
        Assert.Equal(-2, Assert.IsType<ArrayDef>(members[1]).Count);
        var counted = Assert.IsType<StructDef>(members[2]);
        Assert.Equal("Count", Assert.IsType<FieldDef>(counted.Members[0]).Name);
        Assert.Equal("Count", Assert.IsType<ArrayDef>(counted.Members[1]).CountRef);
        var topics = Assert.IsType<ArrayDef>(members[3]);
        Assert.Equal((0, (string?)null), (topics.Count, topics.CountRef)); // SetCountPathOnValue is not a count path

        var head = Assert.Single(Head(source).Records).Members;
        Assert.Equal(-1, Assert.IsType<ArrayDef>(head[0]).Count);
        Assert.Equal(-1, Assert.IsType<ArrayDef>(head[1]).Count);
        Assert.Null(Assert.IsType<ArrayDef>(Assert.IsType<StructDef>(head[2]).Members[1]).CountRef);
    }

    // ---- G13 (P10): aOptionalFromElement ----

    [Fact]
    public void OptionalFromElement_CountsAfterTheMemberList_AndShiftsAfterAnElementMap()
    {
        const string plain =
            "wbStruct(DNAM, 'd', [wbFloat('a'), wbFloat('b'), wbFloat('c'), wbFloat('d')], cpNormal, False, nil, 2)";
        const string mapped =
            "wbStructSK(ENAM, [0], 'e', [wbFloat('a'), wbFloat('b')], [0, 1], cpNormal, False, nil, 1)";
        var source = $"wbRecord(TEST, 'Test', [{plain}, {mapped}]);";

        var members = Assert.Single(Sf1(source).Records).Members;

        Assert.Equal(2, Assert.IsType<StructDef>(members[0]).OptionalFromElement);
        var withMap = Assert.IsType<StructDef>(members[1]);
        Assert.Equal(1, withMap.OptionalFromElement);
        Assert.Equal(2, withMap.Members.Count);
        // Near miss: unshifted, the position after the member list holds nil, which is no optional index.
        var call = Assert.IsType<WbCall>(WbExprParser.Parse(mapped, extended: true));
        Assert.IsType<WbNil>(call.Args[3 + 4]);
        Assert.Null(Assert.IsType<StructDef>(Assert.Single(Head(source).Records).Members[0]).OptionalFromElement);
    }

    // ---- G14: wbRUnion ----

    [Fact]
    public void RUnion_IsDecidedBySignature()
    {
        const string source = """
            wbRecord(TEST, 'Test', [
              wbRUnion('Component Data', [
                wbRStruct('A', [wbString(ANAM, 'a')]),
                wbRStruct('K', [wbArray(KWDA, 'k', wbFormID('kw'))])
              ])
            ]);
            """;

        var union = Assert.IsType<UnionDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));

        Assert.Equal("wbRUnionBySignature", union.DeciderName);
        Assert.Equal(2, union.Variants.Count);
        var head = Assert.IsType<UnionDef>(Assert.Single(Assert.Single(Head(source).Records).Members));
        Assert.Equal("<unknown-decider>", head.DeciderName);
    }

    // ---- G15 (C15): IsFO4Plus for Starfield ----

    [Theory]
    [InlineData("SF1", true)]
    [InlineData("TES5", false)]
    public void LoadWithCommon_SetsTheGameAndIsFo4PlusFromTheFileName(string suffix, bool fo4Plus)
    {
        var folder = Directory.CreateTempSubdirectory("sf1-fo4plus-");
        try
        {
            var path = Path.Combine(folder.FullName, $"wbDefinitions{suffix}.pas");
            File.WriteAllText(path, "wbRecord(LVLI, 'Leveled Item', [wbLeveledListEntry('Reference', [STAT])]);");

            var parser = DefinitionsFileParser.LoadWithCommon(path);

            Assert.Equal(suffix, parser.Builder.Game);
            Assert.Equal(fo4Plus, parser.Builder.IsFo4Plus);
            var entry = Assert.IsType<StructDef>(Assert.Single(Assert.Single(parser.Records).Members));
            var tail = entry.Members.Skip(4).ToList();
            if (fo4Plus)
            {
                Assert.Equal("Chance None", Assert.IsType<FieldDef>(tail[0]).Name);
                Assert.Equal(1, Assert.IsType<UnusedDef>(tail[1]).Size);
            }
            else
            {
                Assert.Equal(2, Assert.IsType<UnusedDef>(Assert.Single(tail)).Size);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // ---- G16: emitter ----

    [Fact]
    public void Emitter_WritesLengthPrefixAndOptionalFromElement()
    {
        var record = new RecordDef("TEST",
        [
            new FieldDef(PrimType.LenString) { Signature = "RULE", Name = "r", LengthPrefix = 2 },
            new StructDef([new FieldDef(PrimType.Float) { Name = "a" }])
                { Signature = "DATA", Name = "d", OptionalFromElement = 1 },
            new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "e" }
        ]);

        var cs = SchemaEmitter.EmitGame("StarfieldSchema", [record]);

        Assert.Contains("new FieldDef(PrimType.LenString) { Signature = \"RULE\", Name = \"r\", LengthPrefix = 2 }", cs,
            StringComparison.Ordinal);
        Assert.Contains(") { Signature = \"DATA\", Name = \"d\", OptionalFromElement = 1 }", cs,
            StringComparison.Ordinal);
        // Near miss: a member without either property emits neither (the committed games' output is unchanged).
        Assert.Contains("new FieldDef(PrimType.ZString) { Signature = \"EDID\", Name = \"e\" }", cs,
            StringComparison.Ordinal);
        Assert.Equal(1, cs.Split("LengthPrefix").Length - 1);
        Assert.Equal(1, cs.Split("OptionalFromElement").Length - 1);
    }

    // ---- G17 (P4): only Iwb...Def functions are templates; the line-broken form is read ----

    [Fact]
    public void TemplateFilter_KeepsDecidersAndCallbacksByName()
    {
        const string source = """
            function wbDeciderX(aBasePtr: Pointer; aEndPtr: Pointer; const aElement: IwbElement): Integer;
            begin
              Result := 0;
            end;

            procedure DefineX;
            begin
              var wbLinks: TwbLinksToCallback :=
                function(const aElement: IwbElement): IwbElement
                begin
                  Result := nil;
                end;

              var wbBaz :=
                function(aName: string = 'Baz'): IwbValueDef
                begin
                  Result := wbFloat(aName);
                end;

              wbRecord(TEST, 'Test', [
                wbUnion(DATA, 'u', wbDeciderX, [wbFloat('a'), wbInteger('b', itU32)]),
                wbBaz('Q')
              ]);
            end;
            """;

        var parser = Sf1(source);
        var members = Assert.Single(parser.Records).Members;

        Assert.Equal("wbDeciderX", Assert.IsType<UnionDef>(members[0]).DeciderName);
        var baz = Assert.IsType<FieldDef>(members[1]);
        Assert.Equal((PrimType.Float, "Q"), (baz.Type, baz.Name));
        Assert.False(parser.Builder.Templates.HasFunction("wbDeciderX", fromGameFile: true));
        Assert.False(parser.Builder.Templates.HasFunction("wbLinks", fromGameFile: true));
        Assert.True(parser.Builder.Templates.HasFunction("wbBaz", fromGameFile: true));
        // Near misses: a table that took every function would expand the decider (an Integer function), and HEAD
        // reads the line-broken template as an unknown member.
        Assert.False(PascalTemplateTable.IsTemplateResultType("Integer"));
        Assert.False(PascalTemplateTable.IsTemplateResultType("IwbElement"));
        Assert.True(PascalTemplateTable.IsTemplateResultType("IwbValueDef"));
        Assert.Equal("wbBaz", Assert.IsType<UnknownMemberDef>(Assert.Single(Head(source).Records).Members[1]).CallName);
    }

    [Theory]
    [InlineData("wbRStruct('Master File', [wbStringForward(MAST, 'FileName')], [ONAM])")]
    [InlineData("wbRStructSK([0], 'Master File', [wbStringForward(MAST, 'FileName')], [ONAM])")]
    [InlineData("wbRStructExSK([0], [0], 'Master File', [wbStringForward(MAST, 'FileName')], [ONAM])")]
    public void RecordStruct_SkipSignaturesDoNotReplaceItsMembers(string structure)
    {
        // Real TES4/Master Files uses the first form. ONAM is a following-subrecord skip signature,
        // not a field: taking the last identifier list loses the MAST filename entirely.
        var source = $"wbRecord(TES4, 'Header', [wbRArray('Master Files', {structure})]);";
        var array = Assert.IsType<ArrayDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));
        var master = Assert.IsType<StructDef>(array.Element);
        var filename = Assert.IsType<FieldDef>(Assert.Single(master.Members));

        Assert.Equal("Master File", master.Name);
        Assert.Equal(("MAST", "FileName", PrimType.ZString), (filename.Signature, filename.Name, filename.Type));
        var oldArray = Assert.IsType<ArrayDef>(Assert.Single(Assert.Single(Head(source).Records).Members));
        var oldMaster = Assert.IsType<StructDef>(oldArray.Element);
        Assert.Equal("ONAM", Assert.IsType<UnknownMemberDef>(Assert.Single(oldMaster.Members)).CallName);
    }

    [Theory]
    [InlineData("Nil")]
    [InlineData("NIL")]
    [InlineData("nIl")]
    public void Starfield_NilInSelectedGameArmDoesNotInventAField(string nil)
    {
        // Common's WRLD/MNAM supplies IsTES5(Camera Data, Nil). Starfield has only the preceding field.
        var source = $"wbRecord(WRLD, 'World', [wbStruct(MNAM, 'World Map Data', " +
                     $"[wbFloat('Width'), IsTES5(wbFloat('Camera Data'), {nil})])]);";
        var map = Assert.IsType<StructDef>(Assert.Single(Assert.Single(Sf1(source).Records).Members));

        Assert.Equal("Width", Assert.IsType<FieldDef>(Assert.Single(map.Members)).Name);
        Assert.IsType<WbNil>(WbExprParser.Parse(nil, extended: true));
        Assert.Equal(nil, Assert.IsType<WbIdent>(WbExprParser.Parse(nil)).Name);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    public void Starfield_BooleanLiteralsAreCaseInsensitiveOnlyInExtendedDialect(string literal, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<WbBool>(WbExprParser.Parse(literal, extended: true)).Value);
        Assert.Equal(literal, Assert.IsType<WbIdent>(WbExprParser.Parse(literal)).Name);
    }

    [Fact]
    public void RecursiveCoverage_OnlyExemptsRecursiveMembersInsideVmad()
    {
        var record = new RecordDef("TEST",
        [
            new StructDef([
                new ArrayDef(new UnionDef("decider", [
                    new UnknownMemberDef("wbRecursive"),
                    new UnknownMemberDef("wbUnexpected")]))
            ]) { Signature = "VMAD" },
            new ArrayDef(new StructDef([new UnknownMemberDef("wbRecursive")])) { Signature = "DATA" }
        ]);

        var unknown = SchemaCoverage.FindUnknownMembers(record, allowOpaqueVmad: true).ToList();

        Assert.Equal(3, unknown.Count);
        Assert.StartsWith("TEST/VMAD/", Assert.Single(unknown.Where(item => item.DocumentedOpaque)).Path,
            StringComparison.Ordinal);
        Assert.Equal(["wbUnexpected", "wbRecursive"],
            unknown.Where(item => !item.DocumentedOpaque).Select(item => item.Member.CallName));
        Assert.All(SchemaCoverage.FindUnknownMembers(record), item => Assert.False(item.DocumentedOpaque));
    }

    private static DefinitionsFileParser Sf1(string source)
    {
        var parser = new DefinitionsFileParser();
        parser.Builder.Game = "SF1";
        parser.Builder.IsFo4Plus = true;
        parser.Builder.ParsingGameFile = true;
        parser.ParseFile(source);
        return parser;
    }

    private static DefinitionsFileParser Head(string source)
    {
        var parser = new DefinitionsFileParser();
        parser.ParseFile(source);
        return parser;
    }
}
