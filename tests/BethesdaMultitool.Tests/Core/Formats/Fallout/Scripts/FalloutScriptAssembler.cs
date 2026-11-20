using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     Builds a Fallout <c>.INT</c> from bytes for the reader's tests, WITHOUT the reader's code or constants: the
///     layout of REPORT.md part 1 is written out here by hand (BIG-endian; the 42-byte bootstrap; N at 0x2A; 24-byte
///     procedure entries at 0x2E; the identifier table, its terminator, the string table or the single word FFFFFFFF;
///     the init code 802C, push 0, 8003, push start, 8004; then the bodies in procedure order). Procedure 0 is always
///     fourteen dots and shares procedure 1's body, as in every retail script but two.
/// </summary>
internal sealed class FalloutScriptAssembler
{
    /// <summary>The bootstrap of every retail script, its init operand (bytes 0x0C to 0x0F) zero.</summary>
    public const string BootstrapHex =
        "8002" + "C001" + "00000012" + "800D" + "C001" + "00000000" + "8004" + "8010" + "801A" + "8020" + "801A"
        + "8021" + "801A" + "8022" + "801A" + "8023" + "8024" + "8025" + "8026";

    private const string Dots = "..............";

    private readonly List<Entry> _procedures = [];
    private readonly List<string> _identifiers = [];
    private readonly List<string> _strings = [];
    private Dictionary<string, int> _stringOffsets = [];
    private Dictionary<string, int> _identifierOffsets = [];

    /// <summary>When set, only procedure 0 exists, with this body (MIJERKY's shape).</summary>
    public Action<FalloutScriptBody>? OnlyProcedureZero { get; set; }

    /// <summary>When set, the bootstrap's first word is changed to this.</summary>
    public ushort? BootstrapFirstWord { get; set; }

    /// <summary>When set, the string table's terminator word is this instead of FFFFFFFF.</summary>
    public uint? StringTerminator { get; set; }

    /// <summary>Bytes appended after the last body.</summary>
    public byte[] Tail { get; set; } = [];

    /// <summary>Adds a procedure with a body; the first one added is procedure 1.</summary>
    public FalloutScriptAssembler Procedure(string name, Action<FalloutScriptBody> write, uint arguments = 0)
    {
        _procedures.Add(new Entry(name, arguments, write, Placement.Own, 0));
        return this;
    }

    /// <summary>Adds a procedure whose body offset is 0 (SURF.INT's truncated compile).</summary>
    public FalloutScriptAssembler Bodiless(string name)
    {
        _procedures.Add(new Entry(name, 0, null, Placement.Zero, 0));
        return this;
    }

    /// <summary>Adds a procedure whose body offset is the file's length (an empty body).</summary>
    public FalloutScriptAssembler AtEnd(string name)
    {
        _procedures.Add(new Entry(name, 0, null, Placement.End, 0));
        return this;
    }

    /// <summary>Adds a procedure sharing the body of procedure <paramref name="owner" />.</summary>
    public FalloutScriptAssembler Sharing(string name, int owner)
    {
        _procedures.Add(new Entry(name, 0, null, Placement.Shared, owner));
        return this;
    }

    /// <summary>Adds an identifier no procedure names (an exported variable's name).</summary>
    public FalloutScriptAssembler Identifier(string name)
    {
        _identifiers.Add(name);
        return this;
    }

    /// <summary>A string's offset, relative to the string table's size word (valid while building).</summary>
    internal int StringOffset(string text)
    {
        return _stringOffsets[text];
    }

    /// <summary>An identifier's offset, relative to the identifier table's size word (valid while building).</summary>
    internal int IdentifierOffset(string name)
    {
        return _identifierOffsets[name];
    }

    /// <summary>Registers a string a body pushes.</summary>
    internal void UseString(string text)
    {
        if (!_strings.Contains(text))
        {
            _strings.Add(text);
        }
    }

