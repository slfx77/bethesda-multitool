using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Builds compiled Small scripts shaped after the Van Buren prototype's (VB-SCRIPTS, the read of 2026-12-02): the
///     52-byte header (file version 6, AMX version 6, flags 2, 40-byte table records, cip -1, stp = hea + 16,384), the
///     publics, natives, libraries (none), public variables and tags (none) tiling [52, cod), the code, then the data
///     block of unpacked strings. Calls follow the measured convention: arguments last first, PUSH.C of their byte
///     count, SYSREQ.C and STACK count + 4; a CALL pushes a byte count of 0 and no STACK follows. No game data is
///     copied; every cell is written here.
/// </summary>
internal sealed class SmallAssembler
{
    private readonly List<int> _code = [];
    private readonly List<int> _data = [];
    private readonly List<string> _natives = [];
    private readonly List<(string Name, int Address)> _publics = [];
    private readonly List<(string Name, int Address)> _publicVariables = [];
    private readonly Dictionary<string, int> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
    private readonly List<(int Cell, string Name, bool IsLabel)> _fixups = [];

    /// <summary>The code written so far, in bytes: the next instruction's offset.</summary>
    public int CodeBytes => _code.Count * 4;

    /// <summary>Appends an unpacked string to the data block (one character per cell, a zero cell after).</summary>
    /// <returns>Its byte offset in the data block.</returns>
    public int Text(string text)
    {
        var at = _data.Count * 4;
        foreach (var character in text)
        {
            _data.Add(character);
        }

        _data.Add(0);
        return at;
    }

    /// <summary>Appends one raw cell to the data block.</summary>
    /// <returns>Its byte offset in the data block.</returns>
    public int Cell(int value)
    {
        _data.Add(value);
        return (_data.Count - 1) * 4;
    }

    /// <summary>Appends a public variable of one cell (initial value 0).</summary>
    public SmallAssembler PublicVariable(string name)
    {
        _publicVariables.Add((name, _data.Count * 4));
        _data.Add(0);
        return this;
    }

    /// <summary>The index of a native in the natives table, added on first use.</summary>
    public int NativeIndex(string name)
    {
        var index = _natives.IndexOf(name);
        if (index >= 0)
        {
            return index;
        }

        _natives.Add(name);
        return _natives.Count - 1;
    }

    /// <summary>An instruction with no operand.</summary>
    public SmallAssembler Op(int opcode)
    {
        _code.Add(opcode);
        return this;
    }

    /// <summary>An instruction with one operand.</summary>
    public SmallAssembler Op(int opcode, int operand)
    {
        _code.Add(opcode);
        _code.Add(operand);
        return this;
    }

    /// <summary>An instruction with two operands.</summary>
    public SmallAssembler Op(int opcode, int first, int second)
    {
        _code.Add(opcode);
        _code.Add(first);
        _code.Add(second);
        return this;
    }

    /// <summary>A function: PROC, then its SYMBOL record (ident 9, global scope) naming its offset.</summary>
    public SmallAssembler Proc(string name, bool isPublic = false)
    {
        var offset = CodeBytes;
        _functions[name] = offset;
        if (isPublic)
        {
            _publics.Add((name, offset));
        }

        Op(VanBurenSmallOpcode.Proc);
        return Symbol(name, offset, VanBurenSmallScript.FunctionIdent);
    }

    /// <summary>A SYMBOL record: size, address, flags, then the NUL-padded name.</summary>
    public SmallAssembler Symbol(string name, int address, int flags)
    {
        var name4 = Padded(name);
        _code.Add(VanBurenSmallOpcode.DebugSymbol);
        _code.Add(8 + name4.Length * 4);
        _code.Add(address);
        _code.Add(flags);
        _code.AddRange(name4);
        return this;
    }

