using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     SF-SCHEMA decoder rules R-D1 to R-D8 and the gate R-G1 (S1 to S8 of the design). Each case decodes a hand-written
///     <see cref="RecordDef" /> (or the generated schema for gated-record regressions) as Starfield at form version 581 with
///     a diagnostics sink, and asserts the tree, the diagnostics and the near miss: the same bytes through HEAD's walk
///     (game Fallout 4, which R-D9 keeps byte for byte) or the wrong rule the Starfield rule replaces.
/// </summary>
public class StarfieldSchemaDecoderTests
{
    private const ushort FormVersion = 581;

    // ---- S1: a signed array holds all its elements (R-D1; C10, D1, D2) ----

    [Fact]
    public void SignedArray_HoldsEveryElementOfItsSubrecord()
    {
        var schema = new RecordDef("LCTN",
        [
            new ArrayDef(new FormIdDef { Name = "Keyword" }) { Signature = "KWDA", Name = "Keywords", Count = 0 }
        ]);
        RawSubrecord[] subrecords = [new("KWDA", Le(0xA001, 0xA002, 0xA003))];
        var diagnostics = new SchemaDecodeDiagnostics();

        var keywords = Assert.Single(Starfield(schema, subrecords, diagnostics));

        Assert.Equal("3 item(s)", keywords.Value);
        Assert.Equal([0xA001u, 0xA002u, 0xA003u], keywords.Children.Select(c => c.FormId!.Value));
        Assert.Empty(diagnostics.Entries);
        // Near miss and R-D9 pin: HEAD's walk reads one element per subrecord.
        var head = Assert.Single(Fallout4(schema, subrecords));
        Assert.Equal(0xA001u, Assert.Single(head.Children).FormId);
    }

    // ---- S2: inline arrays (R-D2) ----

    [Fact]
    public void InlineArrays_HonorSiblingCountsPrefixesAndTheEnd()
    {
        var schema = new RecordDef("TEST",
        [
            new StructDef(
            [
                new FieldDef(PrimType.U16) { Name = "Count" },
                new ArrayDef(new FieldDef(PrimType.Float) { Name = "Value" }) { Name = "Values", CountRef = "Count" }
            ]) { Signature = "CNTR" },
            new StructDef([new ArrayDef(new FieldDef(PrimType.Float) { Name = "Value" }) { Name = "U16", Count = -2 }])
                { Signature = "PRE2" },
            new StructDef([new ArrayDef(new FieldDef(PrimType.U8) { Name = "Byte" }) { Name = "U8", Count = -4 }])
                { Signature = "PRE1" },
            new StructDef(
            [
                new FieldDef(PrimType.U32) { Name = "Head" },
                new ArrayDef(new FieldDef(PrimType.Float) { Name = "Value" }) { Name = "Rest", Count = 0 }
            ]) { Signature = "REST" }
        ]);
        RawSubrecord[] subrecords =
        [
            new("CNTR", [.. U16(2), .. F32(1.5f), .. F32(2.5f)]),
            new("PRE2", [.. U16(3), .. F32(1f), .. F32(2f), .. F32(3f)]),
            new("PRE1", [1, 0x7F]),
            new("REST", [.. Le(9), .. F32(4f), .. F32(5f)])
        ];
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema, subrecords, diagnostics);

        Assert.Equal(["1.5", "2.5"], Child(nodes[0], "Values").Children.Select(c => c.Value));
        Assert.Equal(3, Child(nodes[1], "U16").Children.Count);
        Assert.Equal("127", Assert.Single(Child(nodes[2], "U8").Children).Value);
        Assert.Equal(["4", "5"], Child(nodes[3], "Rest").Children.Select(c => c.Value));
        Assert.Empty(diagnostics.Entries);

