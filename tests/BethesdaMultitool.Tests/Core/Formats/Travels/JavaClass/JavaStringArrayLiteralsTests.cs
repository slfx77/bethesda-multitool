using BethesdaMultitool.Core.Formats.Travels.JavaClass;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass.JavaClassBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass;

/// <summary>
///     The walk over a class initializer's code (DAWN-NAMES design 7.3): every input is the hand-written class of
///     <see cref="JavaClassBytes" /> or a variant of it, parsed first and then walked; the expected anchors, elements and
///     stores are read off the hand table, never off the walk.
/// </summary>
public sealed class JavaStringArrayLiteralsTests
{
    private static readonly string[] Abc = ["A", "B", "C"];
    private static readonly string[] Cba = ["C", "B", "A"];
    private static readonly string[] AbcTwice = ["A", "B", "C", "A", "B", "C"];

    /// <summary>L0: the base class's one literal at code offset 1, { "A", "B", "C" }, stored in its own T.n.</summary>
    [Fact]
    public void TryFind_ReadsTheBaseLiteral()
    {
        var literal = Assert.Single(Walk(Base()));

        Assert.Equal(1, literal.AnchorOffset);
        Assert.Equal<string>(Abc, literal.Elements);
        Assert.Equal(new JavaStaticField("T", "n", "[Ljava/lang/String;"), literal.Store);
        Assert.True(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>
    ///     Variants with no literal: indices out of order (V1); an array of java/lang/Object (V2), of <c>[I</c> (V2b) or
    ///     of <c>[Ljava/lang/String;</c> (V2c); a count of 4 with too few instructions after it (V3a) or with a group that
    ///     starts at the store (V3c); a count of 2 followed by a third group (V3b, maximality); a group without its
    ///     aastore (V4); an ldc of a Utf8 entry (V5c); a method that is not the class initializer (V21).
    /// </summary>
    /// <param name="caseId">The design's case.</param>
    [Theory]
    [InlineData("V1")]
    [InlineData("V2")]
    [InlineData("V2b")]
    [InlineData("V2c")]
    [InlineData("V3a")]
    [InlineData("V3c")]
    [InlineData("V3b")]
    [InlineData("V4")]
    [InlineData("V5c")]
    [InlineData("V21")]
    public void TryFind_FindsNoLiteral(string caseId)
    {
        Assert.Empty(Walk(Variant(caseId)));
    }

    /// <summary>
    ///     Variants whose literal is { "A", "B", "C" } at a known anchor: the Long's two slots (V7), <c>ldc_w</c> (V8), the
    ///     count pushed by <c>sipush</c> (V9a) or <c>bipush</c> (V9b), and a tableswitch with two padding bytes before it
    ///     (V14: the switch at 1 is 19 bytes long, so the count is at 20 and the anchor at 21).
    /// </summary>
    /// <param name="caseId">The design's case.</param>
    /// <param name="anchor">The anewarray's code offset.</param>
    [Theory]
    [InlineData("V7", 1)]
    [InlineData("V8", 1)]
    [InlineData("V9a", 3)]
    [InlineData("V9b", 2)]
    [InlineData("V14", 21)]
    public void TryFind_ReadsTheLiteralAtItsAnchor(string caseId, int anchor)
    {
        var literal = Assert.Single(Walk(Variant(caseId)));

        Assert.Equal(anchor, literal.AnchorOffset);
        Assert.Equal<string>(Abc, literal.Elements);
        Assert.True(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>
    ///     V10, the probe's defect: <c>bipush 6</c> before the anewarray. The bytes <c>10 06 BD</c> also read as
    ///     <c>iconst_3</c> before it; the linear decode sees only <c>bipush 6</c>, so the literal has six elements.
    /// </summary>
    [Fact]
    public void TryFind_TakesTheCountFromTheWholeInstructionBefore()
    {
        var literal = Assert.Single(Walk(Variant("V10")));

        Assert.Equal(2, literal.AnchorOffset);
        Assert.Equal<string>(AbcTwice, literal.Elements);
        Assert.True(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>
    ///     V10 again (added by the review): elements 0 and 3 both load String #14 (Utf8 #11 "A"), 1 and 4 #15, 2 and 5
    ///     #16 (code bytes 7, 22; 12, 27; 17, 32). Each Utf8 entry is decoded once per class, so each pair is one string
    ///     instance. Control: a walk that decodes anew per element gives equal but distinct strings.
    /// </summary>
    [Fact]
    public void TryFind_DecodesEachConstantOnce()
    {
        var elements = Assert.Single(Walk(Variant("V10"))).Elements;

        Assert.Same(elements[0], elements[3]);
        Assert.Same(elements[1], elements[4]);
        Assert.Same(elements[2], elements[5]);
    }

    /// <summary>
    ///     V25 (added by the review): <see cref="JavaClassBytes.TwoListsCodeHex" />, two { "A", "B", "C" } literals in
    ///     one initializer, each stored in T.n: anchors 1 and 23 (the second <c>iconst_3</c> at 22), both kept. Control:
    ///     a walk that takes one literal per class finds one.
    /// </summary>
    [Fact]
    public void TryFind_ReadsTwoLiteralsInOneInitializer()
    {
        var literals = Walk(Variant("V25"));

        Assert.Equal(2, literals.Count);
        Assert.Equal(1, literals[0].AnchorOffset);
        Assert.Equal(23, literals[1].AnchorOffset);
        Assert.All(literals, static literal =>
        {
            Assert.Equal<string>(Abc, literal.Elements);
            Assert.True(literal.IsKeptInOwnStringArrayField);
        });
    }

    /// <summary>
    ///     V26 (added by the review): <see cref="JavaClassBytes.TwoInitializers" />, methods 0 and 1 both
    ///     <c>&lt;clinit&gt;()V</c>. The class parses (two methods) and the walk refuses it with the whole reason, before
    ///     any code is decoded. Control: a walk over every initializer returns two literals and true.
    /// </summary>
    [Fact]
    public void TryFind_RefusesTwoClassInitializers()
    {
        Assert.True(JavaClassFile.TryParse(TwoInitializers(), out var classFile, out var parseRefusal), parseRefusal);
        Assert.Equal(2, classFile.Methods.Length);

        Assert.False(JavaStringArrayLiterals.TryFind(classFile, out var literals, out var refusal));
        Assert.Empty(literals);
        Assert.Equal(
            "methods 0 and 1 are both the class initializer <clinit>()V, which a Java virtual machine rejects", refusal);
    }

    /// <summary>V11: the array is popped, not stored: a literal with no store, not kept.</summary>
    [Fact]
    public void TryFind_ReportsALiteralThatIsNotStored()
    {
        var literal = Assert.Single(Walk(Variant("V11")));

        Assert.Equal<string>(Abc, literal.Elements);
        Assert.Null(literal.Store);
        Assert.False(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>V12: the field's descriptor is ()V, so the store is not a String[] field of the class.</summary>
    [Fact]
    public void TryFind_ReportsAStoreOfAnotherDescriptor()
    {
        var literal = Assert.Single(Walk(Variant("V12")));

        Assert.Equal(new JavaStaticField("T", "n", "()V"), literal.Store);
        Assert.False(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>
    ///     V12b (added by the review): Fieldref #10's class (bytes 93 and 94) is #4, java/lang/Object, so the array is
    ///     stored into java/lang/Object.n of type <c>[Ljava/lang/String;</c>: a String[] field of another class, not kept.
    ///     Control: a walk that compares only the descriptor keeps it.
    /// </summary>
    [Fact]
    public void TryFind_ReportsAStoreIntoAnotherClass()
    {
        var literal = Assert.Single(Walk(Variant("V12b")));

        Assert.Equal(new JavaStaticField("java/lang/Object", "n", "[Ljava/lang/String;"), literal.Store);
        Assert.False(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>V13: the ldc operands in the order #16, #15, #14: the index pushed decides, never the pool order.</summary>
    [Fact]
    public void TryFind_TakesEachElementFromItsPushedIndex()
    {
        Assert.Equal<string>(Cba, Assert.Single(Walk(Variant("V13"))).Elements);
    }

    /// <summary>V15 and V15b: a supplementary character as its surrogate groups, and U+0000 as <c>C0 80</c>.</summary>
    /// <param name="caseId">The design's case.</param>
    /// <param name="first">The first element.</param>
    [Theory]
    [InlineData("V15", "\ud83d\ude00")]
    [InlineData("V15b", "\0")]
    public void TryFind_DecodesModifiedUtf8Elements(string caseId, string first)
    {
        Assert.Equal(first, Assert.Single(Walk(Variant(caseId))).Elements[0]);
    }

    /// <summary>Class initializers that are refused, each with the phrase of the design's table for its byte.</summary>
    /// <param name="caseId">The design's case.</param>
    /// <param name="phrase">A part of the refusal.</param>
    [Theory]
    [InlineData("V5a", "names constant pool entry 20, which holds no constant")]
    [InlineData("V5b", "names constant pool entry 0, which holds no constant")]
    [InlineData("V15c", "is not Java modified UTF-8 at byte 0 of its text")]
    [InlineData("OP", "unknown opcode 0xCA at code offset 22 of the class initializer")]
    [InlineData("OPBA", "unknown opcode 0xBA at code offset 22 of the class initializer")]
    [InlineData("W1", "the instruction at code offset 0 of the class initializer runs past the 1-byte code")]
    [InlineData("W2", "the instruction at code offset 0 of the class initializer runs past the 1-byte code")]
    [InlineData("W3", "the wide at code offset 0 widens opcode 0x10, which it cannot")]
    [InlineData("W4", "the tableswitch at code offset 1 has low 1 above high 0")]
    [InlineData("W5", "the lookupswitch at code offset 1 has -1 pairs")]
    [InlineData("W6", "the instruction at code offset 1 of the class initializer runs past the 13-byte code")]
    [InlineData("W7", "the instruction at code offset 1 of the class initializer runs past the 10-byte code")]
    [InlineData("W8", "the instruction at code offset 0 of the class initializer runs past the 3-byte code")]
    [InlineData("W9", "the instruction at code offset 1 of the class initializer runs past the 17-byte code")]
    [InlineData("W10", "the instruction at code offset 1 of the class initializer runs past the 13-byte code")]
    [InlineData("V5d", "the instruction at code offset 6 of the class initializer names constant pool entry 20, which holds no constant")]
    [InlineData("V15d", "this class's name (constant pool entry 1) is not Java modified UTF-8 at byte 0 of its text")]
    [InlineData("V23", "names constant pool entry 11, which is not a class")]
    [InlineData("V24", "names constant pool entry 9, which is not a field")]
    [InlineData("V24b", "the instruction at code offset 19 of the class initializer names constant pool entry 20, which holds no constant")]
    public void TryFind_RefusesTheClassInitializer(string caseId, string phrase)
    {
        Assert.True(JavaClassFile.TryParse(Variant(caseId), out var classFile, out var parseRefusal), parseRefusal);

        Assert.False(JavaStringArrayLiterals.TryFind(classFile, out var literals, out var refusal));
        Assert.Empty(literals);
        Assert.Contains(phrase, refusal, StringComparison.Ordinal);
    }

    /// <summary>Parses a class (it must parse) and walks it (it must read).</summary>
    private static List<JavaStringArrayLiteral> Walk(byte[] bytes)
    {
        Assert.True(JavaClassFile.TryParse(bytes, out var classFile, out var parseRefusal), parseRefusal);
        Assert.True(JavaStringArrayLiterals.TryFind(classFile, out var literals, out var refusal), refusal);
        return [.. literals];
    }

    /// <summary>
    ///     The design's walk variants by case id (DAWN-NAMES design 7.3). Added here, one per refusal the design's table
    ///     leaves untested: W6 and W7 (a switch's fixed words past the code), W8 (a wide iinc past the code), W9 and W10 (a
    ///     switch's offsets or pairs past the code), V5d (an ldc_w of no constant), V15d (the class's own name not
    ///     modified UTF-8), V24b (a putstatic of no constant). Added by the review: V12b (a store into another class's
    ///     String[] field) and V25 (two literals in one initializer).
    /// </summary>
    private static byte[] Variant(string caseId)
    {
        return caseId switch
        {
            "V1" => Patch(Patch(Base(), 189, "04"), 194, "03"),
            "V2" => Patch(Base(), 187, "04"),
            "V2b" => Patch(Splice(Base(), 97, 4, "01 00 02 5B 49"), 60, "0B"),
            "V2c" => Patch(Base(), 60, "08"),
            "V3a" => Patch(Base(), 184, "07"),
            "V3c" => WithCode("07 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A 00 00 B1"),
            "V3b" => Patch(Base(), 184, "05"),
            "V4" => Patch(Base(), 197, "00"),
            "V5a" => Patch(Base(), 191, "14"),
            "V5b" => Patch(Base(), 186, "00 00"),
            "V5c" => Patch(Base(), 191, "0B"),
            "V7" => JavaClassFileTests.V7(),
            "V8" => WithCode("06 BD 00 06 59 03 13 00 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A B1"),
            "V9a" => WithCode("11 00 03 " + BaseCodeHex[3..]),
            "V9b" => WithCode("10 03 " + BaseCodeHex[3..]),
            "V10" => WithCode(
                "10 06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 59 06 12 0E 53 59 07 12 0F 53 59 08 " +
                "12 10 53 B3 00 0A B1"),
            "V11" => WithCode("06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 57 00 00 B1"),
            "V12" => Patch(Base(), 91, "12"),
            "V12b" => Patch(Base(), 93, "00 04"),
            "V13" => Patch(Patch(Base(), 191, "10"), 201, "0E"),
            "V14" => WithCode("03 AA 00 00 00 00 00 13 00 00 00 00 00 00 00 00 00 00 00 13 " + BaseCodeHex),
            "V15" => Splice(Base(), 97, 4, "01 00 06 ED A0 BD ED B8 80"),
            "V15b" => Splice(Base(), 97, 4, "01 00 02 C0 80"),
            "V15c" => Patch(Base(), 100, "00"),
            "OP" => Patch(Base(), 206, "CA"),
            "OPBA" => Patch(Base(), 206, "BA"),
            "W1" => WithCode("10"),
            "W2" => WithCode("C4"),
            "W3" => WithCode("C4 10 00 B1"),
            "W4" => WithCode("03 AA 00 00 00 00 00 13 00 00 00 01 00 00 00 00 B1"),
            "W5" => WithCode("03 AB 00 00 00 00 00 13 FF FF FF FF B1"),
            "W6" => WithCode("03 AA 00 00 00 00 00 13 00 00 00 00 B1"),
            "W7" => WithCode("03 AB 00 00 00 00 00 13 00 00"),
            "W8" => WithCode("C4 84 00"),
            "W9" => WithCode("03 AA 00 00 00 00 00 13 00 00 00 00 00 00 00 01 B1"),
            "W10" => WithCode("03 AB 00 00 00 00 00 13 00 00 00 01 B1"),
            "V5d" => WithCode("06 BD 00 06 59 03 13 00 14 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A B1"),
            "V15d" => Patch(Base(), 13, "00"),
            "V21" => Patch(Base(), 127, "78"),
            "V23" => Patch(Base(), 187, "0B"),
            "V24" => Patch(Base(), 205, "09"),
            "V24b" => Patch(Base(), 204, "00 14"),
            "V25" => WithCode(TwoListsCodeHex),
            _ => throw new ArgumentOutOfRangeException(nameof(caseId), caseId, "No such case.")
        };
    }
}
