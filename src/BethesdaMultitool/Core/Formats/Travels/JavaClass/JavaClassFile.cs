using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.JavaClass;

/// <summary>One method of a class: its access flags, its name and descriptor entries, and where its code lies.</summary>
/// <param name="AccessFlags">The method's access flags.</param>
/// <param name="NameIndex">The constant pool index of its name, a Utf8 entry.</param>
/// <param name="DescriptorIndex">The constant pool index of its descriptor, a Utf8 entry.</param>
/// <param name="CodeOffset">The file offset of its code array, or -1 when it has no Code attribute.</param>
/// <param name="CodeLength">The length of its code array, 0 when it has none.</param>
internal sealed record JavaClassMethod(int AccessFlags, int NameIndex, int DescriptorIndex, int CodeOffset, int CodeLength);

/// <summary>
///     A minimal reader of one Java class file, as a J2ME MIDlet ships it: the constant pool and each method's code, so
///     that string constants and the order a method stores them can be read as DATA. Nothing is loaded, linked, verified
///     or run. Every multi-byte field is BIG-endian (the class-file format's own byte order, like the J2ME games' data
///     tables).
///     <para>
///         <b>Refused, never thrown:</b> <see cref="TryParse" /> returns false with a reason for a file over
///         <see cref="MaximumClassBytes" />, shorter than its 10-byte header, without the magic <c>CA FE BA BE</c>, of a
///         major version outside <see cref="MinimumMajorVersion" /> to <see cref="MaximumMajorVersion" /> or a version
///         45 below <see cref="MinimumMinorVersionOf45" /> (whose Code attribute has an older layout), with a
///         constant pool tag this reader does not know, a Long or Double in the pool's last slot, a reference inside the
///         pool or from the class, a field or a method to an entry that does not exist or is of the wrong kind, a count
///         or a length that runs past the bytes, a Code attribute whose parts do not add up to its length, a method with
///         two Code attributes, or bytes left after the last attribute. Every bound is checked before the read it guards.
///     </para>
///     <para>
///         <b>Lazy text.</b> Utf8 entries are framed while parsing and decoded only when a caller asks
///         (<see cref="JavaModifiedUtf8" />), so an odd constant nobody uses never stops the reader.
///     </para>
///     <para>
///         <b>Clean room.</b> Written from the published class-file format; the game's classes were read with javap
///         only to learn what they hold, and nothing of them is transliterated here.
///     </para>
/// </summary>
internal sealed class JavaClassFile
{
    /// <summary>The magic number every class file starts with.</summary>
    public const uint Magic = 0xCAFEBABE;

    /// <summary>The oldest major version read (JDK 1.0.2 and 1.1, which J2ME preverified classes keep).</summary>
    public const int MinimumMajorVersion = 45;

    /// <summary>The oldest minor version read when the major version is 45 (45.3, the Code layout read here).</summary>
    public const int MinimumMinorVersionOf45 = 3;

    /// <summary>The newest major version read (the last before constant pool tags 15 to 20 and invokedynamic).</summary>
    public const int MaximumMajorVersion = 50;

    /// <summary>The largest class file read, 1 MiB (the largest staged J2ME class is 44,511 bytes).</summary>
    public const int MaximumClassBytes = 1 << 20;

    /// <summary>Constant pool tag of a modified UTF-8 string.</summary>
    public const byte TagUtf8 = 1;

    /// <summary>Constant pool tag of a 4-byte integer.</summary>
    public const byte TagInteger = 3;

    /// <summary>Constant pool tag of a 4-byte float.</summary>
    public const byte TagFloat = 4;

    /// <summary>Constant pool tag of an 8-byte long, which takes two slots.</summary>
    public const byte TagLong = 5;

    /// <summary>Constant pool tag of an 8-byte double, which takes two slots.</summary>
    public const byte TagDouble = 6;

    /// <summary>Constant pool tag of a class reference (its name, a Utf8 entry).</summary>
    public const byte TagClass = 7;