    /// <summary>A FILE record: size, index, then the NUL-padded path.</summary>
    public SmallAssembler File(int index, string path)
    {
        var path4 = Padded(path);
        _code.Add(VanBurenSmallOpcode.SourceFile);
        _code.Add(4 + path4.Length * 4);
        _code.Add(index);
        _code.AddRange(path4);
        return this;
    }

    /// <summary>A LINE record of file 0.</summary>
    public SmallAssembler Line(int line)
    {
        return Op(VanBurenSmallOpcode.SourceLine, line, 0);
    }

    /// <summary>A native call with constant arguments, as the compiler writes it.</summary>
    public SmallAssembler Native(string name, params ReadOnlySpan<int> arguments)
    {
        for (var i = arguments.Length - 1; i >= 0; i--)
        {
            Op(VanBurenSmallOpcode.PushC, arguments[i]);
        }

        Op(VanBurenSmallOpcode.PushC, arguments.Length * 4);
        Op(VanBurenSmallOpcode.SysreqC, NativeIndex(name));
        return Op(VanBurenSmallOpcode.Stack, arguments.Length * 4 + 4);
    }

    /// <summary>
    ///     A native call whose first argument is another native's result (<c>FloatingSpeechText(Myself(), ...)</c>):
    ///     the rest pushed last first, the inner call, PUSH.pri, the byte count of all.
    /// </summary>
    public SmallAssembler NativeOfCall(string name, string inner, params ReadOnlySpan<int> rest)
    {
        for (var i = rest.Length - 1; i >= 0; i--)
        {
            Op(VanBurenSmallOpcode.PushC, rest[i]);
        }

        Native(inner);
        Op(VanBurenSmallOpcode.PushPri);
        Op(VanBurenSmallOpcode.PushC, (rest.Length + 1) * 4);
        Op(VanBurenSmallOpcode.SysreqC, NativeIndex(name));
        return Op(VanBurenSmallOpcode.Stack, (rest.Length + 1) * 4 + 4);
    }

    /// <summary>A script call with no arguments: PUSH.C 0 (the byte count), CALL; no STACK follows.</summary>
    public SmallAssembler Call(string function)
    {
        Op(VanBurenSmallOpcode.PushC, 0);
        _code.Add(VanBurenSmallOpcode.Call);
        _fixups.Add((_code.Count, function, false));
        _code.Add(0);
        return this;
    }

    /// <summary>A jump to a label (any opcode of the Target class).</summary>
    public SmallAssembler Jump(int opcode, string label)
    {
        _code.Add(opcode);
        _fixups.Add((_code.Count, label, true));
        _code.Add(0);
        return this;
    }

    /// <summary>A CASETBL head: the case count and the default target; <see cref="Case" /> writes each pair.</summary>
    public SmallAssembler CaseTable(int count, string otherwise)
    {
        _code.Add(VanBurenSmallOpcode.CaseTable);
        _code.Add(count);
        _fixups.Add((_code.Count, otherwise, true));
        _code.Add(0);
        return this;
    }

    /// <summary>One (value, target) pair of a case table.</summary>
    public SmallAssembler Case(int value, string label)
    {
        _code.Add(value);
        _fixups.Add((_code.Count, label, true));
        _code.Add(0);
        return this;
    }

    /// <summary>A label at the next instruction.</summary>
    public SmallAssembler Label(string label)
    {
        _labels[label] = CodeBytes;
        return this;
    }

    /// <summary><c>if (condition())</c>: the call, then JZER to <paramref name="otherwise" />.</summary>
    public SmallAssembler If(string condition, string otherwise)
    {
        return Call(condition).Jump(VanBurenSmallOpcode.Jzer, otherwise);
    }

    /// <summary>A function body that only returns a constant: <c>CONST.pri c</c> (or <c>ZERO.pri</c>), RETN.</summary>
    public SmallAssembler Returns(string name, int value)
    {
        Proc(name);
        Line(1);
        if (value == 0)
        {
            Op(VanBurenSmallOpcode.ZeroPri);
        }
        else
        {
            Op(VanBurenSmallOpcode.ConstPri, value);
        }

        return Op(VanBurenSmallOpcode.Retn);
    }

