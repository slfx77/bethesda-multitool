using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass;

/// <summary>
///     A minimal class file written by hand from the class-file layout (BIG-endian), version 45.3 like the J2ME games',
///     whose class initializer builds a String[] literal and stores it in a static field; no compiler or game produced a
///     byte of it.
/// </summary>
/// <remarks>
///     <para>
///         <b>The base class</b> (<see cref="BaseHex" />, 213 bytes): class <c>T</c>, super <c>java/lang/Object</c>, one
///         static field <c>n</c> of type <c>[Ljava/lang/String;</c>, one method <c>&lt;clinit&gt;()V</c> whose 23-byte
///         code builds { "A", "B", "C" } and stores it in <c>T.n</c>. Pool count 20 (entries 1 to 19, bytes 10 to 141):
///         #1 Utf8 T, #2 Class #1, #3 Utf8 java/lang/Object, #4 Class #3, #5 Utf8 java/lang/String, #6 Class #5, #7 Utf8
///         n, #8 Utf8 [Ljava/lang/String;, #9 NameAndType #7:#8, #10 Fieldref #2.#9, #11 to #13 Utf8 A, B, C, #14 to #16
///         String #11 to #13, #17 Utf8 &lt;clinit&gt;, #18 Utf8 ()V, #19 Utf8 Code. Then flags, this #2 (byte 144), super
///         #4 (146), 0 interfaces (148), 1 field (150; its name at 154, descriptor at 156, attribute count at 158),
///         1 method (160; flags 162, name 164, descriptor 166, attribute count 168), its Code attribute (name 170, length
///         35 at 172, max_stack 176, max_locals 178, code length 23 at 180, the code at 184 to 206, exception table length
///         207, Code attribute count 209) and the class attribute count (211).
///     </para>
///     <para>
///         The code: <c>iconst_3</c> (184), <c>anewarray #6</c> (185), then for k = 0, 1, 2 <c>dup</c>,
///         <c>iconst_k</c>, <c>ldc #14+k</c>, <c>aastore</c> (the ldc operands at 191, 196 and 201), then
///         <c>putstatic #10</c> (203, its operand at 204 and 205) and <c>return</c> (206).
///     </para>
/// </remarks>
internal static class JavaClassBytes
{
    /// <summary>The base class, as hex with spaces for reading (see the type remarks).</summary>
    public const string BaseHex =
        // magic, minor 3, major 45, constant_pool_count 20
        "CA FE BA BE 00 03 00 2D 00 14 " +
        // #1 Utf8 "T", #2 Class #1
        "01 00 01 54 07 00 01 " +
        // #3 Utf8 "java/lang/Object", #4 Class #3
        "01 00 10 6A 61 76 61 2F 6C 61 6E 67 2F 4F 62 6A 65 63 74 07 00 03 " +
        // #5 Utf8 "java/lang/String", #6 Class #5
        "01 00 10 6A 61 76 61 2F 6C 61 6E 67 2F 53 74 72 69 6E 67 07 00 05 " +
        // #7 Utf8 "n", #8 Utf8 "[Ljava/lang/String;"
        "01 00 01 6E 01 00 13 5B 4C 6A 61 76 61 2F 6C 61 6E 67 2F 53 74 72 69 6E 67 3B " +
        // #9 NameAndType #7:#8, #10 Fieldref #2.#9
        "0C 00 07 00 08 09 00 02 00 09 " +
        // #11-#13 Utf8 "A" "B" "C", #14-#16 String #11-#13
        "01 00 01 41 01 00 01 42 01 00 01 43 08 00 0B 08 00 0C 08 00 0D " +
        // #17 Utf8 "<clinit>", #18 Utf8 "()V", #19 Utf8 "Code"
        "01 00 08 3C 63 6C 69 6E 69 74 3E 01 00 03 28 29 56 01 00 04 43 6F 64 65 " +
        // access 0x0021, this #2, super #4, interfaces 0
        "00 21 00 02 00 04 00 00 " +
        // fields 1: ACC_STATIC, name #7, descriptor #8, attributes 0
        "00 01 00 08 00 07 00 08 00 00 " +
        // methods 1: ACC_STATIC, name #17, descriptor #18, attributes 1
        "00 01 00 08 00 11 00 12 00 01 " +
        // Code: name #19, length 35, max_stack 4, max_locals 0, code_length 23
        "00 13 00 00 00 23 00 04 00 00 00 00 00 17 " +
        // code: iconst_3; anewarray #6; (dup, iconst_k, ldc #14+k, aastore) x 3; putstatic #10; return
        "06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A B1 " +
        // exception_table_length 0, Code attributes 0, class attributes 0
        "00 00 00 00 00 00";