        // Near misses: a sibling count of 3 over 8 bytes is truncated; HEAD keeps the counted array as one raw tail.
        var short3 = new SchemaDecodeDiagnostics();
        Starfield(schema, [new RawSubrecord("CNTR", [.. U16(3), .. F32(1.5f), .. F32(2.5f)])], short3);
        Assert.Equal(1, short3.Count(SchemaDecodeIssue.Truncated));
        var head = Assert.Single(Fallout4(schema, [subrecords[0]]));
        Assert.True(Child(head, "Values").IsRaw);
    }

    // ---- S3: length-prefixed strings (R-D3) ----

    [Fact]
    public void LenStrings_ReadTheirPrefix()
    {
        var schema = new RecordDef("TEST",
        [
            new FieldDef(PrimType.LenString) { Signature = "LEN1", Name = "One", LengthPrefix = 1 },
            new FieldDef(PrimType.LenString) { Signature = "LEN2", Name = "Two", LengthPrefix = 2 },
            new FieldDef(PrimType.LenString) { Signature = "LEN4", Name = "Four", LengthPrefix = 4 }
        ]);
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema,
        [
            new RawSubrecord("LEN1", [4, .. Ascii("Rule")]),
            new RawSubrecord("LEN2", [3, 0, .. Ascii("abc")]),
            new RawSubrecord("LEN4", [2, 0, 0, 0, .. Ascii("hi")])
        ], diagnostics);

        Assert.Equal(["Rule", "abc", "hi"], nodes.Select(n => n.Value));
        Assert.Empty(diagnostics.Entries);

        // Near misses: a prefix of 9 over 3 bytes, and a 2-byte-prefix payload read with a 4-byte prefix, are truncated.
        var truncated = new SchemaDecodeDiagnostics();
        Starfield(schema, [new RawSubrecord("LEN1", [9, .. Ascii("abc")]), new RawSubrecord("LEN4", [3, 0, .. Ascii("abc")])],
            truncated);
        Assert.Equal(2, truncated.Count(SchemaDecodeIssue.Truncated));
    }

    // ---- SF-VMAD-WALK: a VMAD is read by VmadReader, never by xEdit's generated struct ----

    [Fact]
    public void Vmad_IsReadByTheVmadReader_AndCountsItsScriptsAndFragments()
    {
        var schema = StarfieldSchema.Records.First(record => record.Signature == "TMLM");
        var head = new VmadTestBytes().Header(6, 2, 1).Script("S", 0, 0);
        var shown = head.ToArray().Length;
        var vmad = head.SByte(2).Script("Fragments:Terminals:TERM_X", 0, 0).UInt16(1).UInt32(1).SByte(1)
            .Str("Fragments:Terminals:TERM_X").Str("Fragment_TerminalMenu_01").ToArray();
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema, [new RawSubrecord("EDID", Z("Menu")), new RawSubrecord("VMAD", vmad)],
            diagnostics);

        var node = Assert.Single(nodes, n => n.Signature == "VMAD");
        Assert.Equal("1 script(s), 1 fragment(s)", node.Value);
        Assert.Equal("S", Assert.Single(node.Children).Value);
        Assert.DoesNotContain(diagnostics.Entries, e => e.Key.Issue is SchemaDecodeIssue.Unmatched or
            SchemaDecodeIssue.Leftover or SchemaDecodeIssue.Truncated);

        // Near miss: one byte short, the reader stops in the fragment block, which it drops whole: Leftover by every
        // byte after the script, and the subrecord shown raw.
        var cut = new SchemaDecodeDiagnostics();
        var raw = Assert.Single(Starfield(schema,
                [new RawSubrecord("EDID", Z("Menu")), new RawSubrecord("VMAD", vmad[..^1])], cut),
            n => n.Signature == "VMAD");
        Assert.True(raw.IsRaw);
        Assert.Equal(vmad.Length - 1 - shown,
            cut.Entries.Single(e => e.Key.Issue == SchemaDecodeIssue.Leftover && e.Key.Path == "VMAD").Value.Bytes);
    }

    // ---- S4: component blocks (R-D4; C9) ----

    [Fact]
    public void ComponentBlocks_PickTheirVariantBySignature_AndTheirDataArmByName()
    {
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(ComponentRecord(),
        [
            new RawSubrecord("EDID", Z("Sol")),
            new RawSubrecord("BFCB", Z("BGSOrbitedDataComponent_Component")),
            new RawSubrecord("DATA", Orbited(9.80665)),
            new RawSubrecord("BFCE", []),
            new RawSubrecord("BFCB", Z("BGSKeywordForm_Component")),
            new RawSubrecord("KWDA", Le(0x1286, 0x1287)),
            new RawSubrecord("BFCE", []),
            new RawSubrecord("DATA", Le(42))
        ], diagnostics);

        var components = nodes[1];
        Assert.Equal("2 item(s)", components.Value);
        Assert.Equal("9.80665", Find(components.Children[0], "Gravity Well").Value);
        Assert.Equal([0x1286u, 0x1287u], Find(components.Children[1], "Keywords").Children.Select(c => c.FormId!.Value));
        Assert.Equal("42", Assert.Single(nodes[2].Children).Value);
        Assert.Equal(3, nodes.Count);
        Assert.Empty(diagnostics.Entries);

        // Near miss 1: the same 20 bytes in the Star arm (arm 1, the .pas comment numbering's off-by-one) do not fit.
        var wrongArm = new SchemaDecodeDiagnostics();
        Starfield(ComponentRecord(),
        [
            new RawSubrecord("BFCB", Z("BGSStarDataComponent_Component")),
            new RawSubrecord("DATA", Orbited(9.80665)),
            new RawSubrecord("BFCE", [])
        ], wrongArm);
        Assert.True(wrongArm.Count(SchemaDecodeIssue.Truncated) > 0);

        // Near miss 2: an unknown name takes arm 0, the opaque bytes.
        var unknownName = new SchemaDecodeDiagnostics();
        Starfield(ComponentRecord(),
        [
            new RawSubrecord("BFCB", Z("SomethingElse_Component")),
            new RawSubrecord("DATA", Orbited(1.0)),
            new RawSubrecord("BFCE", [])
        ], unknownName);
        Assert.Equal(1, unknownName.Count(SchemaDecodeIssue.Opaque));
        Assert.Equal(0, unknownName.Count(SchemaDecodeIssue.Truncated) + unknownName.Count(SchemaDecodeIssue.Leftover));

        // Near miss 3: HEAD's walk binds the component's DATA to the record's DATA (two top-level DATA nodes).
        var head = Fallout4(ComponentRecord(),
        [
            new RawSubrecord("BFCB", Z("BGSOrbitedDataComponent_Component")),
            new RawSubrecord("DATA", Orbited(9.80665)),
            new RawSubrecord("BFCE", []),
            new RawSubrecord("DATA", Le(42))
        ]);
        Assert.Equal(2, head.Count(n => n.Signature == "DATA"));
    }

    [Fact]
    public void IncompleteComponent_ReportsAnEarlierMemberBeforeItsEndMarker()
    {
        var diagnostics = new SchemaDecodeDiagnostics();
        var nodes = Starfield(ComponentRecord(),
        [
            new RawSubrecord("BFCB", Z("BGSOrbitedDataComponent_Component")),
            new RawSubrecord("DATA", Orbited(9.80665)),
            new RawSubrecord("DATA", Le(42))
        ], diagnostics);

        // BFCE is still outstanding: this is an early group exit, not a completed component.
        Assert.Equal(2, nodes.Count);
        var component = Assert.Single(nodes[0].Children);
        Assert.Equal("9.80665", Find(component, "Gravity Well").Value);
        Assert.DoesNotContain(component.Children, child => child.Signature == "BFCE");
        Assert.Equal("42", Assert.Single(nodes[1].Children).Value);
        var issue = Assert.Single(diagnostics.Entries);
        Assert.Equal(("STDT", @"Component\DATA", SchemaDecodeIssue.GroupEnded), issue.Key);
        Assert.Equal(new SchemaDecodeDiagnostics.Entry(1, 0), issue.Value);
    }

    [Fact]
    public void GroupEndingInARepeatingMember_KeepsEveryRepeatedSubrecord()
    {
        var schema = new RecordDef("TEST",
        [
            new StructDef(
            [
                new FieldDef(PrimType.U32) { Signature = "HEAD", Name = "Header" },
                new ArrayDef(new FieldDef(PrimType.U32) { Signature = "DATA", Name = "Value" })
                    { Name = "Values" }
            ]) { Name = "Group" },
            new FieldDef(PrimType.U32) { Signature = "TAIL", Name = "Tail" }
        ]);
        var diagnostics = new SchemaDecodeDiagnostics();
        var nodes = Starfield(schema,
        [
            new RawSubrecord("HEAD", Le(7)),
            new RawSubrecord("DATA", Le(11)),
            new RawSubrecord("DATA", Le(13)),
            new RawSubrecord("TAIL", Le(17))
        ], diagnostics);

        Assert.Equal(2, nodes.Count);
        Assert.Equal("7", nodes[0].Children[0].Value);
        var values = nodes[0].Children[1];
        Assert.Equal("2 item(s)", values.Value);
        Assert.Equal(["11", "13"], values.Children.Select(child => child.Value));
        Assert.Equal("17", nodes[1].Value);
        Assert.Empty(diagnostics.Entries);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void GeneratedGameplayOption_SelectsItsDataLayoutFromTnam(byte selector)
    {
        var schema = Assert.Single(StarfieldSchema.Records, record => record.Signature == "GPOF");
        var diagnostics = new SchemaDecodeDiagnostics();
        RawSubrecord[] input = selector == 0
            ? [new("TNAM", [0]), new("VNAM", [1]), new("WNAM", [0])]
            : [new("TNAM", [1]), new("VNAM", F32(1.25f)), new("WNAM", F32(-2.5f)),
                new("GPOD", [.. F32(-3f), .. F32(4f), .. F32(0.25f)])];

        var group = Assert.Single(Starfield(schema, input, diagnostics));
        var selected = group.Children[1];
        Assert.Equal(selector == 0 ? "Bool Data" : "Float Data", selected.Label);
        if (selector == 0)
        {
            Assert.Equal(1L, selected.Children[0].RawValue);
            Assert.Equal(0L, selected.Children[1].RawValue);
        }
        else
        {
            Assert.Equal("1.25", selected.Children[0].Value);
            Assert.Equal("-2.5", selected.Children[1].Value);
            Assert.Equal("-3", Find(selected, "Min").Value);
            Assert.Equal("4", Find(selected, "Max").Value);
            Assert.Equal("0.25", Find(selected, "Step").Value);
        }

        Assert.Empty(diagnostics.Entries);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(255)]
    public void GeneratedGameplayOption_DoesNotGuessMissingOrUnknownSelector(int selector)
    {
        var schema = Assert.Single(StarfieldSchema.Records, record => record.Signature == "GPOF");
        var input = new List<RawSubrecord>();
        if (selector >= 0)
        {
            input.Add(new RawSubrecord("TNAM", [(byte)selector]));
        }

        input.Add(new RawSubrecord("VNAM", F32(1.25f)));
        input.Add(new RawSubrecord("WNAM", F32(-2.5f)));
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema, input, diagnostics);

        Assert.Equal(2, diagnostics.Count(SchemaDecodeIssue.Unmatched));
        Assert.Equal(["VNAM", "WNAM"], nodes.Where(node => node.Signature is "VNAM" or "WNAM")
            .Select(node => node.Signature));
        Assert.All(nodes.Where(node => node.Signature is "VNAM" or "WNAM"),
            node => Assert.Equal("<4 bytes>", node.Value));
    }

    [Theory]
    [InlineData(0, SchemaDecodeIssue.Leftover)]
    [InlineData(1, SchemaDecodeIssue.Truncated)]
    public void GeneratedGameplayOption_ContradictoryPayloadDoesNotOverrideSelector(byte selector,
        SchemaDecodeIssue expectedIssue)
    {
        var schema = Assert.Single(StarfieldSchema.Records, record => record.Signature == "GPOF");
        var diagnostics = new SchemaDecodeDiagnostics();
        var data = selector == 0 ? F32(1f) : new byte[] { 1 };

        Starfield(schema,
        [new("TNAM", [selector]), new("VNAM", data), new("WNAM", data)], diagnostics);

        Assert.Equal(2, diagnostics.Count(expectedIssue));
    }

    [Fact]
    public void GeneratedGameplayOption_DoesNotSelectByLabelsInAnotherRecord()
    {
        var schema = Assert.Single(StarfieldSchema.Records, record => record.Signature == "GPOF")
            with { Signature = "TEST" };
        var diagnostics = new SchemaDecodeDiagnostics();

        Starfield(schema,
        [new("TNAM", [1]), new("VNAM", F32(1.25f)), new("WNAM", F32(-2.5f))], diagnostics);

        Assert.Equal(2, diagnostics.Count(SchemaDecodeIssue.Leftover));
    }

    [Fact]
    public void GeneratedEchoGroups_StartAtEitherMarker_AndLeaveTheOuterDescriptionOutside()
    {
        var schema = Assert.Single(StarfieldSchema.Records, record => record.Signature == "SECH");
        var diagnostics = new SchemaDecodeDiagnostics();
        var nodes = Starfield(schema,
        [
            new("NNAM", Z("outer before")),
            new("ECHO", []), new("ANAM", Le(3)), new("BNAM", F32(1.25f)),
            new("NNAM", Z("echo")), new("ECHE", []),
            new("ECHD", []), new("ANAM", Le(4)), new("BNAM", F32(2.5f)),
            new("NNAM", Z("default echo")), new("ECHE", []),
            new("NNAM", Z("outer after"))
        ], diagnostics);

        Assert.Equal(3, nodes.Count);
        Assert.Equal("outer before", nodes[0].Value);
        var echoes = nodes[1];
        Assert.Equal("2 item(s)", echoes.Value);
        Assert.Equal(["ECHO", "ECHD"], echoes.Children.Select(echo => echo.Children[0].Signature));
        Assert.Equal(["3", "4"], echoes.Children.Select(echo => Find(echo, "Voice Count").Value));
        Assert.Equal(["1.25", "2.5"], echoes.Children.Select(echo => Find(echo, "Duration").Value));
        Assert.Equal(["echo", "default echo"], echoes.Children.Select(echo => Find(echo, "Description").Value));
        Assert.All(echoes.Children, echo => Assert.Equal("ECHE", echo.Children[^1].Signature));
        Assert.Equal("outer after", nodes[2].Value);
        var issue = Assert.Single(diagnostics.Entries);
        Assert.Equal(("SECH", "NNAM", SchemaDecodeIssue.OutOfOrder), issue.Key);
        Assert.Equal(new SchemaDecodeDiagnostics.Entry(1, Z("outer after").Length), issue.Value);
    }

    // ---- S5: order-aware matching (R-D5; D4) ----

    [Fact]
    public void Members_MatchInRecordOrder_WithAnOutOfOrderFallback()
    {
        var schema = new RecordDef("LENS",
        [
            new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID" },
            new FieldDef(PrimType.Float) { Signature = "DNAM", Name = "Fade Distance Radius Scale" },
            new FieldDef(PrimType.U32) { Signature = "LFSP", Name = "Count" },
            new ArrayDef(new StructDef(
            [
                new FieldDef(PrimType.ZString) { Signature = "DNAM", Name = "Sprite ID" },
                new FieldDef(PrimType.ZString) { Signature = "FNAM", Name = "Texture" }
            ]) { Name = "Sprite" }) { Name = "Lens Flare Sprites" },
            new FieldDef(PrimType.U32) { Signature = "XNAM", Name = "Tail" }
        ]);
        RawSubrecord[] subrecords =
        [
            new("EDID", Z("Lens")),
            new("DNAM", F32(1f)),
            new("LFSP", Le(1)),
            new("DNAM", Z("flare01")),
            new("FNAM", Z("tex.dds"))
        ];
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema, subrecords, diagnostics);

        Assert.Equal("1", nodes[1].Value);
        Assert.Equal("flare01", Find(nodes[3], "Sprite ID").Value);
        Assert.Empty(diagnostics.Entries);

        // A stray DNAM after a later member: the record-level fallback binds it to the first DNAM, counted OutOfOrder.
        var stray = new SchemaDecodeDiagnostics();
        var strayNodes = Starfield(schema, [.. subrecords, new RawSubrecord("XNAM", Le(7)), new RawSubrecord("DNAM", F32(2f))],
            stray);
        Assert.Equal("2", strayNodes[^1].Value);
        Assert.Equal(1, stray.Count(SchemaDecodeIssue.OutOfOrder));
        Assert.Equal(0, stray.Count(SchemaDecodeIssue.Leftover));

        // Near miss: HEAD's first-member map reads the sprite's DNAM as the record's float, bytes left over.
        var head = Fallout4(schema, subrecords);
        Assert.Equal(2, head.Count(n => n.Label == "Fade Distance Radius Scale"));
    }

    // ---- S5b: two consecutive signed arrays (R-D1 with R-D5) ----

    [Fact]
    public void ASecondSignedArraySubrecord_IsNotMergedIntoTheFirst()
    {
        var schema = new RecordDef("TEST",
        [
            new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID" },
            new FieldDef(PrimType.U32) { Signature = "KSIZ", Name = "Keyword Count" },
            new ArrayDef(new FormIdDef { Name = "Keyword" }) { Signature = "KWDA", Name = "Keywords", Count = 0 },
            new FieldDef(PrimType.Float) { Signature = "DATA", Name = "Data" }
        ]);
        RawSubrecord[] subrecords =
        [
            new("EDID", Z("Kw")), new("KSIZ", Le(3)), new("KWDA", Le(1, 2)), new("KWDA", Le(3)), new("DATA", F32(1f))
        ];
        var diagnostics = new SchemaDecodeDiagnostics();

        var nodes = Starfield(schema, subrecords, diagnostics);

        Assert.Equal(["Editor ID", "Keyword Count", "Keywords", "Keywords", "Data"], nodes.Select(n => n.Label));
        Assert.Equal(2, nodes[2].Children.Count);
        Assert.Single(nodes[3].Children);
        Assert.Equal(1, diagnostics.Count(SchemaDecodeIssue.OutOfOrder)); // not treated as repeating at the cursor
        Assert.Equal(0, diagnostics.Count(SchemaDecodeIssue.Unmatched));
        // Near miss: HEAD reads one element per KWDA and counts nothing.
        var head = Fallout4(schema, subrecords);
        Assert.Equal(2, head[2].Children.Count); // HEAD's array node holds one element per subrecord
    }

    // ---- S6: GMST DATA (R-D6; C12) ----

    [Theory]
    [InlineData("fJumpHeight", new byte[] { 0x00, 0x00, 0x80, 0x3F }, "1")]
    [InlineData("iCount", new byte[] { 0xFB, 0xFF, 0xFF, 0xFF }, "-5")]
    [InlineData("uMask", new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, "4294967295")]
    [InlineData("bFlag", new byte[] { 0x01, 0x00, 0x00, 0x00 }, "True (1)")]
    [InlineData("sName", new byte[] { 0x10, 0x00, 0x00, 0x00 }, "Hello")]
    [InlineData("xOther", new byte[] { 0xFB, 0xFF, 0xFF, 0xFF }, "-5")]
    [InlineData("FJump", new byte[] { 0x00, 0x00, 0x80, 0x3F }, "1065353216")] // case-sensitive: arm 1, not Float
    [InlineData("", new byte[] { 0xFB, 0xFF, 0xFF, 0xFF }, "-5")]
    public void GmstData_TakesItsArmByTheEditorIdPrefix(string editorId, byte[] data, string expected)
    {
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string> { [0x10] = "Hello" },
            new Dictionary<uint, string>(), new Dictionary<uint, string>(), false);
        RawSubrecord[] subrecords = editorId.Length == 0
            ? [new RawSubrecord("DATA", data)]
            : [new RawSubrecord("EDID", Z(editorId)), new RawSubrecord("DATA", data)];

        var nodes = SchemaRecordDecoder.Decode(Gmst(), subrecords, game: BethesdaGame.Starfield,
            formVersion: FormVersion, localizedStrings: tables);

        var value = Assert.Single(nodes, n => n.Signature == "DATA");
        Assert.Equal(expected, value.Value);
        Assert.Equal("Value", value.Label);
        LStringKind? expectedTable = editorId.StartsWith('s') ? LStringKind.Strings : null;
        Assert.Equal(expectedTable, value.StringTable);
        // Near miss: HEAD keeps the decider-chosen union raw, as Oblivion still does (Fallout 4 and Fallout 76 take
        // their own decider since VIEWS-FO4-REST, Skyrim since SK-VIEWS-2: Fallout4GameSettingDecodeTests,
        // SkyrimGameSettingDecodeTests).
        var oblivion = SchemaRecordDecoder.Decode(Gmst(), subrecords, game: BethesdaGame.Oblivion,
            formVersion: FormVersion);
        Assert.Equal("<4 bytes>", Assert.Single(oblivion, n => n.Signature == "DATA").Value);
    }

    // ---- S7: diagnostics (R-D8) ----

    [Fact]
    public void Diagnostics_CountWhatTheDecodeLeftUnexplained_WithoutChangingTheTree()
    {
        var pair = new StructDef(
            [new FieldDef(PrimType.U32) { Name = "A" }, new FieldDef(PrimType.U32) { Name = "B" }])
            { Signature = "PAIR" };
        var schema = new RecordDef("TEST",
        [
            pair,
            new StructDef(
                    [new FieldDef(PrimType.U32) { Name = "A" }, new FieldDef(PrimType.U32) { Name = "B" }])
                { Signature = "OPTL", OptionalFromElement = 1 },
            new RawMemberDef("wbRecursive") { Signature = "OPAQ" },
            new RawMemberDef("wbRecursive") { Signature = "VMAD" }
        ]);

        Assert.Equal(4, Issues(schema, new RawSubrecord("PAIR", Le(1, 2, 3)))[(SchemaDecodeIssue.Leftover, "PAIR")]);
        Assert.Equal(1, Issues(schema, new RawSubrecord("PAIR", Le(1))).Count(i => i.Key.Issue == SchemaDecodeIssue.Truncated));
        Assert.Empty(Issues(schema, new RawSubrecord("OPTL", Le(1)))); // B is optional from element 1
        Assert.Equal(4, Issues(schema, new RawSubrecord("ZZZZ", Le(1)))[(SchemaDecodeIssue.Unmatched, "ZZZZ")]);
        Assert.Equal(2, Issues(schema, new RawSubrecord("OPAQ", [1, 2]))[(SchemaDecodeIssue.Opaque, "OPAQ")]);
        // A VMAD is no raw member since SF-VMAD-WALK: VmadReader stops in a 2-byte one, which is Leftover.
        Assert.Equal(2, Issues(schema, new RawSubrecord("VMAD", [1, 2]))[(SchemaDecodeIssue.Leftover, "VMAD")]);

        RawSubrecord[] mixed = [new("PAIR", Le(1, 2, 3)), new("ZZZZ", [9]), new("OPTL", Le(5))];
        var withSink = Starfield(schema, mixed, new SchemaDecodeDiagnostics());
        var withoutSink = SchemaRecordDecoder.Decode(schema, mixed, game: BethesdaGame.Starfield, formVersion: FormVersion);
        Assert.Equal(Flatten(withoutSink), Flatten(withSink));
        // Another game reports nothing (R-D9: the sink is Starfield's).
        var other = new SchemaDecodeDiagnostics();
        SchemaRecordDecoder.Decode(schema, mixed, game: BethesdaGame.Fallout4, formVersion: FormVersion,
            diagnostics: other);
        Assert.Empty(other.Entries);
    }

    // ---- S8: the gate (R-G1) ----

    [Fact]
    public void Gate_ServesOnlyTheGatedTypes_AsTheSchemaPrimarySource()
    {
        Assert.True(EsmSchemas.IsSchemaPrimary(BethesdaGame.Starfield));
        var index = EsmSchemas.IndexForGame(BethesdaGame.Starfield);
        Assert.NotNull(index);
        var generated = StarfieldSchema.Records.Select(r => r.Signature).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(121, StarfieldSchemaGate.Types.Count);
        Assert.Equal(StarfieldSchemaGate.Types.Where(generated.Contains).Order(StringComparer.Ordinal),
            index.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(StarfieldSchemaGate.Types.Count, index.Count); // every gated type is in the generated schema
        Assert.Equal(index.Count, EsmSchemas.ForGame(BethesdaGame.Starfield)!.Count);
        foreach (var gated in new[]
                 {
                     "GMST", "LCTN", "COBJ", "BIOM", "DIAL", "CLMT", "NPC_", "INFO", "LVLI", "LVLN", "PACK", "TMLM"
                 })
        {
            Assert.True(index.ContainsKey(gated), gated);
        }

        // Held (C8 and the verdict): the two small keys, PCCC blobs, undeclared keys and QUST; STDT and KYWD are the
        // near miss (the investigator's gate and the C6 control line had them in). The six types held for VMAD alone
        // are gated since SF-VMAD-WALK (above).
        foreach (var held in new[] { "STDT", "PNDT", "KYWD", "WEAP", "ARMO", "QUST", "WTHR", "PERS" })
        {
            Assert.False(index.ContainsKey(held), held);
            Assert.Contains(held, generated);
        }
    }

    // ---- helpers ----

    private static RecordDef ComponentRecord()
    {
        var star = new StructDef(
        [
            new FieldDef(PrimType.LenString) { Name = "Catalogue ID", LengthPrefix = 4 },
            new FieldDef(PrimType.LenString) { Name = "Spectral class", LengthPrefix = 4 },
            new FieldDef(PrimType.Float) { Name = "Magnitude" },
            new FieldDef(PrimType.Float) { Name = "Mass" },
            new FieldDef(PrimType.Float) { Name = "Inner HZ" },
            new FieldDef(PrimType.Float) { Name = "Outer HZ" },
            new FieldDef(PrimType.U32) { Name = "HIP" },
            new FieldDef(PrimType.U32) { Name = "Radius" },
            new FieldDef(PrimType.U32) { Name = "Temperature" }
        ]) { Name = "" };
        var orbited = new StructDef(
        [
            new FieldDef(PrimType.Double) { Name = "Gravity Well" },
            new FieldDef(PrimType.Float) { Name = "Mass" },
            new FieldDef(PrimType.Float) { Name = "Radius" },
            new FieldDef(PrimType.Float) { Name = "Surface Gravity" }
        ]) { Name = "" };
        var data = new UnionDef("wbBFCDATADecider", [new FieldDef(PrimType.ByteArray), star, orbited])
            { Signature = "DATA", Name = "Data" };
        var keywords = new ArrayDef(new FormIdDef { Name = "Keyword" })
            { Signature = "KWDA", Name = "Keywords", Count = 0 };
        var component = new StructDef(
        [
            new FieldDef(PrimType.ZString) { Signature = "BFCB", Name = "Component Type" },
            new UnionDef("wbRUnionBySignature",
            [
                new StructDef([data]) { Name = "Component Data - DATA" },
                new StructDef([keywords]) { Name = "Component Data - Keywords" }
            ]) { Name = "Component Data" },
            new EmptyDef { Signature = "BFCE", Name = "End Marker" }
        ]) { Name = "Component" };
        return new RecordDef("STDT",
        [
            new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID" },
            new ArrayDef(component) { Name = "Base Form Components" },
            new StructDef([new FieldDef(PrimType.U32) { Name = "Value" }]) { Signature = "DATA", Name = "Data" }
        ]);
    }

    private static RecordDef Gmst()
    {
        return new RecordDef("GMST",
        [
            new FieldDef(PrimType.ZString) { Signature = "EDID", Name = "Editor ID" },
            new UnionDef("wbGMSTUnionDecider",
            [
                new FieldDef(PrimType.LString) { Name = "Name" },
                new FieldDef(PrimType.S32) { Name = "Int" },
                new FieldDef(PrimType.Float) { Name = "Float" },
                new FieldDef(PrimType.U32)
                {
                    Name = "Bool", InlineEnum = new EnumDef(null, [new EnumMember(0, "False"), new EnumMember(1, "True")])
                },
                new FieldDef(PrimType.U32) { Name = "UInt" }
            ]) { Signature = "DATA", Name = "Value" }
        ]);
    }

    private static IReadOnlyList<DecodedNode> Starfield(RecordDef schema, IReadOnlyList<RawSubrecord> subrecords,
        SchemaDecodeDiagnostics diagnostics)
    {
        return SchemaRecordDecoder.Decode(schema, subrecords, game: BethesdaGame.Starfield, formVersion: FormVersion,
            diagnostics: diagnostics);
    }

    private static IReadOnlyList<DecodedNode> Fallout4(RecordDef schema, IReadOnlyList<RawSubrecord> subrecords)
    {
        return SchemaRecordDecoder.Decode(schema, subrecords, game: BethesdaGame.Fallout4, formVersion: FormVersion);
    }

    private static Dictionary<(SchemaDecodeIssue Issue, string Path), long> Issues(RecordDef schema,
        params RawSubrecord[] subrecords)
    {
        var diagnostics = new SchemaDecodeDiagnostics();
        Starfield(schema, subrecords, diagnostics);
        return diagnostics.Entries.ToDictionary(e => (e.Key.Issue, e.Key.Path), e => e.Value.Bytes);
    }

    private static DecodedNode Child(DecodedNode node, string label)
    {
        return Assert.Single(node.Children, c => c.Label == label);
    }

    private static DecodedNode Find(DecodedNode node, string label)
    {
        return FindOrNull(node, label) ?? throw new InvalidOperationException($"No node labeled {label}.");
    }

    private static DecodedNode? FindOrNull(DecodedNode node, string label)
    {
        if (node.Label == label)
        {
            return node;
        }

        return node.Children.Select(child => FindOrNull(child, label)).FirstOrDefault(found => found is not null);
    }

    private static List<string> Flatten(IReadOnlyList<DecodedNode> nodes)
    {
        var lines = new List<string>();
        foreach (var node in nodes)
        {
            Walk(node, 0);
        }

        return lines;

        void Walk(DecodedNode node, int depth)
        {
            lines.Add($"{depth}|{node.Label}|{node.Value}|{node.Signature}|{node.IsRaw}");
            foreach (var child in node.Children)
            {
                Walk(child, depth + 1);
            }
        }
    }

    private static byte[] Le(params uint[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (var k = 0; k < values.Length; k++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(k * 4), values[k]);
        }

        return bytes;
    }

    private static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Orbited(double gravityWell)
    {
        var bytes = new byte[20];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, gravityWell);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 2f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(16), 3f);
        return bytes;
    }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] Z(string text) => [.. Encoding.ASCII.GetBytes(text), 0];
}