    /// <summary><c>ZERO.pri</c>, RETN: a function's end.</summary>
    public SmallAssembler End()
    {
        return Op(VanBurenSmallOpcode.ZeroPri).Op(VanBurenSmallOpcode.Retn);
    }

    /// <summary>The image: header, tables, code (fix-ups resolved), data; hea = size and stp = hea + 16,384.</summary>
    public byte[] Build()
    {
        foreach (var (cell, name, isLabel) in _fixups)
        {
            _code[cell] = isLabel ? _labels[name] : _functions[name];
        }

        const int header = VanBurenSmallScript.HeaderLength;
        const int record = VanBurenSmallScript.RecordSize;
        var publics = header;
        var natives = publics + _publics.Count * record;
        var libraries = natives + _natives.Count * record;
        var publicVariables = libraries;
        var tags = publicVariables + _publicVariables.Count * record;
        var cod = tags;
        var dat = cod + _code.Count * 4;
        var hea = dat + _data.Count * 4;
        var image = new byte[hea];
        BinaryPrimitives.WriteInt32LittleEndian(image, hea);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4), VanBurenSmallScript.Magic);
        image[6] = 6;
        image[7] = 6;
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(8), VanBurenSmallScript.DebugFlag);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(10), record);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(12), cod);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(16), dat);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(20), hea);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(24), hea + 16_384);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(28), -1);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(32), publics);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(36), natives);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(40), libraries);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(44), publicVariables);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(48), tags);
        WriteTable(image, publics, _publics);
        WriteTable(image, natives, [.. _natives.Select(static name => (name, 0))]);
        WriteTable(image, publicVariables, _publicVariables);
        for (var i = 0; i < _code.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(cod + 4 * i), _code[i]);
        }

        for (var i = 0; i < _data.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(dat + 4 * i), _data[i]);
        }

        return image;
    }

    private static void WriteTable(byte[] image, int at, List<(string Name, int Address)> entries)
    {
        foreach (var (name, address) in entries)
        {
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(at), address);
            Encoding.ASCII.GetBytes(name).CopyTo(image.AsSpan(at + 4));
            at += VanBurenSmallScript.RecordSize;
        }
    }

    /// <summary>A name's bytes, a NUL after, padded with NULs to whole cells, as little-endian cells.</summary>
    private static int[] Padded(string text)
    {
        var bytes = new byte[(text.Length / 4 + 1) * 4];
        Encoding.ASCII.GetBytes(text).CopyTo(bytes, 0);
        var cells = new int[bytes.Length / 4];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4 * i));
        }

        return cells;
    }
}

/// <summary>
///     The synthetic conversation every Van Buren dialogue test reads, written the way the editor's generated code
///     writes one (READ 1.6, VERIFY 43 to 46), and an install around it.
///     <code>
///     OnStartDialogue: CALL RL1_N1                       (never N1: correction 46)
///     N1  "Node 1 Starting Conditions", NU1_N1           (no code calls it)
///     NU1_N1: if RC1_N1 (returns 1) RegisterReply(1, 1, "", "RL1_N1")
///     RL1_N1: if LC1_R1_N1 { LA1_R1_N1(); N2(); } else if LC2_R1_N1 { LA2_R1_N1(); EndDialogue }
///       LC1_R1_N1: GetGlobal("Talked")                   LA1_R1_N1 returns 0
///       LC2_R1_N1 returns 1                              LA2_R1_N1: FloatingSpeechText(Myself(), 7, 5000), refused
///     N2  NA2(); "Node 2", NU2_N2; if NTC1_N2 { NTA1_N2(); line 2 } else if NTC2_N2 { line 3 }
///       NA2: SetGlobal("Talked", 1)   NTC1_N2: IsDumbPC()   NTA1_N2 returns 0   NTC2_N2 returns 1
///     NU2_N2: if RC1_N2 reply 1 (id 4) "RA1_N2" "RL1_N2"; if RC2_N2 reply 2 (id 5) "RA2_N2" "RL2_N2"
///       RC1_N2 returns 1   RC2_N2 returns 0   RA1_N2 returns 0   RA2_N2: SetGlobal("Talked", 2)
///       RL1_N2: if LC1_R1_N2 (returns 1) N3()        RL2_N2: EndDialogue
///     N3  "Node 3", NU3_N3; line 6                       NU3_N3 registers nothing
///     </code>
///     English.stf, one-based: 1 empty, 2 "{c255}Hello, &lt;CHARNAME&gt;.", 3 "{c255}Hello {i}again{}.",
///     4 "{c16711680}Who are you?", 5 "{c16711680}Goodbye.", 6 "{c255}I am the {b}Overseer{}.", 7 "I like dogs!".
/// </summary>
internal static class VanBurenScriptFixtures
{
    /// <summary>The conversation's resource.rht name.</summary>
    public const string ConversationName = "Talk";