    /// <summary>The base class's code array (bytes 184 to 206), as hex.</summary>
    public const string BaseCodeHex = "06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A B1";

    /// <summary>
    ///     A code array of two literals (added by the review): the base code's first 22 bytes (offsets 0 to 21, up to
    ///     and with its <c>putstatic #10</c>) twice, then <c>return</c> at 44; 45 bytes, the anchors at 1 and 23.
    /// </summary>
    public const string TwoListsCodeHex =
        "06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A " +
        "06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 B3 00 0A B1";

    /// <summary>The base class, a new array per call.</summary>
    /// <returns>The 213 bytes.</returns>
    public static byte[] Base()
    {
        return Hex(BaseHex);
    }

    /// <summary>
    ///     The base class with two class initializers (added by the review): the method count at 160 becomes 2 and a
    ///     copy of method 0's 49 bytes (162 to 210: flags, name #17, descriptor #18, its whole Code attribute) is inserted
    ///     at 211, before the class attribute count, which moves to 260; 262 bytes. Both methods are
    ///     <c>&lt;clinit&gt;()V</c>, a class a Java virtual machine rejects.
    /// </summary>
    /// <returns>The 262 bytes.</returns>
    public static byte[] TwoInitializers()
    {
        return Splice(Patch(Base(), 160, "00 02"), 211, 0,
            "00 08 00 11 00 12 00 01 00 13 00 00 00 23 00 04 00 00 00 00 00 17 " + BaseCodeHex + " 00 00 00 00");
    }

    /// <summary>A copy of <paramref name="source" /> with the bytes from <paramref name="offset" /> overwritten.</summary>
    /// <param name="source">The bytes.</param>
    /// <param name="offset">Where the new bytes start.</param>
    /// <param name="hex">The new bytes, as hex.</param>
    /// <returns>The copy.</returns>
    public static byte[] Patch(byte[] source, int offset, string hex)
    {
        ArgumentNullException.ThrowIfNull(source);
        var patch = Hex(hex);
        var copy = source.ToArray();
        patch.CopyTo(copy, offset);
        return copy;
    }

    /// <summary>A copy of <paramref name="source" /> with <paramref name="removed" /> bytes at an offset replaced.</summary>
    /// <param name="source">The bytes.</param>
    /// <param name="offset">Where the replaced bytes start.</param>
    /// <param name="removed">How many bytes are removed there.</param>
    /// <param name="hex">The bytes inserted there, as hex.</param>
    /// <returns>The copy.</returns>
    public static byte[] Splice(byte[] source, int offset, int removed, string hex)
    {
        ArgumentNullException.ThrowIfNull(source);
        return [.. source[..offset], .. Hex(hex), .. source[(offset + removed)..]];
    }

    /// <summary>The base class with its code array replaced and the Code attribute's and the code's lengths fixed.</summary>
    /// <param name="codeHex">The new code, as hex.</param>
    /// <returns>The class.</returns>
    public static byte[] WithCode(string codeHex)
    {
        var baseBytes = Base();
        var code = Hex(codeHex);
        return
        [
            .. baseBytes[..172], .. U4(12 + code.Length), .. baseBytes[176..180], .. U4(code.Length), .. code,
            .. baseBytes[207..]
        ];
    }

