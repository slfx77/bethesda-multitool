using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.JavaClass;

/// <summary>A static field a class initializer stores into: its class's name, its own name and its descriptor.</summary>
/// <param name="ClassName">The internal name of the field's class (<c>i</c>, <c>java/lang/String</c>).</param>
/// <param name="Name">The field's name.</param>
/// <param name="Descriptor">The field's type descriptor (<c>[Ljava/lang/String;</c>).</param>
internal sealed record JavaStaticField(string ClassName, string Name, string Descriptor);

/// <summary>One string array a class initializer builds element by element from string constants.</summary>
/// <param name="AnchorOffset">The code offset of the array's <c>anewarray</c>.</param>
/// <param name="Elements">The elements in index order, each taken from the index pushed before it.</param>
/// <param name="Store">The static field the array is stored into right after its last element, or null.</param>
/// <param name="IsKeptInOwnStringArrayField">
///     Whether <paramref name="Store" /> is a field of the class itself with the descriptor <c>[Ljava/lang/String;</c>.
/// </param>
internal sealed record JavaStringArrayLiteral(int AnchorOffset, ImmutableArray<string> Elements, JavaStaticField? Store,
    bool IsKeptInOwnStringArrayField);

/// <summary>
///     Finds the string array literals a class file's class initializer (<c>&lt;clinit&gt;()V</c>) builds: an
///     <c>anewarray</c> of <c>java/lang/String</c> whose count n is pushed by the instruction before it, then, for k = 0 to
///     n - 1, <c>dup</c>, a push of k, <c>ldc</c> or <c>ldc_w</c> of a string constant, <c>aastore</c>. The code is
///     decoded LINEARLY from offset 0 with the instruction lengths of the class-file format, so the count and every group
///     are whole instructions: a <c>bipush 6</c> can never be misread as <c>iconst_3</c>, and an operand byte can never
///     pass for an opcode. Each element's index is the one pushed before it, never its constant pool position.
///     Multi-byte operands are BIG-endian.
///     <para>
///         <b>Refused, never thrown:</b> <see cref="TryFind" /> returns false with a reason when a class initializer holds
///         an unknown or reserved opcode, an instruction or a switch table that runs past the code, a <c>wide</c> before
///         an opcode it cannot widen, an <c>anewarray</c>, <c>ldc</c> or <c>putstatic</c> that names no constant or a
///         constant of the wrong kind, or a string constant that is not modified UTF-8, and when the class holds two
///         methods named <c>&lt;clinit&gt;</c> with descriptor <c>()V</c>, which a Java virtual machine rejects.
///     </para>
///     <para>
///         <b>Bounded by the file.</b> One class initializer is walked. Each Utf8 entry is decoded at most once per class
///         and every element that loads it shares that one string, so the text a walk decodes and keeps is at most the
///         class's own Utf8 bytes; an element list grows only with the groups that matched, and the decode and the match
///         visit each instruction of the one code array (at most 65,535 bytes) a bounded number of times.
///     </para>
///     <para>
///         <b>Accepted limits.</b> The decode follows no branch: a count reached through a branch is read from the
///         instruction physically before the <c>anewarray</c>, and a later store into the same field is not seen. javac
///         emits neither for a constant table.
///     </para>
///     <para>
///         <b>Clean room.</b> This reads data: the constants and the order in which the initializer stores them. It runs
///         nothing, follows no branch, and holds no logic of any game.
///     </para>
/// </summary>
internal static class JavaStringArrayLiterals
{
    /// <summary>The descriptor of a <c>String[]</c> field.</summary>
    public const string StringArrayDescriptor = "[Ljava/lang/String;";

    private const byte IconstM1 = 0x02;
    private const byte Iconst5 = 0x08;
    private const byte Bipush = 0x10;
    private const byte Sipush = 0x11;
    private const byte Ldc = 0x12;
    private const byte LdcW = 0x13;
    private const byte Aastore = 0x53;
    private const byte Dup = 0x59;
    private const byte Iinc = 0x84;
    private const byte Ret = 0xA9;
    private const byte Tableswitch = 0xAA;
    private const byte Lookupswitch = 0xAB;
    private const byte Putstatic = 0xB3;
    private const byte Anewarray = 0xBD;
    private const byte Wide = 0xC4;

    /// <summary>The length of every fixed-length opcode; 0 for the three computed ones and for every refused one.</summary>
    private static readonly byte[] FixedLengths = BuildFixedLengths();