    /// <summary>The source path FILE 0 names.</summary>
    public const string SourcePath = @"C:\fo3\Code\f3Scripts\Test\Talk.sma";

    /// <summary>The include FILE 1 names.</summary>
    public const string IncludePath = @"C:\fo3\Code\f3Scripts\include\GameNatives.inc";

    /// <summary>English.stf's strings, id 1 first.</summary>
    public static readonly string[] Strings =
    [
        "",
        "{c255}Hello, <CHARNAME>.",
        "{c255}Hello {i}again{}.",
        "{c16711680}Who are you?",
        "{c16711680}Goodbye.",
        "{c255}I am the {b}Overseer{}.",
        "I like dogs!"
    ];

    /// <summary>The conversation's image.</summary>
    public static byte[] Conversation()
    {
        var a = new SmallAssembler();
        var talked = a.Text("Talked");
        var node1 = a.Text("Node 1 Starting Conditions");
        var nu1 = a.Text("NU1_N1");
        var none = a.Text(string.Empty);
        var rl1n1 = a.Text("RL1_N1");
        var end = a.Text("EndDialogue");
        var node2 = a.Text("Node 2");
        var nu2 = a.Text("NU2_N2");
        var ra1 = a.Text("RA1_N2");
        var rl1 = a.Text("RL1_N2");
        var ra2 = a.Text("RA2_N2");
        var rl2 = a.Text("RL2_N2");
        var node3 = a.Text("Node 3");
        var nu3 = a.Text("NU3_N3");

        a.File(0, SourcePath).File(1, IncludePath);
        a.Proc("OnStartDialogue", true).Line(5).Call("RL1_N1").End();

        a.Proc("N1", true).Native("SetCurrentNodeName", node1).Native("SetNodeTextFunction", nu1).End();
        a.Proc("NU1_N1", true).If("RC1_N1", "nu1.end").Native("RegisterReply", 1, 1, none, rl1n1)
            .Label("nu1.end").End();
        a.Returns("RC1_N1", 1);

        a.Proc("RL1_N1").If("LC1_R1_N1", "rl1n1.else").Call("LA1_R1_N1").Call("N2")
            .Jump(VanBurenSmallOpcode.Jump, "rl1n1.end").Label("rl1n1.else").If("LC2_R1_N1", "rl1n1.end")
            .Call("LA2_R1_N1").Native("SetNodeTextFunction", end).Label("rl1n1.end").End();
        a.Proc("LC1_R1_N1").Native("GetGlobal", talked).Op(VanBurenSmallOpcode.Retn);
        a.Returns("LA1_R1_N1", 0);
        a.Returns("LC2_R1_N1", 1);
        a.Proc("LA2_R1_N1").NativeOfCall("FloatingSpeechText", "Myself", 7, 5000).End();

        a.Proc("N2", true).Call("NA2").Native("SetCurrentNodeName", node2).Native("SetNodeTextFunction", nu2)
            .If("NTC1_N2", "n2.else").Call("NTA1_N2").Native("RegisterNodeText", 2)
            .Jump(VanBurenSmallOpcode.Jump, "n2.end").Label("n2.else").If("NTC2_N2", "n2.end")
            .Native("RegisterNodeText", 3).Label("n2.end").End();
        a.Proc("NA2").Native("SetGlobal", talked, 1).End();
        a.Proc("NTC1_N2").Call("IsDumbPC").Op(VanBurenSmallOpcode.Retn);
        a.Returns("NTA1_N2", 0);
        a.Returns("NTC2_N2", 1);
        a.Returns("IsDumbPC", 0);

        a.Proc("NU2_N2", true).If("RC1_N2", "nu2.second").Native("RegisterReply", 1, 4, ra1, rl1)
            .Label("nu2.second").If("RC2_N2", "nu2.end").Native("RegisterReply", 2, 5, ra2, rl2)
            .Label("nu2.end").End();
        a.Returns("RC1_N2", 1);
        a.Returns("RC2_N2", 0);
        a.Returns("RA1_N2", 0);
        a.Proc("RA2_N2").Native("SetGlobal", talked, 2).End();
        a.Proc("RL1_N2").If("LC1_R1_N2", "rl1n2.end").Call("N3").Label("rl1n2.end").End();
        a.Returns("LC1_R1_N2", 1);
        a.Proc("RL2_N2").Native("SetNodeTextFunction", end).End();

        a.Proc("N3", true).Native("SetCurrentNodeName", node3).Native("SetNodeTextFunction", nu3)
            .Native("RegisterNodeText", 6).End();
        a.Proc("NU3_N3", true).End();
        return a.Build();
    }

