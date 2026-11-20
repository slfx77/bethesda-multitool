using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     One procedure body for <see cref="FalloutScriptAssembler" />: words and pushes written BIG-endian by hand,
///     labels resolved to absolute file offsets when the file is laid out. The push words are written as numbers here
///     (C001, A001, 9001), never taken from the reader.
/// </summary>
internal sealed class FalloutScriptBody(FalloutScriptAssembler assembler)
{
    private readonly List<(int At, Func<int, uint> Value)> _fixups = [];
    private readonly Dictionary<string, int> _labels = [];
    private readonly List<byte> _bytes = [];

    /// <summary>Bytes the body occupies.</summary>
    public int Length => _bytes.Count;

    /// <summary>Writes a bare instruction word.</summary>
    public FalloutScriptBody Word(ushort word)
    {
        _bytes.Add((byte)(word >> 8));
        _bytes.Add((byte)word);
        return this;
    }

    /// <summary>Writes raw bytes (a broken word, a cut operand).</summary>
    public FalloutScriptBody Raw(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>C001 and a 32-bit integer.</summary>
    public FalloutScriptBody Int(int value)
    {
        return Push(0xC001, unchecked((uint)value));
    }

    /// <summary>A001 and the bits of a 32-bit float.</summary>
    public FalloutScriptBody Float(float value)
    {
        return Push(0xA001, BitConverter.SingleToUInt32Bits(value));
    }

    /// <summary>9001 and the offset of a string-table entry (relative to the table's size word).</summary>
    public FalloutScriptBody String(string text)
    {
        assembler.UseString(text);
        Word(0x9001);
        _fixups.Add((_bytes.Count, _ => (uint)assembler.StringOffset(text)));
        return Placeholder();
    }

    /// <summary>
    ///     9001 and the offset of an identifier (relative to the identifier table's size word): a name operand.
    /// </summary>
    public FalloutScriptBody Name(string identifier)
    {
        Word(0x9001);
        _fixups.Add((_bytes.Count, _ => (uint)assembler.IdentifierOffset(identifier)));
        return Placeholder();
    }

    /// <summary>9001 and an operand of the caller's choosing (one that names no entry).</summary>
    public FalloutScriptBody StringOperand(uint operand)
    {
        return Push(0x9001, operand);
    }

    /// <summary>Marks the current position.</summary>
    public FalloutScriptBody Label(string name)
    {
        _labels[name] = _bytes.Count;
        return this;
    }

    /// <summary>C001 and the absolute file offset of a label of this body.</summary>
    public FalloutScriptBody Target(string label)
    {
        Word(0xC001);
        _fixups.Add((_bytes.Count, start => (uint)(start + _labels[label])));
        return Placeholder();
    }

    /// <summary>push_base (802B): the procedure's frame over its argument count.</summary>
    public FalloutScriptBody Begin()
    {
        return Word(0x802B);
    }

    /// <summary>The compiler's return sequence: push 0, 800D, 8019, 802A, 8029, 800C, 801C.</summary>
    public FalloutScriptBody Return()
    {
        return Int(0).Word(0x800D).Word(0x8019).Word(0x802A).Word(0x8029).Word(0x800C).Word(0x801C);
    }

    /// <summary>
    ///     A static call as the compiler writes it: push the return address, 800D, the arguments, push their count,
    ///     push the procedure index, 8005; then 801A drops the result.
    /// </summary>
    public FalloutScriptBody Call(int procedure, int passed, params Action<FalloutScriptBody>[] arguments)
    {
        var label = "return " + _labels.Count + " " + _bytes.Count;
        Target(label).Word(0x800D);
        foreach (var argument in arguments)
        {
            argument(this);
        }

        return Int(passed).Int(procedure).Word(0x8005).Label(label).Word(0x801A);
    }

    /// <summary>Copies the body into the file at <paramref name="start" />, resolving its labels and strings.</summary>
    public void WriteTo(byte[] file, int start)
    {
        var bytes = _bytes.ToArray();
        foreach (var (at, value) in _fixups)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at), value(start));
        }

        bytes.CopyTo(file, start);
    }

    private FalloutScriptBody Placeholder()
    {
        for (var i = 0; i < 4; i++)
        {
            _bytes.Add(0);
        }

        return this;
    }

    private FalloutScriptBody Push(ushort word, uint operand)
    {
        Word(word);
        _bytes.Add((byte)(operand >> 24));
        _bytes.Add((byte)(operand >> 16));
        _bytes.Add((byte)(operand >> 8));
        _bytes.Add((byte)operand);
        return this;
    }
}