    /// <summary>The file.</summary>
    public byte[] Build()
    {
        // Bodies by procedure index (index 0 is procedure 0's own body only in the one-procedure shape).
        var count = OnlyProcedureZero is null ? _procedures.Count + 1 : 1;
        var bodies = new FalloutScriptBody?[count];
        if (OnlyProcedureZero is { } zero)
        {
            bodies[0] = new FalloutScriptBody(this);
            zero(bodies[0]!);
        }
        else
        {
            for (var i = 0; i < _procedures.Count; i++)
            {
                if (_procedures[i].Write is { } write)
                {
                    bodies[i + 1] = new FalloutScriptBody(this);
                    write(bodies[i + 1]!);
                }
            }
        }

        var names = new List<string> { Dots };
        if (OnlyProcedureZero is null)
        {
            names.AddRange(_procedures.Select(p => p.Name));
        }

        var t = 0x2E + 24 * count;
        var all = names.Concat(_identifiers).ToList();
        var identifiers = Table(all, out var identifierOffsets);
        _identifierOffsets = new Dictionary<string, int>();
        for (var i = 0; i < all.Count; i++)
        {
            _identifierOffsets.TryAdd(all[i], identifierOffsets[i]);
        }

        // S (the identifier terminator) is the table's last word; the string table follows it.
        var s = t + identifiers.Length - 4;
        byte[] strings;
        _stringOffsets = new Dictionary<string, int>();
        if (_strings.Count == 0)
        {
            strings = [0xFF, 0xFF, 0xFF, 0xFF];
        }
        else
        {
            strings = Table(_strings, out var stringOffsets);
            for (var i = 0; i < _strings.Count; i++)
            {
                _stringOffsets[_strings[i]] = stringOffsets[i];
            }

            if (StringTerminator is { } terminator)
            {
                BinaryPrimitives.WriteUInt32BigEndian(strings.AsSpan(strings.Length - 4), terminator);
            }
        }

        var codeStart = s + 4 + strings.Length;
        var position = codeStart + 18;
        var bodyOffsets = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (bodies[i] is { } body)
            {
                bodyOffsets[i] = position;
                position += body.Length;
            }
        }

        var length = position + Tail.Length;
        var file = new byte[length];
        Convert.FromHexString(BootstrapHex).CopyTo(file, 0);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(0x0C), (uint)codeStart);
        if (BootstrapFirstWord is { } first)
        {
            BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(0), first);
        }

        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(0x2A), (uint)count);
        identifiers.CopyTo(file, t);
        strings.CopyTo(file, s + 4);

        // Procedure entries: name offset (relative to T), flags, time, condition, body, arguments.
        for (var i = 0; i < count; i++)
        {
            var at = 0x2E + 24 * i;
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at), (uint)identifierOffsets[i]);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at + 16), (uint)BodyOf(i, bodyOffsets, length));
            var arguments = OnlyProcedureZero is null && i > 0 ? _procedures[i - 1].Arguments : 0;
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at + 20), arguments);
        }

        // The init code: set globals, push start's count, critical done, push start's body, jump.
        var start = OnlyProcedureZero is null ? BodyOf(1, bodyOffsets, length) : bodyOffsets[0];
        Convert.FromHexString("802C" + "C001" + "00000000" + "8003" + "C001" + start.ToString("X8") + "8004")
            .CopyTo(file, codeStart);
        for (var i = 0; i < count; i++)
        {
            bodies[i]?.WriteTo(file, bodyOffsets[i]);
        }

        Tail.CopyTo(file, position);
        return file;
    }

    private int BodyOf(int index, int[] bodyOffsets, int length)
    {
        if (OnlyProcedureZero is not null)
        {
            return bodyOffsets[0];
        }

        if (index == 0)
        {
            return BodyOf(1, bodyOffsets, length);
        }

        var entry = _procedures[index - 1];
        return entry.Placement switch
        {
            Placement.Zero => 0,
            Placement.End => length,
            Placement.Shared => BodyOf(entry.Owner, bodyOffsets, length),
            _ => bodyOffsets[index]
        };
    }

    /// <summary>A table: u32 size, entries (u16 length, text NUL-padded to an even length), FFFFFFFF.</summary>
    /// <param name="texts">The entries.</param>
    /// <param name="offsets">Each entry's text offset, relative to the size word.</param>
    private static byte[] Table(IReadOnlyList<string> texts, out List<int> offsets)
    {
        var body = new List<byte>();
        offsets = [];
        foreach (var text in texts)
        {
            var length = (text.Length + 2) & ~1;
            offsets.Add(4 + body.Count + 2);
            body.Add((byte)(length >> 8));
            body.Add((byte)length);
            var bytes = new byte[length];
            Encoding.Latin1.GetBytes(text).CopyTo(bytes, 0);
            body.AddRange(bytes);
        }

        var table = new byte[4 + body.Count + 4];
        BinaryPrimitives.WriteUInt32BigEndian(table, (uint)body.Count);
        body.CopyTo(table, 4);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(table.Length - 4), 0xFFFFFFFF);
        return table;
    }

    private enum Placement
    {
        Own,
        Zero,
        End,
        Shared
    }

    private sealed record Entry(
        string Name, uint Arguments, Action<FalloutScriptBody>? Write, Placement Placement, int Owner);
}