    /// <summary>An entity script: OnCreate and OnUpdate publics, a public variable, a bark of six arguments.</summary>
    public static byte[] Entity()
    {
        var a = new SmallAssembler();
        a.PublicVariable("p_Speed");
        a.File(0, @"C:\fo3\Code\f3Scripts\Test\Talk_Entity.sma");
        a.Proc("OnCreate", true).Line(3).End();
        a.Proc("OnUpdate", true).NativeOfCall("FloatingSpeechText", "Myself", 7, 2000, 128, 128, 128).End();
        return a.Build();
    }

    /// <summary>The conversation, parsed.</summary>
    public static VanBurenSmallScript ParsedConversation()
    {
        return VanBurenSmallScript.Parse(Conversation(), ConversationName);
    }

    /// <summary>
    ///     INI text like Scripts.grp's <c>globals</c> (type 800): 54 bytes, longer than the 52-byte header, so only the
    ///     magic at +4 ("ba", 0x6162) tells it from a script.
    /// </summary>
    public static byte[] Globals()
    {
        return "[Globals]\r\nGreeting=0\r\nFarewell=0\r\nDialogue=Talk.dlg\r\n"u8.ToArray();
    }

    /// <summary>
    ///     A template whose EEOV holds, at body + 13, the conversation and entity script names: the EEN2 layout of
    ///     VanBurenSyntheticInstall.Template (three strings, five bytes, EEOV, GENT of 32 bytes, GCRE), with the
    ///     two u16-length names written into EEOV's body after 13 zero bytes. <paramref name="offset" /> moves them
    ///     (the near miss).
    /// </summary>
    public static byte[] TemplateNaming(string dialogue, string entity, uint nameId, int offset = 13)
    {
        var body = new List<byte>(new byte[offset]);
        body.AddRange(BitConverter.GetBytes((ushort)dialogue.Length));
        body.AddRange(Encoding.ASCII.GetBytes(dialogue));
        body.AddRange(BitConverter.GetBytes((ushort)entity.Length));
        body.AddRange(Encoding.ASCII.GetBytes(entity));
        while (body.Count < 35)
        {
            body.Add(0);
        }

        var bytes = new List<byte>();
        bytes.AddRange("EEN2"u8.ToArray());
        bytes.AddRange(new byte[4]);
        var offsetAt = bytes.Count;
        bytes.AddRange(new byte[4]);
        foreach (var text in new[] { "HumMNor", string.Empty, string.Empty })
        {
            bytes.AddRange(BitConverter.GetBytes((ushort)text.Length));
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
        }

        bytes.Add(1);
        bytes.AddRange(BitConverter.GetBytes(1u));
        Chunk(bytes, "EEOV", 2, [.. body]);
        var gentAt = bytes.Count;
        var gent = new byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(gent, nameId);
        BinaryPrimitives.WriteUInt32LittleEndian(gent.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(gent.AsSpan(28), 1);
        Chunk(bytes, "GENT", 1, gent);
        Chunk(bytes, "GCRE", 1, new byte[80]);
        var record = bytes.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(offsetAt), (uint)gentAt);
        return record;
    }