    /// <summary>Lists every string array literal the class initializer of a class builds, in code order.</summary>
    /// <param name="classFile">The parsed class.</param>
    /// <param name="literals">The literals (empty when there are none), or empty with a refusal.</param>
    /// <param name="refusal">Why the class initializer does not read, or null.</param>
    /// <returns>Whether the class initializer read (true for a class without one).</returns>
    public static bool TryFind(JavaClassFile classFile, out ImmutableArray<JavaStringArrayLiteral> literals,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(classFile);
        try
        {
            literals = Find(classFile);
            refusal = null;
            return true;
        }
        catch (InvalidDataException error)
        {
            literals = ImmutableArray<JavaStringArrayLiteral>.Empty;
            refusal = error.Message;
            return false;
        }
    }

    private static ImmutableArray<JavaStringArrayLiteral> Find(JavaClassFile classFile)
    {
        var initializer = Initializer(classFile);
        if (initializer is null || initializer.CodeOffset < 0)
        {
            return ImmutableArray<JavaStringArrayLiteral>.Empty;
        }

        // One decode per Utf8 entry for the whole walk: index k holds entry k's text once it has been decoded.
        var texts = new string?[classFile.ConstantPoolCount];
        var thisClass = Text(classFile, texts, classFile.Reference(classFile.ThisClassIndex, 0), "this class's name");
        var code = classFile.Code(initializer);
        var starts = Decode(code);
        var found = ImmutableArray.CreateBuilder<JavaStringArrayLiteral>();
        Match(classFile, texts, code, starts, thisClass, found);
        return found.ToImmutable();
    }