    /// <summary>Constant pool tag of a string constant (its text, a Utf8 entry).</summary>
    public const byte TagString = 8;

    /// <summary>Constant pool tag of a field reference (a Class and a NameAndType).</summary>
    public const byte TagFieldref = 9;

    /// <summary>Constant pool tag of a method reference (a Class and a NameAndType).</summary>
    public const byte TagMethodref = 10;

    /// <summary>Constant pool tag of an interface method reference (a Class and a NameAndType).</summary>
    public const byte TagInterfaceMethodref = 11;

    /// <summary>Constant pool tag of a name and type (two Utf8 entries).</summary>
    public const byte TagNameAndType = 12;

    /// <summary>The smallest class file: magic, two versions and the constant pool count.</summary>
    private const int HeaderBytes = 10;

    private readonly ReadOnlyMemory<byte> _bytes;
    private readonly byte[] _tags;
    private readonly int[] _bodies;

    private JavaClassFile(ReadOnlyMemory<byte> bytes, byte[] tags, int[] bodies, int minorVersion, int majorVersion,
        int thisClassIndex, ImmutableArray<JavaClassMethod> methods)
    {
        _bytes = bytes;
        _tags = tags;
        _bodies = bodies;
        MinorVersion = minorVersion;
        MajorVersion = majorVersion;
        ConstantPoolCount = tags.Length;
        ThisClassIndex = thisClassIndex;
        Methods = methods;
    }

    /// <summary>The class's minor version.</summary>
    public int MinorVersion { get; }

    /// <summary>The class's major version (45 to 50).</summary>
    public int MajorVersion { get; }

    /// <summary>The constant pool count as stored: the entries are numbered 1 to this minus 1.</summary>
    public int ConstantPoolCount { get; }

    /// <summary>The pool index of the Class entry naming this class.</summary>
    public int ThisClassIndex { get; }

    /// <summary>The methods, in file order.</summary>
    public ImmutableArray<JavaClassMethod> Methods { get; }

    /// <summary>Parses a class file.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="classFile">The parsed class, or null.</param>
    /// <param name="refusal">Why the bytes are not a class this reader reads, or null.</param>
    /// <returns>Whether the bytes parse.</returns>
    public static bool TryParse(ReadOnlyMemory<byte> bytes, [NotNullWhen(true)] out JavaClassFile? classFile,
        [NotNullWhen(false)] out string? refusal)
    {
        classFile = null;
        if (bytes.Length > MaximumClassBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the file is {bytes.Length} bytes, over the {MaximumClassBytes} bytes a class is read to");
            return false;
        }

        try
        {
            classFile = Parse(bytes);
            refusal = null;
            return true;
        }
        catch (InvalidDataException error)
        {
            refusal = error.Message;
            return false;
        }
    }

    /// <summary>
    ///     The tag of pool entry <paramref name="index" />, or 0 when the index names no constant: 0, past the pool, or the
    ///     second slot of a Long or Double.
    /// </summary>
    /// <param name="index">The pool index.</param>
    /// <returns>The tag, or 0.</returns>
    public byte Tag(int index)
    {
        return TagAt(_tags, index);
    }

    /// <summary>
    ///     The pool index stored in a Class, String, Fieldref, Methodref, InterfaceMethodref or NameAndType entry:
    ///     <paramref name="field" /> 0 is the first u2 of its body (a Class's or String's Utf8; a member reference's Class;
    ///     a NameAndType's name), 1 the second (a member reference's NameAndType; a NameAndType's descriptor). The parse
    ///     has checked that it names an entry of the right kind.
    /// </summary>
    /// <param name="index">The pool index of the referring entry.</param>
    /// <param name="field">0 or 1.</param>
    /// <returns>The pool index it stores.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The entry is of another kind, or the field does not exist.</exception>
    public int Reference(int index, int field)
    {
        var references = ReferenceCount(Tag(index));
        if (references == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The entry holds no reference.");
        }

        if (field < 0 || field >= references)
        {
            throw new ArgumentOutOfRangeException(nameof(field), field, "The entry holds no such reference.");
        }

        return BinaryPrimitives.ReadUInt16BigEndian(_bytes.Span.Slice(_bodies[index] + 2 * field, 2));
    }