    /// <summary>
    ///     Writes an install: English.stf (<see cref="Strings" /> plus "Talker", id 8), resource.rht, every template
    ///     group (the critter <c>Critters_TMTalker</c>, named "Talker", whose EEOV names <c>Talk</c> and
    ///     <c>Talk.amx</c>; the others empty), and <c>data\Scripts.grp</c>: 0 <c>globals</c> (type 800, INI text),
    ///     1 <c>Talk</c> (type 300, the conversation), 2 <c>Talk</c> (type 1200, the entity), 3 a script resource.rht
    ///     does not name (the entity again), 4 the conversation with its header written big-endian (no magic).
    /// </summary>
    public static string WriteInstall(string root)
    {
        var data = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
        File.WriteAllBytes(Path.Combine(root, "English.stf"),
            VanBurenSyntheticInstall.StringTable([.. Strings, "Talker"]));
        var named = new List<(string Group, uint Index, uint Type, string Name)>();
        foreach (var (stem, typeId) in VanBurenSyntheticInstall.Groups)
        {
            List<byte[]> payloads = [];
            if (stem == "_CRT")
            {
                payloads.Add(TemplateNaming(ConversationName, "Talk.amx", 8));
                named.Add((stem, 0, typeId, "Critters_TMTalker"));
            }

            File.WriteAllBytes(Path.Combine(data, stem + ".grp"), VanBurenSyntheticInstall.Archive(payloads));
        }

        var bigEndian = Conversation();
        BinaryPrimitives.WriteUInt16BigEndian(bigEndian.AsSpan(4), VanBurenSmallScript.Magic);
        File.WriteAllBytes(Path.Combine(data, "Scripts.grp"), VanBurenSyntheticInstall.Archive(
        [
            Globals(),
            Conversation(),
            Entity(),
            Entity(),
            bigEndian
        ]));
        named.Add(("Scripts", 0, 800, "globals"));
        named.Add(("Scripts", 1, 300, ConversationName));
        named.Add(("Scripts", 2, 1200, ConversationName));
        named.Add(("Scripts", 4, 300, "Broken"));
        File.WriteAllBytes(Path.Combine(data, "Maps.grp"), VanBurenSyntheticInstall.Archive([]));
        File.WriteAllBytes(Path.Combine(root, "resource.rht"), VanBurenSyntheticInstall.ResourceIndex(named));
        var program = new byte[64];
        program[0] = (byte)'M';
        program[1] = (byte)'Z';
        File.WriteAllBytes(Path.Combine(root, "F3.exe"), program);
        return root;
    }

    private static void Chunk(List<byte> bytes, string tag, uint version, byte[] body)
    {
        bytes.AddRange(Encoding.ASCII.GetBytes(tag));
        bytes.AddRange(BitConverter.GetBytes(version));
        bytes.AddRange(BitConverter.GetBytes((uint)(body.Length + 12)));
        bytes.AddRange(body);
    }
}