    /// <summary>
    ///     The class's one method named <c>&lt;clinit&gt;</c> with descriptor <c>()V</c>, or null; a second one refuses
    ///     the class before any code is decoded.
    /// </summary>
    private static JavaClassMethod? Initializer(JavaClassFile classFile)
    {
        JavaClassMethod? initializer = null;
        var first = -1;
        for (var m = 0; m < classFile.Methods.Length; m++)
        {
            var method = classFile.Methods[m];
            if (!classFile.Utf8Is(method.NameIndex, "<clinit>"u8) || !classFile.Utf8Is(method.DescriptorIndex, "()V"u8))
            {
                continue;
            }

            if (initializer is not null)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"methods {first} and {m} are both the class initializer <clinit>()V, which a Java virtual machine rejects"));
            }

            initializer = method;
            first = m;
        }

        return initializer;
    }

    /// <summary>The start offset of every instruction, decoded linearly from offset 0 to the end of the code.</summary>
    private static List<int> Decode(ReadOnlySpan<byte> code)
    {
        var starts = new List<int>();
        var at = 0;
        while (at < code.Length)
        {
            starts.Add(at);
            at += Length(code, at);
        }

        return starts;
    }

    /// <summary>The length of the instruction at <paramref name="at" />, which must end within the code.</summary>
    private static int Length(ReadOnlySpan<byte> code, int at)
    {
        var opcode = code[at];
        long length = opcode switch
        {
            Tableswitch => TableswitchLength(code, at),
            Lookupswitch => LookupswitchLength(code, at),
            Wide => WideLength(code, at),
            _ => FixedLengths[opcode]
        };
        if (length == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"unknown opcode 0x{opcode:X2} at code offset {at} of the class initializer"));
        }

        RequireWithin(code, at, length);
        return (int)length;
    }

    /// <summary>A tableswitch: its padding to a multiple of 4, default, low, high, then high - low + 1 offsets.</summary>
    private static long TableswitchLength(ReadOnlySpan<byte> code, int at)
    {
        var words = 1 + Padding(at);
        RequireWithin(code, at, words + 12L);
        var low = BinaryPrimitives.ReadInt32BigEndian(code.Slice(at + words + 4, 4));
        var high = BinaryPrimitives.ReadInt32BigEndian(code.Slice(at + words + 8, 4));
        if (low > high)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the tableswitch at code offset {at} has low {low} above high {high}"));
        }

        return words + 12L + 4L * ((long)high - low + 1);
    }

    /// <summary>A lookupswitch: its padding, default, a pair count, then that many 8-byte pairs.</summary>
    private static long LookupswitchLength(ReadOnlySpan<byte> code, int at)
    {
        var words = 1 + Padding(at);
        RequireWithin(code, at, words + 8L);
        var pairs = BinaryPrimitives.ReadInt32BigEndian(code.Slice(at + words + 4, 4));
        if (pairs < 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the lookupswitch at code offset {at} has {pairs} pairs"));
        }

        return words + 8L + 8L * pairs;
    }

    /// <summary>A wide: 6 bytes before iinc, 4 before a load, a store or ret; any other opcode is refused.</summary>
    private static long WideLength(ReadOnlySpan<byte> code, int at)
    {
        RequireWithin(code, at, 2);
        var widened = code[at + 1];
        if (widened == Iinc)
        {
            return 6;
        }

        if (widened is >= 0x15 and <= 0x19 or >= 0x36 and <= 0x3A or Ret)
        {
            return 4;
        }

        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"the wide at code offset {at} widens opcode 0x{widened:X2}, which it cannot"));
    }

    /// <summary>The padding after a switch opcode at <paramref name="at" />, so that its words start at a multiple of 4.</summary>
    private static int Padding(int at)
    {
        return (4 - ((at + 1) % 4)) % 4;
    }

    /// <summary>The instruction at <paramref name="at" /> of <paramref name="length" /> bytes must end within the code.</summary>
    private static void RequireWithin(ReadOnlySpan<byte> code, int at, long length)
    {
        if (length > code.Length - at)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the instruction at code offset {at} of the class initializer runs past the {code.Length}-byte code"));
        }
    }

    /// <summary>Finds the literals among the decoded instructions (see the type summary) and adds them in code order.</summary>
    private static void Match(JavaClassFile classFile, string?[] texts, ReadOnlySpan<byte> code, List<int> starts,
        string thisClass, ImmutableArray<JavaStringArrayLiteral>.Builder found)
    {
        for (var a = 1; a < starts.Count; a++)
        {
            var anchor = starts[a];
            if (code[anchor] != Anewarray)
            {
                continue;
            }

            var classIndex = U2(code, anchor + 1);
            Require(classFile, classIndex, JavaClassFile.TagClass, anchor, "a class");
            if (!classFile.Utf8Is(classFile.Reference(classIndex, 0), "java/lang/String"u8) ||
                !TryPushedInt(code, starts[a - 1], out var count) || count < 1 ||
                (long)count * 4 > starts.Count - a - 1)
            {
                continue;
            }

            // Grown one matched group at a time, so an anchor whose groups stop early allocates nothing for its count.
            var elements = ImmutableArray.CreateBuilder<string>();
            var next = a + 1;
            var complete = true;
            for (var k = 0; k < count && complete; k++, next += 4)
            {
                if (code[starts[next]] == Dup &&
                    TryPushedInt(code, starts[next + 1], out var index) && index == k &&
                    TryElement(classFile, texts, code, starts[next + 2], out var element) &&
                    code[starts[next + 3]] == Aastore)
                {
                    elements.Add(element);
                }
                else
                {
                    complete = false;
                }
            }

            if (!complete)
            {
                continue;
            }

            JavaStaticField? store = null;
            if (next < starts.Count)
            {
                var after = starts[next];
                if (code[after] == Dup && next + 1 < starts.Count &&
                    TryPushedInt(code, starts[next + 1], out var beyond) && beyond == count)
                {
                    // A store past the array's end follows: not a literal javac emits.
                    continue;
                }

                if (code[after] == Putstatic)
                {
                    store = Field(classFile, texts, U2(code, after + 1), after);
                }
            }

            var kept = store is not null &&
                       string.Equals(store.ClassName, thisClass, StringComparison.Ordinal) &&
                       string.Equals(store.Descriptor, StringArrayDescriptor, StringComparison.Ordinal);
            found.Add(new JavaStringArrayLiteral(anchor, elements.ToImmutable(), store, kept));
        }
    }

    /// <summary>
    ///     The int an instruction pushes: <c>iconst_m1</c> to <c>iconst_5</c>, <c>bipush</c> (signed byte) or
    ///     <c>sipush</c> (signed BIG-endian 16-bit). Any other instruction pushes no int.
    /// </summary>
    private static bool TryPushedInt(ReadOnlySpan<byte> code, int at, out int value)
    {
        var opcode = code[at];
        if (opcode is >= IconstM1 and <= Iconst5)
        {
            value = opcode - 3;
            return true;
        }

        if (opcode == Bipush)
        {
            value = (sbyte)code[at + 1];
            return true;
        }

        if (opcode == Sipush)
        {
            value = BinaryPrimitives.ReadInt16BigEndian(code.Slice(at + 1, 2));
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    ///     The text an <c>ldc</c> or <c>ldc_w</c> of a String entry loads. Another instruction, or a constant of another
    ///     kind, is no element; an index that holds no constant refuses the class.
    /// </summary>
    private static bool TryElement(JavaClassFile classFile, string?[] texts, ReadOnlySpan<byte> code, int at,
        out string text)
    {
        int index;
        if (code[at] == Ldc)
        {
            index = code[at + 1];
        }
        else if (code[at] == LdcW)
        {
            index = U2(code, at + 1);
        }
        else
        {
            text = string.Empty;
            return false;
        }

        var tag = classFile.Tag(index);
        if (tag == 0)
        {
            throw NoConstant(at, index);
        }

        if (tag != JavaClassFile.TagString)
        {
            text = string.Empty;
            return false;
        }

        text = Text(classFile, texts, classFile.Reference(index, 0),
            "string constant " + index.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>The field a <c>putstatic</c> names: its class's name, its name and its descriptor.</summary>
    private static JavaStaticField Field(JavaClassFile classFile, string?[] texts, int index, int at)
    {
        Require(classFile, index, JavaClassFile.TagFieldref, at, "a field");
        var classIndex = classFile.Reference(index, 0);
        var nameAndType = classFile.Reference(index, 1);
        return new JavaStaticField(
            Text(classFile, texts, classFile.Reference(classIndex, 0), "a field's class name"),
            Text(classFile, texts, classFile.Reference(nameAndType, 0), "a field's name"),
            Text(classFile, texts, classFile.Reference(nameAndType, 1), "a field's descriptor"));
    }

    /// <summary>An instruction's operand must name a constant of the kind it needs.</summary>
    private static void Require(JavaClassFile classFile, int index, byte tag, int at, string kind)
    {
        var found = classFile.Tag(index);
        if (found == 0)
        {
            throw NoConstant(at, index);
        }

        if (found != tag)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the instruction at code offset {at} of the class initializer names constant pool entry {index}, which is not {kind}"));
        }
    }

    private static InvalidDataException NoConstant(int at, int index)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"the instruction at code offset {at} of the class initializer names constant pool entry {index}, which holds no constant"));
    }

    /// <summary>
    ///     A Utf8 entry's text, decoded strictly (<see cref="JavaModifiedUtf8" />) the first time the walk asks for it and
    ///     kept in <paramref name="texts" />, so that every later request returns the same string.
    /// </summary>
    private static string Text(JavaClassFile classFile, string?[] texts, int utf8Index, string what)
    {
        if (texts[utf8Index] is { } known)
        {
            return known;
        }

        if (!JavaModifiedUtf8.TryDecode(classFile.Utf8Bytes(utf8Index), out var text, out var failureOffset))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{what} (constant pool entry {utf8Index}) is not Java modified UTF-8 at byte {failureOffset} of its text"));
        }

        texts[utf8Index] = text;
        return text;
    }

    private static int U2(ReadOnlySpan<byte> code, int at)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(code.Slice(at, 2));
    }

    /// <summary>The instruction lengths of the class-file format for every opcode whose length is fixed.</summary>
    private static byte[] BuildFixedLengths()
    {
        var lengths = new byte[256];
        Fill(lengths, 0x00, 0x0F, 1);
        lengths[Bipush] = 2;
        lengths[Sipush] = 3;
        lengths[Ldc] = 2;
        lengths[LdcW] = 3;
        lengths[0x14] = 3;
        Fill(lengths, 0x15, 0x19, 2);
        Fill(lengths, 0x1A, 0x35, 1);
        Fill(lengths, 0x36, 0x3A, 2);
        Fill(lengths, 0x3B, 0x83, 1);
        lengths[Iinc] = 3;
        Fill(lengths, 0x85, 0x98, 1);
        Fill(lengths, 0x99, 0xA8, 3);
        lengths[Ret] = 2;
        Fill(lengths, 0xAC, 0xB1, 1);
        Fill(lengths, 0xB2, 0xB8, 3);
        lengths[0xB9] = 5;
        lengths[0xBB] = 3;
        lengths[0xBC] = 2;
        lengths[Anewarray] = 3;
        lengths[0xBE] = 1;
        lengths[0xBF] = 1;
        lengths[0xC0] = 3;
        lengths[0xC1] = 3;
        lengths[0xC2] = 1;
        lengths[0xC3] = 1;
        lengths[0xC5] = 4;
        lengths[0xC6] = 3;
        lengths[0xC7] = 3;
        lengths[0xC8] = 5;
        lengths[0xC9] = 5;
        return lengths;
    }

    private static void Fill(byte[] lengths, int first, int last, byte length)
    {
        for (var opcode = first; opcode <= last; opcode++)
        {
            lengths[opcode] = length;
        }
    }
}