    /// <summary>
    ///     The base class's shape for any number of elements: class <paramref name="className" />, its static field
    ///     <paramref name="fieldName" />, and a class initializer that stores the elements in it (pool count 14 + 2n; the
    ///     elements' Utf8 entries are #11 to #10+n, their String entries #11+n to #10+2n, then &lt;clinit&gt;, ()V and
    ///     Code). For n = 3 and "T", "n", "A", "B", "C" it is <see cref="Base" /> byte for byte.
    /// </summary>
    /// <param name="className">The class's name.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <param name="elements">The elements, at least one.</param>
    /// <returns>The class.</returns>
    public static byte[] StringArrayClass(string className, string fieldName, IReadOnlyList<string> elements)
    {
        ArgumentNullException.ThrowIfNull(className);
        ArgumentNullException.ThrowIfNull(fieldName);
        ArgumentNullException.ThrowIfNull(elements);
        var n = elements.Count;
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);

        var bytes = new List<byte>(Hex("CA FE BA BE 00 03 00 2D"));
        AddU2(bytes, 14 + 2 * n);
        AddUtf8(bytes, className);
        AddEntry(bytes, 0x07, 1);
        AddUtf8(bytes, "java/lang/Object");
        AddEntry(bytes, 0x07, 3);
        AddUtf8(bytes, "java/lang/String");
        AddEntry(bytes, 0x07, 5);
        AddUtf8(bytes, fieldName);
        AddUtf8(bytes, "[Ljava/lang/String;");
        AddEntry(bytes, 0x0C, 7, 8);
        AddEntry(bytes, 0x09, 2, 9);
        foreach (var element in elements)
        {
            AddUtf8(bytes, element);
        }

        for (var k = 0; k < n; k++)
        {
            AddEntry(bytes, 0x08, 11 + k);
        }

        AddUtf8(bytes, "<clinit>");
        AddUtf8(bytes, "()V");
        AddUtf8(bytes, "Code");
        bytes.AddRange(Hex("00 21 00 02 00 04 00 00 00 01 00 08 00 07 00 08 00 00 00 01 00 08"));
        AddU2(bytes, 11 + 2 * n);
        AddU2(bytes, 12 + 2 * n);
        AddU2(bytes, 1);
        AddU2(bytes, 13 + 2 * n);

        var code = new List<byte>();
        AddPush(code, n);
        code.AddRange(Hex("BD 00 06"));
        for (var k = 0; k < n; k++)
        {
            code.Add(0x59);
            AddPush(code, k);
            var stringIndex = 11 + n + k;
            if (stringIndex <= 255)
            {
                code.Add(0x12);
                code.Add((byte)stringIndex);
            }
            else
            {
                code.Add(0x13);
                AddU2(code, stringIndex);
            }

            code.Add(0x53);
        }

        code.AddRange(Hex("B3 00 0A B1"));
        bytes.AddRange(U4(12 + code.Count));
        AddU2(bytes, 4);
        AddU2(bytes, 0);
        bytes.AddRange(U4(code.Count));
        bytes.AddRange(code);
        bytes.AddRange(Hex("00 00 00 00 00 00"));
        return [.. bytes];
    }

    /// <summary>Hex with optional spaces as bytes.</summary>
    /// <param name="hex">The hex.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Hex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        return Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    private static byte[] U4(int value)
    {
        return [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    private static void AddU2(List<byte> bytes, int value)
    {
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }

    private static void AddUtf8(List<byte> bytes, string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        bytes.Add(0x01);
        AddU2(bytes, payload.Length);
        bytes.AddRange(payload);
    }

    private static void AddEntry(List<byte> bytes, byte tag, int first)
    {
        bytes.Add(tag);
        AddU2(bytes, first);
    }

    private static void AddEntry(List<byte> bytes, byte tag, int first, int second)
    {
        bytes.Add(tag);
        AddU2(bytes, first);
        AddU2(bytes, second);
    }

    /// <summary>The shortest push of an int: <c>iconst_v</c> to 5, <c>bipush</c> to 127, else <c>sipush</c>.</summary>
    private static void AddPush(List<byte> code, int value)
    {
        if (value <= 5)
        {
            code.Add((byte)(0x03 + value));
        }
        else if (value <= 127)
        {
            code.Add(0x10);
            code.Add((byte)value);
        }
        else
        {
            code.Add(0x11);
            AddU2(code, value);
        }
    }
}