    /// <summary>The bytes of a Utf8 entry (without its length), or an empty span for any other index.</summary>
    /// <param name="index">The pool index.</param>
    /// <returns>The bytes.</returns>
    public ReadOnlySpan<byte> Utf8Bytes(int index)
    {
        return Tag(index) == TagUtf8 ? Utf8At(_bytes.Span, _bodies, index) : ReadOnlySpan<byte>.Empty;
    }

    /// <summary>Whether entry <paramref name="index" /> is a Utf8 entry whose bytes are exactly <paramref name="bytes" />.</summary>
    /// <param name="index">The pool index.</param>
    /// <param name="bytes">The bytes compared.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Utf8Is(int index, ReadOnlySpan<byte> bytes)
    {
        return Tag(index) == TagUtf8 && Utf8Bytes(index).SequenceEqual(bytes);
    }

    /// <summary>A method's code array, or an empty span when it has none.</summary>
    /// <param name="method">A method of this class.</param>
    /// <returns>The code.</returns>
    public ReadOnlySpan<byte> Code(JavaClassMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (method.CodeOffset < 0)
        {
            return ReadOnlySpan<byte>.Empty;
        }

        return _bytes.Span.Slice(method.CodeOffset, method.CodeLength);
    }

    /// <summary>Walks the file in the class-file order; every failed check throws <see cref="InvalidDataException" />.</summary>
    private static JavaClassFile Parse(ReadOnlyMemory<byte> memory)
    {
        var span = memory.Span;
        if (span.Length < HeaderBytes)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"the file is {span.Length} bytes, shorter than a class file's 10-byte header"));
        }

        var cursor = new Cursor(span);
        if (cursor.U4("the magic number") != Magic)
        {
            throw Refuse("the file does not start with CA FE BA BE, a class file's magic number");
        }

        var minor = cursor.U2("the minor version");
        var major = cursor.U2("the major version");
        if (major is < MinimumMajorVersion or > MaximumMajorVersion)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"class version {major}.{minor} is outside 45 to 50, the versions this reader reads"));
        }

        if (major == MinimumMajorVersion && minor < MinimumMinorVersionOf45)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"class version 45.{minor} predates 45.3, whose Code layout this reader reads"));
        }

        var count = cursor.U2("the constant pool count");
        if (count == 0)
        {
            throw Refuse("the constant pool count is 0; it counts the entries plus one");
        }

        // The smallest entry is 3 bytes, so the count is bounded by the bytes left before anything is allocated.
        if ((long)(count - 1) * 3 > cursor.Remaining)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"a constant pool of {count - 1} entries needs at least {(long)(count - 1) * 3} bytes at byte 10, past the {span.Length}-byte file"));
        }

        var tags = new byte[count];
        var bodies = new int[count];
        ReadPool(ref cursor, tags, bodies);
        CheckPool(span, tags, bodies);

        _ = cursor.U2("the access flags");
        var thisClass = cursor.U2("this_class");
        RequireKind(tags, thisClass, TagClass, "this_class");
        var superClass = cursor.U2("super_class");
        if (superClass != 0)
        {
            RequireKind(tags, superClass, TagClass, "super_class");
        }

        var interfaces = cursor.U2("the interface count");
        cursor.RequireCount(interfaces, 2, "interfaces");
        for (var i = 0; i < interfaces; i++)
        {
            RequireKind(tags, cursor.U2("an interface"), TagClass, "an interface");
        }

        var fields = cursor.U2("the field count");
        cursor.RequireCount(fields, 8, "fields");
        for (var f = 0; f < fields; f++)
        {
            _ = ReadMember(ref cursor, span, tags, bodies, "field", f);
        }

        var methodCount = cursor.U2("the method count");
        cursor.RequireCount(methodCount, 8, "methods");
        var methods = ImmutableArray.CreateBuilder<JavaClassMethod>(methodCount);
        for (var m = 0; m < methodCount; m++)
        {
            methods.Add(ReadMember(ref cursor, span, tags, bodies, "method", m));
        }

        var attributes = cursor.U2("the class attribute count");
        cursor.RequireCount(attributes, 6, "attributes");
        for (var a = 0; a < attributes; a++)
        {
            RequireKind(tags, cursor.U2("an attribute name"), TagUtf8, "an attribute name");
            SkipAttributeBody(ref cursor, span.Length);
        }

        if (cursor.Position != span.Length)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"the class ends at byte {cursor.Position} but the file is {span.Length} bytes"));
        }

        return new JavaClassFile(memory, tags, bodies, minor, major, thisClass, methods.MoveToImmutable());
    }

    /// <summary>Frames the pool entries 1 to count - 1 (their text is not decoded).</summary>
    private static void ReadPool(ref Cursor cursor, byte[] tags, int[] bodies)
    {
        var count = tags.Length;
        var index = 1;
        while (index < count)
        {
            var tagAt = cursor.Position;
            var what = "constant pool entry " + index.ToString(CultureInfo.InvariantCulture);
            var tag = (byte)cursor.U1(what);
            bodies[index] = cursor.Position;
            switch (tag)
            {
                case TagUtf8:
                    var length = cursor.U2(what);
                    cursor.Skip(length, what);
                    break;
                case TagInteger or TagFloat:
                    cursor.Skip(4, what);
                    break;
                case TagLong or TagDouble:
                    if (index == count - 1)
                    {
                        throw Refuse(string.Create(CultureInfo.InvariantCulture,
                            $"the Long or Double at entry {index}, the pool's last, needs a second slot"));
                    }

                    cursor.Skip(8, what);
                    break;
                case TagClass or TagString:
                    cursor.Skip(2, what);
                    break;
                case TagFieldref or TagMethodref or TagInterfaceMethodref or TagNameAndType:
                    cursor.Skip(4, what);
                    break;
                default:
                    throw Refuse(string.Create(CultureInfo.InvariantCulture,
                        $"constant pool tag {tag} at entry {index} (byte {tagAt})"));
            }

            tags[index] = tag;
            index += tag is TagLong or TagDouble ? 2 : 1;
        }
    }

    /// <summary>Checks every reference inside the pool: its index names an entry of the kind the referring entry needs.</summary>
    private static void CheckPool(ReadOnlySpan<byte> span, byte[] tags, int[] bodies)
    {
        for (var entry = 1; entry < tags.Length; entry++)
        {
            switch (tags[entry])
            {
                case TagClass or TagString:
                    RequirePoolKind(span, tags, bodies, entry, 0, TagUtf8);
                    break;
                case TagFieldref or TagMethodref or TagInterfaceMethodref:
                    RequirePoolKind(span, tags, bodies, entry, 0, TagClass);
                    RequirePoolKind(span, tags, bodies, entry, 1, TagNameAndType);
                    break;
                case TagNameAndType:
                    RequirePoolKind(span, tags, bodies, entry, 0, TagUtf8);
                    RequirePoolKind(span, tags, bodies, entry, 1, TagUtf8);
                    break;
            }
        }
    }

    /// <summary>One reference of pool entry <paramref name="entry" /> must name an entry of <paramref name="kind" />.</summary>
    private static void RequirePoolKind(ReadOnlySpan<byte> span, byte[] tags, int[] bodies, int entry, int field,
        byte kind)
    {
        int target = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(bodies[entry] + 2 * field, 2));
        if (TagAt(tags, target) != kind)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"constant pool entry {entry} refers to entry {target}, which is not a {KindName(kind)} entry"));
        }
    }

    /// <summary>A reference from the class, a field, a method or an attribute must name an entry of a kind.</summary>
    private static void RequireKind(byte[] tags, int target, byte kind, string what)
    {
        if (TagAt(tags, target) != kind)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"{what} refers to entry {target}, which is not a {KindName(kind)} entry"));
        }
    }

    /// <summary>
    ///     Reads one field or method: flags, name, descriptor and attributes; a method's attribute named <c>Code</c> is
    ///     parsed, every other attribute (and every attribute of a field) skipped by its length.
    /// </summary>
    /// <returns>The member (a field's code offset is always -1).</returns>
    private static JavaClassMethod ReadMember(ref Cursor cursor, ReadOnlySpan<byte> span, byte[] tags, int[] bodies,
        string kind, int number)
    {
        var label = kind + " " + number.ToString(CultureInfo.InvariantCulture);
        var flags = cursor.U2("the access flags of " + label);
        var name = cursor.U2("the name of " + label);
        RequireKind(tags, name, TagUtf8, "the name of " + label);
        var descriptor = cursor.U2("the descriptor of " + label);
        RequireKind(tags, descriptor, TagUtf8, "the descriptor of " + label);
        var attributes = cursor.U2("the attribute count of " + label);
        cursor.RequireCount(attributes, 6, "attributes");
        var isMethod = string.Equals(kind, "method", StringComparison.Ordinal);
        var codeOffset = -1;
        var codeLength = 0;
        for (var a = 0; a < attributes; a++)
        {
            var nameIndex = cursor.U2("an attribute name");
            RequireKind(tags, nameIndex, TagUtf8, "an attribute name");
            if (!isMethod || !Utf8At(span, bodies, nameIndex).SequenceEqual("Code"u8))
            {
                SkipAttributeBody(ref cursor, span.Length);
                continue;
            }

            var length = AttributeLength(ref cursor, span.Length);
            if (codeOffset >= 0)
            {
                throw Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"method {number} has two Code attributes"));
            }

            (codeOffset, codeLength) = ReadCode(ref cursor, tags, number, length);
        }

        return new JavaClassMethod(flags, name, descriptor, codeOffset, codeLength);
    }

    /// <summary>
    ///     Reads a u4 attribute length and checks it against the bytes left in the file (compared unsigned, so a length
    ///     of 0xFFFFFFFF never turns negative).
    /// </summary>
    private static int AttributeLength(ref Cursor cursor, int fileLength)
    {
        var length = cursor.U4("an attribute length");
        if (length > (uint)cursor.Remaining)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"an attribute of {length} bytes at byte {cursor.Position} runs past the {fileLength}-byte file"));
        }

        return (int)length;
    }

    /// <summary>Skips an attribute's length and body (its name already read and checked).</summary>
    private static void SkipAttributeBody(ref Cursor cursor, int fileLength)
    {
        cursor.Skip(AttributeLength(ref cursor, fileLength), "an attribute");
    }

    /// <summary>Reads a method's Code attribute body (its 6-byte header already read) and returns where its code lies.</summary>
    private static (int Offset, int Length) ReadCode(ref Cursor cursor, byte[] tags, int method, int length)
    {
        var end = cursor.Position + length;
        if (length < 12)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"method {method}'s Code attribute is {length} bytes, shorter than 12"));
        }

        _ = cursor.U2("max_stack");
        _ = cursor.U2("max_locals");
        var codeLength = cursor.U4("the code length");
        if (codeLength is < 1 or > 65_535)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"method {method}'s code length {codeLength} is outside 1 to 65,535"));
        }

        if (8L + codeLength + 2 > length)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"method {method}'s code of {codeLength} bytes runs past its {length}-byte Code attribute"));
        }

        var codeOffset = cursor.Position;
        cursor.Skip(codeLength, "the code");
        var handlers = cursor.U2("the exception table length");
        if (8L + codeLength + 2 + 8L * handlers + 2 > length)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"method {method}'s exception table runs past its Code attribute"));
        }

        cursor.Skip(8L * handlers, "the exception table");
        var subAttributes = cursor.U2("the Code attribute count");
        for (var s = 0; s < subAttributes; s++)
        {
            // Every header still to come must fit in what is left of the Code attribute, not merely of the file.
            var left = subAttributes - s;
            if (6L * left > end - cursor.Position)
            {
                throw Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"{left} Code sub-attributes need at least {6L * left} bytes at byte {cursor.Position}, past its method's Code attribute"));
            }

            RequireKind(tags, cursor.U2("an attribute name"), TagUtf8, "an attribute name");
            var subLength = cursor.U4("a Code sub-attribute length");
            if (subLength > end - cursor.Position)
            {
                throw Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"a Code sub-attribute of {subLength} bytes at byte {cursor.Position} runs past its method's Code attribute"));
            }

            cursor.Skip(subLength, "a Code sub-attribute");
        }

        if (cursor.Position != end)
        {
            throw Refuse(string.Create(CultureInfo.InvariantCulture,
                $"method {method}'s Code attribute ends at byte {cursor.Position}, not at byte {end}"));
        }

        return (codeOffset, (int)codeLength);
    }

    /// <summary>The bytes of a framed Utf8 entry (the pool walk checked its length against the file).</summary>
    private static ReadOnlySpan<byte> Utf8At(ReadOnlySpan<byte> span, int[] bodies, int index)
    {
        var body = bodies[index];
        return span.Slice(body + 2, BinaryPrimitives.ReadUInt16BigEndian(span.Slice(body, 2)));
    }

    /// <summary>The tag of a pool index, 0 for none.</summary>
    private static byte TagAt(byte[] tags, int index)
    {
        return index >= 1 && index < tags.Length ? tags[index] : (byte)0;
    }

    /// <summary>How many pool references an entry of a tag stores.</summary>
    private static int ReferenceCount(byte tag)
    {
        return tag switch
        {
            TagClass or TagString => 1,
            TagFieldref or TagMethodref or TagInterfaceMethodref or TagNameAndType => 2,
            _ => 0
        };
    }

    /// <summary>The word a message uses for a tag.</summary>
    private static string KindName(byte kind)
    {
        return kind switch
        {
            TagUtf8 => "Utf8",
            TagClass => "Class",
            TagNameAndType => "NameAndType",
            _ => "known"
        };
    }

    private static InvalidDataException Refuse(string message)
    {
        return new InvalidDataException(message);
    }

    /// <summary>A bounds-checked BIG-endian reader over the file: every read checks the bytes it needs first.</summary>
    private ref struct Cursor
    {
        private readonly ReadOnlySpan<byte> _span;

        public Cursor(ReadOnlySpan<byte> span)
        {
            _span = span;
            Position = 0;
        }

        public int Position { get; private set; }

        public readonly int Remaining => _span.Length - Position;

        public int U1(string what)
        {
            Need(1, what);
            int value = _span[Position];
            Position += 1;
            return value;
        }

        public int U2(string what)
        {
            Need(2, what);
            int value = BinaryPrimitives.ReadUInt16BigEndian(_span.Slice(Position, 2));
            Position += 2;
            return value;
        }

        public uint U4(string what)
        {
            Need(4, what);
            var value = BinaryPrimitives.ReadUInt32BigEndian(_span.Slice(Position, 4));
            Position += 4;
            return value;
        }

        public void Skip(long count, string what)
        {
            Need(count, what);
            Position += (int)count;
        }

        public readonly void RequireCount(int count, int each, string what)
        {
            if ((long)count * each > Remaining)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{count} {what} need at least {(long)count * each} bytes at byte {Position}, past the {_span.Length}-byte file"));
            }
        }

        private readonly void Need(long count, string what)
        {
            if (count > Remaining)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{count} bytes of {what} at byte {Position} run past the {_span.Length}-byte file"));
            }
        }
    }
}
