using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.JavaClass;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass.JavaClassBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass;

/// <summary>
///     The class-file reader over the hand-written class of <see cref="JavaClassBytes" /> and its patched variants
///     (DAWN-NAMES design 7.2). Every expected number and phrase comes from the hand table of the class-file layout and the
///     design's message table, never from the reader. A refusal is a <c>false</c> with a reason, never an exception.
/// </summary>
public sealed class JavaClassFileTests
{
    private static readonly string[] BaseElements = ["A", "B", "C"];

    /// <summary>The 37 names "N1" to "N37" of case B2.</summary>
    private static readonly List<string> Names37 =
        Enumerable.Range(1, 37).Select(static i => "N" + i.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>B0: the builder gives the hand table's 213 bytes for "T", "n", "A", "B", "C".</summary>
    [Fact]
    public void StringArrayClass_OfThreeElements_IsTheBaseClass()
    {
        var built = StringArrayClass("T", "n", BaseElements);

        Assert.Equal(213, built.Length);
        Assert.Equal(Base(), built);
    }

    /// <summary>B1: the base class's header, pool, method and code, as the hand table places them.</summary>
    [Fact]
    public void TryParse_ReadsTheBaseClass()
    {
        Assert.True(JavaClassFile.TryParse(Base(), out var classFile, out var refusal));
        Assert.Null(refusal);
        Assert.Equal(45, classFile.MajorVersion);
        Assert.Equal(3, classFile.MinorVersion);
        Assert.Equal(20, classFile.ConstantPoolCount);
        Assert.Equal(2, classFile.ThisClassIndex);
        var method = Assert.Single(classFile.Methods);
        Assert.Equal(184, method.CodeOffset);
        Assert.Equal(23, method.CodeLength);
        Assert.Equal(17, method.NameIndex);
        Assert.Equal(18, method.DescriptorIndex);
        Assert.Equal(0x06, classFile.Code(method)[0]);
        Assert.Equal(0xB1, classFile.Code(method)[22]);
        Assert.True(classFile.Utf8Is(17, "<clinit>"u8));
        Assert.Equal(8, classFile.Tag(14));
        Assert.Equal(0, classFile.Tag(0));
        Assert.Equal(0, classFile.Tag(20));
        Assert.Equal(13, classFile.Reference(16, 0));
        Assert.Equal(9, classFile.Reference(10, 1));
    }

    /// <summary>
    ///     B2: 37 elements, so the String entries are #48 to #84 and the method entries #85 to #87; the code is
    ///     <c>bipush 37</c>, groups 0 to 5 with <c>iconst</c> (5 bytes each), groups 6 to 36 with <c>bipush</c> (6 each)
    ///     and the store: 2 + 3 + 30 + 186 + 4 = 225 bytes. The walk finds the one literal at code offset 2.
    /// </summary>
    [Fact]
    public void StringArrayClass_OfThirtySevenElements_HasTheCountedLayout()
    {
        Assert.True(JavaClassFile.TryParse(StringArrayClass("zz", "q", Names37), out var classFile, out _));
        Assert.Equal(88, classFile.ConstantPoolCount);
        var method = Assert.Single(classFile.Methods);
        Assert.Equal(85, method.NameIndex);
        Assert.Equal(86, method.DescriptorIndex);
        Assert.Equal(225, method.CodeLength);

        Assert.True(JavaStringArrayLiterals.TryFind(classFile, out var literals, out _));
        var literal = Assert.Single(literals);
        Assert.Equal(2, literal.AnchorOffset);
        Assert.Equal<string>(Names37, literal.Elements);
        Assert.Equal(new JavaStaticField("zz", "q", "[Ljava/lang/String;"), literal.Store);
        Assert.True(literal.IsKeptInOwnStringArrayField);
    }

    /// <summary>Variants that parse: other versions, a super class of 0, a Long or Double taking two slots, a sub-attribute.</summary>
    /// <param name="caseId">The design's case.</param>
    [Theory]
    [InlineData("VER46.0")]
    [InlineData("VER50")]
    [InlineData("C6b")]
    [InlineData("V7")]
    [InlineData("V7b")]
    [InlineData("V22")]
    public void TryParse_ReadsTheVariant(string caseId)
    {
        Assert.True(JavaClassFile.TryParse(Variant(caseId), out var classFile, out var refusal), refusal);
        Assert.Equal(23, Assert.Single(classFile.Methods).CodeLength);
    }

    /// <summary>
    ///     V7 and V7b: a Long (tag 5) or Double (tag 6) at #11 takes #11 and #12, so #12 holds no constant and #13 is the
    ///     Utf8 "A". A reader that counted it as one slot would see #12 as a Utf8.
    /// </summary>
    /// <param name="caseId">V7 or V7b.</param>
    /// <param name="tag">The tag at #11.</param>
    [Theory]
    [InlineData("V7", 5)]
    [InlineData("V7b", 6)]
    public void TryParse_GivesALongOrDoubleTwoSlots(string caseId, int tag)
    {
        Assert.True(JavaClassFile.TryParse(Variant(caseId), out var classFile, out _));
        Assert.Equal(tag, classFile.Tag(11));
        Assert.Equal(0, classFile.Tag(12));
        Assert.Equal(1, classFile.Tag(13));
        Assert.True(classFile.Utf8Is(13, "A"u8));
    }

    /// <summary>Variants that are refused, each with the phrase the design's message table gives for its byte.</summary>
    /// <param name="caseId">The design's case.</param>
    /// <param name="phrase">A part of the refusal.</param>
    [Theory]
    [InlineData("VER45.2", "class version 45.2 predates 45.3, whose Code layout this reader reads")]
    [InlineData("VER51", "class version 51.3 is outside 45 to 50")]
    [InlineData("VER44", "class version 44.3")]
    [InlineData("MAGIC", "does not start with CA FE BA BE")]
    [InlineData("PLACE", "the file is 2 bytes, shorter than a class file's 10-byte header")]
    [InlineData("C1", "constant pool entry 9 refers to entry 14, which is not a Utf8 entry")]
    [InlineData("C2", "constant pool entry 16 refers to entry 12")]
    [InlineData("C3a", "constant pool entry 14 refers to entry 20")]
    [InlineData("C3b", "constant pool entry 14 refers to entry 0")]
    [InlineData("C4a", "constant pool entry 10 refers to entry 1, which is not a Class entry")]
    [InlineData("C4b", "constant pool entry 10 refers to entry 2, which is not a NameAndType entry")]
    [InlineData("C5", "this_class refers to entry 1, which is not a Class entry")]
    [InlineData("C6a", "super_class refers to entry 3, which is not a Class entry")]
    [InlineData("C7", "an interface refers to entry 1, which is not a Class entry")]
    [InlineData("C8", "32767 interfaces need at least 65534 bytes")]
    [InlineData("C9", "16 fields need at least 128 bytes")]
    [InlineData("C10", "16 methods need at least 128 bytes")]
    [InlineData("C11", "the name of field 0 refers to entry 2, which is not a Utf8 entry")]
    [InlineData("C11b", "the descriptor of field 0 refers to entry 2, which is not a Utf8 entry")]
    [InlineData("C12", "the descriptor of method 0 refers to entry 14, which is not a Utf8 entry")]
    [InlineData("C12b", "the name of method 0 refers to entry 14, which is not a Utf8 entry")]
    [InlineData("C13", "an attribute name refers to entry 2, which is not a Utf8 entry")]
    [InlineData("C14", "32767 attributes need at least 196602 bytes at byte 160, past the 213-byte file")]
    [InlineData("C14b", "32767 attributes need at least 196602 bytes at byte 213, past the 213-byte file")]
    [InlineData("C14c", "32767 attributes need at least 196602 bytes at byte 170, past the 213-byte file")]
    [InlineData("C15", "method 0's Code attribute is 11 bytes, shorter than 12")]
    [InlineData("C16", "method 0's exception table runs past its Code attribute")]
    [InlineData("C17", "method 0's Code attribute ends at byte 211, not at byte 212")]
    [InlineData("C18", "method 0 has two Code attributes")]
    [InlineData("V7c", "the Long or Double at entry 20, the pool's last, needs a second slot")]
    [InlineData("V16b", "method 0's code of 65535 bytes runs past its 35-byte Code attribute")]
    [InlineData("V16c", "an attribute of 4294967295 bytes at byte 176 runs past the 213-byte file")]
    [InlineData("V16d", "method 0's code length 0 is outside 1 to 65,535")]
    [InlineData("V16e", "method 0's code length 65536 is outside 1 to 65,535")]
    [InlineData("V17a", "the constant pool count is 0")]
    [InlineData("V17b", "a constant pool of 65534 entries needs at least 196602 bytes at byte 10")]
    [InlineData("V18", "constant pool tag 2 at entry 2 (byte 14)")]
    [InlineData("V19", "the class ends at byte 213 but the file is 214 bytes")]
    [InlineData("V22b", "a Code sub-attribute of 3 bytes at byte 217 runs past its method's Code attribute")]
    [InlineData("V22c", "2 Code sub-attributes need at least 12 bytes at byte 211, past its method's Code attribute")]
    [InlineData("V22d", "an attribute name refers to entry 2, which is not a Utf8 entry")]
    public void TryParse_RefusesTheVariant(string caseId, string phrase)
    {
        Assert.False(JavaClassFile.TryParse(Variant(caseId), out var classFile, out var refusal));
        Assert.Null(classFile);
        Assert.Contains(phrase, refusal, StringComparison.Ordinal);
    }

    /// <summary>V16a: a Utf8 length of 255 at byte 136 runs past the file; the cursor names the bytes it needed and where.</summary>
    [Fact]
    public void TryParse_RefusesAUtf8LengthPastTheFile()
    {
        Assert.False(JavaClassFile.TryParse(Patch(Base(), 136, "00 FF"), out _, out var refusal));
        Assert.Contains("255 bytes of", refusal, StringComparison.Ordinal);
        Assert.Contains("at byte 138 run past the 213-byte file", refusal, StringComparison.Ordinal);
    }

    /// <summary>V6: every cut of the base class, 0 to 212 bytes, is refused with a reason and never throws.</summary>
    [Fact]
    public void TryParse_RefusesEveryTruncation()
    {
        var whole = Base();
        for (var length = 0; length < whole.Length; length++)
        {
            Assert.False(JavaClassFile.TryParse(whole.AsMemory(0, length), out _, out var refusal),
                "cut to " + length.ToString(CultureInfo.InvariantCulture));
            Assert.False(string.IsNullOrEmpty(refusal));
        }
    }

    /// <summary>BIG: one byte over 1 MiB is refused before any parse.</summary>
    [Fact]
    public void TryParse_RefusesAFileOverOneMebibyte()
    {
        Assert.False(JavaClassFile.TryParse(new byte[JavaClassFile.MaximumClassBytes + 1], out _, out var refusal));
        Assert.Contains("the file is 1048577 bytes, over the 1048576 bytes", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     BIG's edge (added by the review): exactly 1 MiB, 1,048,576 zero bytes, passes the size check (the bound is
    ///     "over"), so the parse runs and refuses it by its magic. Control: a size check written <c>&gt;=</c> gives "the
    ///     file is 1048576 bytes, over the 1048576 bytes a class is read to" instead.
    /// </summary>
    [Fact]
    public void TryParse_ReadsPastTheSizeCheckAtExactlyOneMebibyte()
    {
        Assert.False(JavaClassFile.TryParse(new byte[1_048_576], out _, out var refusal));
        Assert.Contains("does not start with CA FE BA BE", refusal, StringComparison.Ordinal);
    }

    /// <summary>The design's variants of the base class by case id (DAWN-NAMES design 7.2; V22c and V22d added here).</summary>
    /// <param name="caseId">The case.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Variant(string caseId)
    {
        return caseId switch
        {
            "VER45.2" => Patch(Base(), 4, "00 02"),
            "VER46.0" => Patch(Base(), 4, "00 00 00 2E"),
            "VER51" => Patch(Base(), 6, "00 33"),
            "VER44" => Patch(Base(), 6, "00 2C"),
            "VER50" => Patch(Base(), 6, "00 32"),
            "MAGIC" => Patch(Base(), 0, "CA FE BA BF"),
            "PLACE" => Hex("50 48"),
            "C1" => Patch(Base(), 88, "00 0E"),
            "C2" => Patch(V7(), 119, "00 0C"),
            "C3a" => Patch(Base(), 110, "00 14"),
            "C3b" => Patch(Base(), 110, "00 00"),
            "C4a" => Patch(Base(), 93, "00 01"),
            "C4b" => Patch(Base(), 95, "00 02"),
            "C5" => Patch(Base(), 144, "00 01"),
            "C6a" => Patch(Base(), 146, "00 03"),
            "C6b" => Patch(Base(), 146, "00 00"),
            "C7" => Splice(Base(), 148, 2, "00 01 00 01"),
            "C8" => Patch(Base(), 148, "7F FF"),
            "C9" => Patch(Base(), 150, "00 10"),
            "C10" => Patch(Base(), 160, "00 10"),
            "C11" => Patch(Base(), 154, "00 02"),
            "C11b" => Patch(Base(), 156, "00 02"),
            "C12" => Patch(Base(), 166, "00 0E"),
            "C12b" => Patch(Base(), 164, "00 0E"),
            "C13" => Patch(Base(), 170, "00 02"),
            "C14" => Patch(Base(), 158, "7F FF"),
            "C14b" => Patch(Base(), 211, "7F FF"),
            "C14c" => Patch(Base(), 168, "7F FF"),
            "C15" => Patch(Base(), 172, "00 00 00 0B"),
            "C16" => Patch(Base(), 207, "00 01"),
            "C17" => Splice(Patch(Base(), 172, "00 00 00 24"), 211, 0, "00"),
            "C18" => Splice(Patch(Base(), 168, "00 02"), 211, 0,
                "00 13 00 00 00 23 00 04 00 00 00 00 00 17 " + BaseCodeHex + " 00 00 00 00"),
            "V7" => V7(),
            "V7b" => Patch(V7(), 97, "06"),
            "V7c" => Patch(Splice(Base(), 142, 0, "05 00 00 00 00 00 00 00 2A"), 8, "00 15"),
            "V16b" => Patch(Base(), 180, "00 00 FF FF"),
            "V16c" => Patch(Base(), 172, "FF FF FF FF"),
            "V16d" => Patch(Base(), 180, "00 00 00 00"),
            "V16e" => Patch(Base(), 180, "00 01 00 00"),
            "V17a" => Patch(Base(), 8, "00 00"),
            "V17b" => Patch(Base(), 8, "FF FF"),
            "V18" => Patch(Base(), 14, "02"),
            "V19" => Splice(Base(), 213, 0, "00"),
            "V22" => V22(),
            "V22b" => Patch(V22(), 213, "00 00 00 03"),
            "V22c" => Patch(V22(), 209, "00 02"),
            "V22d" => Patch(V22(), 211, "00 02"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseId), caseId, "No such case.")
        };
    }

    /// <summary>
    ///     V7: a Long 42 inserted at byte 97 takes #11 and #12; the later entries move up two numbers and every later byte
    ///     nine places (pool count 22; the String bodies at 118 to 126; method name and descriptor at 173 and 175; the
    ///     Code name at 179; the ldc operands at 200, 205 and 210). 222 bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] V7()
    {
        var bytes = Splice(Base(), 97, 0, "05 00 00 00 00 00 00 00 2A");
        bytes = Patch(bytes, 8, "00 16");
        bytes = Patch(bytes, 118, "08 00 0D 08 00 0E 08 00 0F");
        bytes = Patch(bytes, 173, "00 13 00 14");
        bytes = Patch(bytes, 179, "00 15");
        bytes = Patch(bytes, 200, "10");
        bytes = Patch(bytes, 205, "11");
        return Patch(bytes, 210, "12");
    }

    /// <summary>
    ///     V22: the Code attribute gains one 2-byte sub-attribute named #7, as a StackMap would sit (count at 209, name at
    ///     211, length at 213, data at 217 and 218; the Code attribute 43 bytes, 176 to 218). 221 bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] V22()
    {
        return Patch(Splice(Base(), 209, 2, "00 01 00 07 00 00 00 02 00 00"), 172, "00 00 00 2B");
    }
}
