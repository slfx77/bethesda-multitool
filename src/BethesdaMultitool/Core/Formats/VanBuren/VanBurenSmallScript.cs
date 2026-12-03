using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     The operand shape of a Small opcode as F3.exe's relocation walk reads it (0x5cc540, one switch over every
///     opcode from the code block's start to the data block's): the class decides how many cells the walk steps over.
/// </summary>
internal enum VanBurenSmallOperandKind
{
    /// <summary>Not an instruction of this machine: 0, and 135 up (the walk returns error 6).</summary>
    Invalid,

    /// <summary>No operand cell.</summary>
    None,

    /// <summary>One operand cell the loader leaves as it is (JREL, opcode 52, among them).</summary>
    One,

    /// <summary>
    ///     One operand cell the loader relocates: a code offset relative to the code block (CALL 49, JUMP 51, the
    ///     conditional jumps 53 to 64, SWITCH 129).
    /// </summary>
    Target,

    /// <summary>Two operand cells: LINE (line, file) and SRANGE (level, size).</summary>
    Two,

    /// <summary>FILE: a size cell, then that many bytes holding the file index and the path.</summary>
    File,

    /// <summary>SYMBOL: a size cell, then that many bytes holding the address, the flags and the name.</summary>
    Symbol,

    /// <summary>CASETBL: a count, the default target, then count (value, target) pairs.</summary>
    CaseTable
}

/// <summary>
///     The Small 2.x opcodes the Van Buren readers name (CompuPhase's public numbering, which F3.exe's switch equals on
///     all 134), and the operand class of every opcode (<see cref="OperandKind" />).
/// </summary>
internal static class VanBurenSmallOpcode
{
    /// <summary>CONST.pri: PRI = the operand.</summary>
    public const int ConstPri = 11;

    /// <summary>PUSH.pri: pushes PRI.</summary>
    public const int PushPri = 36;

    /// <summary>PUSH.alt: pushes ALT.</summary>
    public const int PushAlt = 37;

    /// <summary>PUSH.R: one operand (no retail script holds it).</summary>
    public const int PushR = 38;

    /// <summary>PUSH.C: pushes the operand.</summary>
    public const int PushC = 39;

    /// <summary>PUSH: pushes a global cell.</summary>
    public const int Push = 40;

    /// <summary>PUSH.S: pushes a frame cell.</summary>
    public const int PushS = 41;

    /// <summary>POP.pri: pops into PRI.</summary>
    public const int PopPri = 42;

    /// <summary>POP.alt: pops into ALT.</summary>
    public const int PopAlt = 43;

    /// <summary>STACK: moves the stack by the operand (positive frees cells).</summary>
    public const int Stack = 44;

    /// <summary>PROC: a function's first instruction.</summary>
    public const int Proc = 46;

    /// <summary>RET: returns.</summary>
    public const int Ret = 47;

    /// <summary>RETN: returns and removes the arguments (the callee cleans up after a CALL).</summary>
    public const int Retn = 48;

    /// <summary>CALL: calls the function at a code offset.</summary>
    public const int Call = 49;

    /// <summary>JUMP: jumps to a code offset.</summary>
    public const int Jump = 51;

    /// <summary>JZER: jumps when PRI is zero.</summary>
    public const int Jzer = 53;

    /// <summary>JNZ: jumps when PRI is not zero.</summary>
    public const int Jnz = 54;

    /// <summary>ZERO.pri: PRI = 0.</summary>
    public const int ZeroPri = 89;

    /// <summary>SYSREQ.C: calls the native the operand indexes.</summary>
    public const int SysreqC = 123;

    /// <summary>FILE: a debug record naming a source file.</summary>
    public const int SourceFile = 124;

    /// <summary>LINE: a debug record naming a source line.</summary>
    public const int SourceLine = 125;

    /// <summary>SYMBOL: a debug record naming a function or a variable.</summary>
    public const int DebugSymbol = 126;

    /// <summary>SRANGE: a debug record giving an array symbol's range.</summary>
    public const int SourceRange = 127;

    /// <summary>SWITCH: jumps to a case table.</summary>
    public const int Switch = 129;

    /// <summary>CASETBL: a case table.</summary>
    public const int CaseTable = 130;

    /// <summary>PUSHADDR: pushes a frame address.</summary>
    public const int PushAddress = 133;

    /// <summary>The last opcode F3.exe accepts (NOP).</summary>
    public const int Last = 134;

    /// <summary>
    ///     The operand class F3.exe's relocation walk gives <paramref name="opcode" /> (0x5cc540, READ 2.3; the verify
    ///     transcribed the same case lists, v_reloc_compare). Measured on the 119 retail scripts: the walk lands on the
    ///     data block on 119 of 119, and 54,626 of 54,626 targets land on an instruction start.
    /// </summary>
    /// <param name="opcode">The opcode cell.</param>
    /// <returns>Its class.</returns>
    public static VanBurenSmallOperandKind OperandKind(int opcode)
    {
        return opcode switch
        {
            SourceFile => VanBurenSmallOperandKind.File,
            DebugSymbol => VanBurenSmallOperandKind.Symbol,
            SourceLine or SourceRange => VanBurenSmallOperandKind.Two,
            CaseTable => VanBurenSmallOperandKind.CaseTable,
            Call or Jump or (>= 53 and <= 64) or Switch => VanBurenSmallOperandKind.Target,
            9 or 23 or 25 or 27 or (>= 33 and <= 37) or 42 or 43 or (>= 46 and <= 48) or 50 or (>= 65 and <= 67)
                or (>= 72 and <= 86) or 89 or 90 or (>= 93 and <= 104) or 107 or 108 or (>= 111 and <= 113)
                or 116 or 122 or 128 or 131 or 132 or 134 => VanBurenSmallOperandKind.None,
            >= 1 and <= Last => VanBurenSmallOperandKind.One,
            _ => VanBurenSmallOperandKind.Invalid
        };
    }

    /// <summary>Whether the opcode is a debug record (FILE, LINE, SYMBOL, SRANGE), which changes no state.</summary>
    /// <param name="opcode">The opcode.</param>
    /// <returns>True for a debug record.</returns>
    public static bool IsDebug(int opcode)
    {
        return opcode is SourceFile or SourceLine or DebugSymbol or SourceRange;
    }
}

/// <summary>One (value, target) pair of a case table.</summary>
/// <param name="Value">The case value.</param>
/// <param name="Target">Its code offset.</param>
internal readonly record struct VanBurenSmallCase(int Value, int Target);

/// <summary>One instruction of a script's code block, as the walk read it.</summary>
/// <param name="Offset">Its offset in the code block (the unit of every jump target and public address).</param>
/// <param name="Opcode">The opcode.</param>
/// <param name="Operand">
///     The first operand cell; a FILE's index, a SYMBOL's address, a CASETBL's case count; 0 for none.
/// </param>
/// <param name="Second">
///     The second cell: LINE's file, SRANGE's size, a SYMBOL's flags, a CASETBL's default target; 0 for none.
/// </param>
/// <param name="Text">A FILE's path or a SYMBOL's name; null otherwise.</param>
/// <param name="Cases">A CASETBL's pairs; null otherwise.</param>
internal readonly record struct VanBurenSmallInstruction(
    int Offset,
    int Opcode,
    int Operand,
    int Second,
    string? Text = null,
    IReadOnlyList<VanBurenSmallCase>? Cases = null);

/// <summary>A record of the publics, natives or public variables table: an address and a name.</summary>
/// <param name="Address">A public's code offset, a public variable's data offset; 0 for a native.</param>
/// <param name="Name">The name, at most 35 characters.</param>
internal readonly record struct VanBurenSmallEntry(uint Address, string Name);

/// <summary>A FILE debug record: the index LINE records name and the source path.</summary>
/// <param name="Index">The index (0 is the script's own .sma on 119 of 119).</param>
/// <param name="Path">The path as the compiler wrote it.</param>
internal readonly record struct VanBurenSmallFile(int Index, string Path);

/// <summary>One function: its name and its instructions, from its PROC to the next PROC.</summary>
/// <param name="Name">The SYMBOL name (ident 9), else the public name, else "@" and its code offset in hex.</param>
/// <param name="Offset">The PROC's code offset.</param>
/// <param name="First">The index of its PROC in <see cref="VanBurenSmallScript.Instructions" />.</param>
/// <param name="End">The index after its last instruction.</param>
internal sealed record VanBurenSmallFunction(string Name, int Offset, int First, int End);

/// <summary>
///     A call site: a native (SYSREQ.C) or a script function (CALL), with the arguments a replay of the pushes before
///     it recovers.
/// </summary>
/// <param name="Instruction">The index of the SYSREQ.C or CALL instruction.</param>
/// <param name="Function">The index of the function holding it in <see cref="VanBurenSmallScript.Functions" />.</param>
/// <param name="Native">True for a native, false for a script function.</param>
/// <param name="Name">The native's or the function's name.</param>
/// <param name="Arguments">The arguments, the first first; null where a cell is not a constant.</param>
/// <param name="ByteCount">The argument byte count pushed right before the call, or null when not a constant.</param>
internal sealed record VanBurenSmallCall(
    int Instruction,
    int Function,
    bool Native,
    string Name,
    IReadOnlyList<int?> Arguments,
    int? ByteCount)
{
    /// <summary>The argument count the byte count gives, or null.</summary>
    public int? ArgumentCount => ByteCount / 4;

    /// <summary>The argument at <paramref name="index" /> when it is a constant, else null.</summary>
    /// <param name="index">The argument's place, from 0.</param>
    /// <returns>The value, or null.</returns>
    public int? Argument(int index)
    {
        return index >= 0 && index < Arguments.Count ? Arguments[index] : null;
    }
}

/// <summary>
///     A compiled Small script of the Van Buren prototype (2003-12-9): the type-300 (<c>NAME.dlg</c>, one
///     conversation each) and type-1200 (<c>NAME.amx</c>, entity and map) entries of <c>data\Scripts.grp</c>, 119 of
///     them. Original read 2026-12-02 (TestOutput/format-census-20261202/reads/vb-compiled-scripts, READ.md and
///     verify/VERIFY.md, VERIFIED WITH CORRECTIONS); the behavior oracle is the build's own F3.exe, whose loader
///     calls it <c>Script_Small::Load()</c>. Clean room: no Van Buren tool source was opened.
///     <para>
///         ⚑ DETECT BY THE MAGIC at +4, never by the archive tag: the first dword is the image SIZE (the listing's
///         <c>00003.U</c> is size 0x5580), so 119 scripts carry 28 tag spellings. Header, little-endian, 52 bytes:
///         size, u16 magic <c>0xF1E0</c>, i8 file version (at most 6), i8 AMX version (at least 6), u16 flags, u16
///         record size (40), then cod, dat, hea, stp, cip and the five table offsets (F3.exe's amx_Init 0x5cc810 tests
///         the magic, the record size and both versions; flags bit 0, 16-bit characters, is refused). Every retail
///         script: version 6, flags 2 (debug information), cip -1 (no main), the tables tiling [52, cod), the code
///         [cod, dat), the data [dat, hea) and hea = size; stp is hea + 16,384 (the stack and heap, not in the file).
///     </para>
///     <para>
///         The code walk uses F3.exe's operand table (<see cref="VanBurenSmallOpcode.OperandKind" />); jump operands
///         are code offsets relative to cod. ⚠ A walk landing on dat does not pin the table: a BOUNDS read with no
///         operand stays in step on all 49 scripts that hold one, as its operand is itself an opcode number of a
///         one-operand instruction; only F3.exe's switch settles it (VERIFY, Controls). Function names come from the
///         SYMBOL records (low byte 9, Small's function ident), strings in the data block are UNPACKED (one character
///         per cell).
///     </para>
///     <para>
///         ⚠ The call convention, as measured: arguments pushed last first, then <c>PUSH.C</c> of their BYTE count,
///         then <c>SYSREQ.C</c> and <c>STACK count + 4</c> (25,369 of 25,369); after a <c>CALL</c> the callee's
///         RETN removes them, so no STACK follows (VERIFY 36). A constant may read both as an English.stf id and as a
///         data offset: its meaning comes from the native's parameter, never from whichever reading decodes.
///     </para>
/// </summary>
internal sealed class VanBurenSmallScript
{
    /// <summary>The header's length.</summary>
    public const int HeaderLength = 52;

    /// <summary>The magic at +4.</summary>
    public const ushort Magic = 0xF1E0;

    /// <summary>The table record size F3.exe requires.</summary>
    public const int RecordSize = 40;

    /// <summary>The highest file version F3.exe loads.</summary>
    public const int MaxFileVersion = 6;

    /// <summary>The lowest AMX version F3.exe loads.</summary>
    public const int MinAmxVersion = 6;

    /// <summary>Flags bit 0: 16-bit characters, which F3.exe refuses.</summary>
    public const int CharacterFlag = 1;

    /// <summary>Flags bit 1: debug information present (every retail script).</summary>
    public const int DebugFlag = 2;

    /// <summary>Flags bit 2: the compact encoding, which F3.exe expands and BMT does not (no retail script).</summary>
    public const int CompactFlag = 4;

    /// <summary>The SYMBOL ident of a function (the flags' low byte).</summary>
    public const int FunctionIdent = 9;

    private const int StringLimit = 4096;

    private List<VanBurenSmallCall>? _calls;

    private VanBurenSmallScript(string name)
    {
        Name = name;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The image size the header gives (the bytes on disk; F3.exe reads this many).</summary>
    public int Size { get; private init; }

    /// <summary>The file version (+6).</summary>
    public int FileVersion { get; private init; }

    /// <summary>The AMX version the script requires (+7).</summary>
    public int AmxVersion { get; private init; }

    /// <summary>The flags (+8).</summary>
    public int Flags { get; private init; }

    /// <summary>The code block's offset in the image (cod).</summary>
    public int CodeOffset { get; private init; }

    /// <summary>The data block's offset in the image (dat).</summary>
    public int DataOffset { get; private init; }

    /// <summary>The initial heap's offset (hea; the data block ends there).</summary>
    public int HeapOffset { get; private init; }

    /// <summary>The stack top (stp): the memory image's size.</summary>
    public int StackTop { get; private init; }

    /// <summary>The main entry (cip), -1 for none.</summary>
    public int MainEntry { get; private init; }

    /// <summary>The publics table: each function the game may call by name.</summary>
    public IReadOnlyList<VanBurenSmallEntry> Publics { get; private init; } = [];

    /// <summary>The natives table, in index order: <c>SYSREQ.C k</c> calls the k-th, bound by name at load.</summary>
    public IReadOnlyList<VanBurenSmallEntry> Natives { get; private init; } = [];

    /// <summary>How many libraries the table names (0 on every retail script).</summary>
    public int LibraryCount { get; private init; }

    /// <summary>The public variables table: data offsets the engine may read by name.</summary>
    public IReadOnlyList<VanBurenSmallEntry> PublicVariables { get; private init; } = [];

    /// <summary>How many tags the table names (0 on every retail script).</summary>
    public int TagCount { get; private init; }

    /// <summary>The code block's instructions, in order.</summary>
    public IReadOnlyList<VanBurenSmallInstruction> Instructions { get; private init; } = [];

    /// <summary>The functions, in code order.</summary>
    public IReadOnlyList<VanBurenSmallFunction> Functions { get; private init; } = [];

    /// <summary>The FILE records, one per index, in index order.</summary>
    public IReadOnlyList<VanBurenSmallFile> Files { get; private init; } = [];

    /// <summary>The data block as cells.</summary>
    public IReadOnlyList<int> DataCells { get; private init; } = [];

    /// <summary>How many jump, call, switch and case targets the code holds.</summary>
    public int TargetCount { get; private init; }

    /// <summary>How many of them do not land on an instruction start (0 on every retail script).</summary>
    public int StrayTargetCount { get; private init; }

    /// <summary>The script's own source path (FILE index 0), or null.</summary>
    public string? SourcePath => Files.Count > 0 && Files[0].Index == 0 ? Files[0].Path : null;

    /// <summary>The call sites, in code order (computed on first use).</summary>
    public IReadOnlyList<VanBurenSmallCall> Calls => _calls ??= ReplayCalls();

    /// <summary>
    ///     Content probe: at least a header, and the magic at +4. The tag a listing shows is the size's bytes, so it
    ///     is never the probe.
    /// </summary>
    /// <param name="bytes">An archive entry's payload.</param>
    /// <returns>True when the magic is there.</returns>
    public static bool IsSmallScript(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= HeaderLength && BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]) == Magic;
    }

    /// <summary>Parses a script, throwing <see cref="InvalidDataException" /> when F3.exe would not load it.</summary>
    /// <param name="bytes">The payload.</param>
    /// <param name="name">A name for messages.</param>
    /// <returns>The script.</returns>
    public static VanBurenSmallScript Parse(ReadOnlySpan<byte> bytes, string name)
    {
        if (!TryParse(bytes, name, out var script, out var error))
        {
            throw new InvalidDataException(error);
        }

        return script;
    }

    /// <summary>Parses a script, reporting why rather than throwing.</summary>
    /// <param name="bytes">The payload.</param>
    /// <param name="name">A name for messages.</param>
    /// <param name="script">The script.</param>
    /// <param name="error">Why it is refused, or empty.</param>
    /// <returns>True when the script parses.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, string name, out VanBurenSmallScript script,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        script = null!;
        if (!IsSmallScript(bytes))
        {
            error = $"{name}: no Small script magic 0x{Magic:X4} at +4.";
            return false;
        }

        var size = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        // amx_Init compares both version bytes as signed (i8): 0x80 and up is a negative version.
        var fileVersion = (sbyte)bytes[6];
        var amxVersion = (sbyte)bytes[7];
        int flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        int recordSize = BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]);
        var cod = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        var dat = BinaryPrimitives.ReadInt32LittleEndian(bytes[16..]);
        var hea = BinaryPrimitives.ReadInt32LittleEndian(bytes[20..]);
        var stp = BinaryPrimitives.ReadInt32LittleEndian(bytes[24..]);
        var cip = BinaryPrimitives.ReadInt32LittleEndian(bytes[28..]);
        var publics = BinaryPrimitives.ReadInt32LittleEndian(bytes[32..]);
        var natives = BinaryPrimitives.ReadInt32LittleEndian(bytes[36..]);
        var libraries = BinaryPrimitives.ReadInt32LittleEndian(bytes[40..]);
        var publicVariables = BinaryPrimitives.ReadInt32LittleEndian(bytes[44..]);
        var tags = BinaryPrimitives.ReadInt32LittleEndian(bytes[48..]);

        if (size != bytes.Length)
        {
            error = $"{name}: the header's size {size} is not the entry's {bytes.Length} bytes.";
            return false;
        }

        if (recordSize != RecordSize)
        {
            error = $"{name}: table records of {recordSize} bytes; F3.exe loads only {RecordSize}.";
            return false;
        }

        if (fileVersion > MaxFileVersion || amxVersion < MinAmxVersion)
        {
            error = $"{name}: file version {fileVersion} and AMX version {amxVersion}; F3.exe loads a file " +
                    $"version up to {MaxFileVersion} needing AMX version {MinAmxVersion} or later.";
            return false;
        }

        if ((flags & CharacterFlag) != 0)
        {
            error = $"{name}: flags 0x{flags:X} ask for 16-bit characters, which F3.exe refuses.";
            return false;
        }

        if ((flags & CompactFlag) != 0)
        {
            error = $"{name}: flags 0x{flags:X} mark the compact encoding, which this reader does not expand.";
            return false;
        }

        if (publics != HeaderLength || !InOrder(publics, natives, libraries, publicVariables, tags, cod) ||
            (natives - publics) % RecordSize != 0 || (libraries - natives) % RecordSize != 0 ||
            (publicVariables - libraries) % RecordSize != 0 || (tags - publicVariables) % RecordSize != 0 ||
            (cod - tags) % RecordSize != 0)
        {
            error = $"{name}: the five tables do not tile [{HeaderLength}, {cod}) in order with " +
                    $"{RecordSize}-byte records.";
            return false;
        }

        if (!InOrder(cod, dat, hea, size) || (dat - cod) % 4 != 0 || (hea - dat) % 4 != 0 || stp < hea)
        {
            error = $"{name}: the code [{cod}, {dat}), data [{dat}, {hea}) and stack top {stp} do not fit the " +
                    $"{size}-byte image.";
            return false;
        }

        if (!TryWalk(bytes, cod, dat, out var instructions, out var walkError))
        {
            error = $"{name}: {walkError}";
            return false;
        }

        var cells = new int[(hea - dat) / 4];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes[(dat + 4 * i)..]);
        }

        var publicEntries = ReadTable(bytes, publics, natives);
        var (targets, stray) = CountTargets(instructions);
        script = new VanBurenSmallScript(name)
        {
            Size = size,
            FileVersion = fileVersion,
            AmxVersion = amxVersion,
            Flags = flags,
            CodeOffset = cod,
            DataOffset = dat,
            HeapOffset = hea,
            StackTop = stp,
            MainEntry = cip,
            Publics = publicEntries,
            Natives = ReadTable(bytes, natives, libraries),
            LibraryCount = (publicVariables - libraries) / RecordSize,
            PublicVariables = ReadTable(bytes, publicVariables, tags),
            TagCount = (cod - tags) / RecordSize,
            Instructions = instructions,
            Functions = FunctionsOf(instructions, publicEntries),
            Files = FilesOf(instructions),
            DataCells = cells,
            TargetCount = targets,
            StrayTargetCount = stray
        };
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     The unpacked string at a data offset (one character per cell, a zero cell ends it), or null when the offset
    ///     is not an aligned cell of the data block, a cell is outside 1 to 255, or no zero cell ends it. Cells are
    ///     single bytes, read as Latin-1 (the function and global names are ASCII).
    /// </summary>
    /// <param name="dataOffset">A byte offset in the data block.</param>
    /// <returns>The string, or null.</returns>
    public string? ReadString(int? dataOffset)
    {
        if (dataOffset is not { } offset || offset < 0 || offset % 4 != 0 || offset / 4 >= DataCells.Count)
        {
            return null;
        }

        var builder = new StringBuilder();
        for (var i = offset / 4; i < DataCells.Count && builder.Length <= StringLimit; i++)
        {
            var cell = DataCells[i];
            if (cell == 0)
            {
                return builder.ToString();
            }

            if (cell is < 0 or > 255)
            {
                return null;
            }

            builder.Append((char)cell);
        }

        return null;
    }

    /// <summary>Whether every value is at most the next.</summary>
    private static bool InOrder(params ReadOnlySpan<int> values)
    {
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i - 1] > values[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A table's 40-byte records: a u32 address, then a 36-byte NUL-padded name.</summary>
    private static List<VanBurenSmallEntry> ReadTable(ReadOnlySpan<byte> bytes, int start, int end)
    {
        var entries = new List<VanBurenSmallEntry>((end - start) / RecordSize);
        for (var at = start; at < end; at += RecordSize)
        {
            entries.Add(new VanBurenSmallEntry(BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]),
                Terminated(bytes.Slice(at + 4, RecordSize - 4))));
        }

        return entries;
    }

    /// <summary>The bytes up to the first NUL, as Latin-1.</summary>
    private static string Terminated(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    /// <summary>
    ///     Walks [cod, dat) with F3.exe's operand table; refuses an opcode it refuses and an instruction that runs past
    ///     the data block's start.
    /// </summary>
    private static bool TryWalk(ReadOnlySpan<byte> bytes, int cod, int dat,
        out List<VanBurenSmallInstruction> instructions, out string error)
    {
        instructions = [];
        var ip = cod;
        while (ip < dat)
        {
            if (ip + 4 > dat)
            {
                error = $"the code block ends inside a cell at code +0x{ip - cod:X}.";
                return false;
            }

            var opcode = BinaryPrimitives.ReadInt32LittleEndian(bytes[ip..]);
            var offset = ip - cod;
            long next;
            VanBurenSmallInstruction instruction;
            switch (VanBurenSmallOpcode.OperandKind(opcode))
            {
                case VanBurenSmallOperandKind.None:
                    next = ip + 4L;
                    instruction = new VanBurenSmallInstruction(offset, opcode, 0, 0);
                    break;
                case VanBurenSmallOperandKind.One:
                case VanBurenSmallOperandKind.Target:
                    next = ip + 8L;
                    instruction = next <= dat
                        ? new VanBurenSmallInstruction(offset, opcode, Cell(bytes, ip + 4), 0)
                        : default;
                    break;
                case VanBurenSmallOperandKind.Two:
                    next = ip + 12L;
                    instruction = next <= dat
                        ? new VanBurenSmallInstruction(offset, opcode, Cell(bytes, ip + 4), Cell(bytes, ip + 8))
                        : default;
                    break;
                case VanBurenSmallOperandKind.File:
                case VanBurenSmallOperandKind.Symbol:
                    var head = opcode == VanBurenSmallOpcode.SourceFile ? 4 : 8;
                    var length = ip + 8 <= dat ? (uint)Cell(bytes, ip + 4) : 0u;
                    next = ip + 8L + length;
                    if (length < head || next > dat)
                    {
                        error = $"the record of opcode {opcode} at code +0x{offset:X} declares {length} bytes, " +
                                "which do not fit the code block.";
                        return false;
                    }

                    var text = Terminated(bytes.Slice(ip + 8 + head, (int)length - head));
                    instruction = opcode == VanBurenSmallOpcode.SourceFile
                        ? new VanBurenSmallInstruction(offset, opcode, Cell(bytes, ip + 8), 0, text)
                        : new VanBurenSmallInstruction(offset, opcode, Cell(bytes, ip + 8), Cell(bytes, ip + 12), text);
                    break;
                case VanBurenSmallOperandKind.CaseTable:
                    var count = ip + 12 <= dat ? (uint)Cell(bytes, ip + 4) : uint.MaxValue;
                    next = ip + 12L + 8L * count;
                    if (next > dat)
                    {
                        error = $"the case table at code +0x{offset:X} runs past the code block.";
                        return false;
                    }

                    var cases = new VanBurenSmallCase[count];
                    for (var i = 0; i < cases.Length; i++)
                    {
                        cases[i] = new VanBurenSmallCase(Cell(bytes, ip + 12 + 8 * i), Cell(bytes, ip + 16 + 8 * i));
                    }

                    instruction = new VanBurenSmallInstruction(offset, opcode, (int)count, Cell(bytes, ip + 8),
                        null, cases);
                    break;
                default:
                    error = $"opcode {opcode} at code +0x{offset:X} is no instruction F3.exe accepts (1 to " +
                            $"{VanBurenSmallOpcode.Last}).";
                    return false;
            }

            if (next > dat)
            {
                error = $"opcode {opcode} at code +0x{offset:X} runs past the code block.";
                return false;
            }

            instructions.Add(instruction);
            ip = (int)next;
        }

        error = string.Empty;
        return true;
    }

    private static int Cell(ReadOnlySpan<byte> bytes, int at)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
    }

    /// <summary>The targets of every jump, call, switch and case, and how many miss an instruction start.</summary>
    private static (int Targets, int Stray) CountTargets(List<VanBurenSmallInstruction> instructions)
    {
        var starts = new HashSet<int>(instructions.Count);
        foreach (var instruction in instructions)
        {
            starts.Add(instruction.Offset);
        }

        var targets = 0;
        var stray = 0;
        foreach (var instruction in instructions)
        {
            if (VanBurenSmallOpcode.OperandKind(instruction.Opcode) == VanBurenSmallOperandKind.Target)
            {
                targets++;
                stray += starts.Contains(instruction.Operand) ? 0 : 1;
            }
            else if (instruction.Opcode == VanBurenSmallOpcode.CaseTable && instruction.Cases is { } cases)
            {
                targets += 1 + cases.Count;
                stray += starts.Contains(instruction.Second) ? 0 : 1;
                foreach (var pair in cases)
                {
                    stray += starts.Contains(pair.Target) ? 0 : 1;
                }
            }
        }

        return (targets, stray);
    }

    /// <summary>
    ///     The functions: each PROC to the next, named by the SYMBOL record of ident 9 at its offset (16,133 of 16,133
    ///     PROCs on retail), else by the public at its offset, else by its offset.
    /// </summary>
    private static List<VanBurenSmallFunction> FunctionsOf(List<VanBurenSmallInstruction> instructions,
        List<VanBurenSmallEntry> publics)
    {
        var names = new Dictionary<int, string>();
        foreach (var instruction in instructions)
        {
            if (instruction.Opcode == VanBurenSmallOpcode.DebugSymbol && (instruction.Second & 0xFF) == FunctionIdent &&
                instruction.Text is { Length: > 0 } text)
            {
                names.TryAdd(instruction.Operand, text);
            }
        }

        foreach (var entry in publics)
        {
            if (entry.Address <= int.MaxValue)
            {
                names.TryAdd((int)entry.Address, entry.Name);
            }
        }

        var starts = new List<int>();
        for (var i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].Opcode == VanBurenSmallOpcode.Proc)
            {
                starts.Add(i);
            }
        }

        var functions = new List<VanBurenSmallFunction>(starts.Count);
        for (var j = 0; j < starts.Count; j++)
        {
            var offset = instructions[starts[j]].Offset;
            var name = names.TryGetValue(offset, out var known)
                ? known
                : "@" + offset.ToString("X", CultureInfo.InvariantCulture);
            var end = j + 1 < starts.Count ? starts[j + 1] : instructions.Count;
            functions.Add(new VanBurenSmallFunction(name, offset, starts[j], end));
        }

        return functions;
    }

    /// <summary>One FILE record per index, the first of each, in index order.</summary>
    private static List<VanBurenSmallFile> FilesOf(List<VanBurenSmallInstruction> instructions)
    {
        var files = new SortedDictionary<int, string>();
        foreach (var instruction in instructions)
        {
            if (instruction.Opcode == VanBurenSmallOpcode.SourceFile)
            {
                files.TryAdd(instruction.Operand, instruction.Text ?? string.Empty);
            }
        }

        return [.. files.Select(static pair => new VanBurenSmallFile(pair.Key, pair.Value))];
    }

    /// <summary>
    ///     Replays the pushes of each function in code order (a symbolic stack, reset at every PROC): PUSH.C pushes its
    ///     constant, PUSH.pri the constant PRI holds after CONST.pri or ZERO.pri, every other push an unknown. At a
    ///     SYSREQ.C the top cell is the byte count and the arguments lie under it, the first on top; they stay for the
    ///     STACK that follows. A CALL pops its byte count and arguments, as the callee's RETN does. Every other
    ///     instruction but the debug records leaves PRI unknown.
    /// </summary>
    private List<VanBurenSmallCall> ReplayCalls()
    {
        var calls = new List<VanBurenSmallCall>();
        var functionAt = new Dictionary<int, int>(Functions.Count);
        var nameAt = new Dictionary<int, string>(Functions.Count);
        for (var j = 0; j < Functions.Count; j++)
        {
            functionAt[Functions[j].First] = j;
            nameAt.TryAdd(Functions[j].Offset, Functions[j].Name);
        }

        var stack = new List<int?>();
        int? pri = null;
        var current = -1;
        for (var k = 0; k < Instructions.Count; k++)
        {
            var instruction = Instructions[k];
            if (VanBurenSmallOpcode.IsDebug(instruction.Opcode))
            {
                continue;
            }

            switch (instruction.Opcode)
            {
                case VanBurenSmallOpcode.Proc:
                    stack.Clear();
                    pri = null;
                    current = functionAt.GetValueOrDefault(k, current);
                    break;
                case VanBurenSmallOpcode.PushC:
                    stack.Add(instruction.Operand);
                    break;
                case VanBurenSmallOpcode.PushPri:
                    stack.Add(pri);
                    break;
                case VanBurenSmallOpcode.PushAlt:
                case VanBurenSmallOpcode.PushR:
                case VanBurenSmallOpcode.Push:
                case VanBurenSmallOpcode.PushS:
                case VanBurenSmallOpcode.PushAddress:
                    stack.Add(null);
                    break;
                case VanBurenSmallOpcode.PopPri:
                    pri = Pop(stack);
                    break;
                case VanBurenSmallOpcode.PopAlt:
                    Pop(stack);
                    break;
                case VanBurenSmallOpcode.Stack:
                    MoveStack(stack, instruction.Operand);
                    break;
                case VanBurenSmallOpcode.SysreqC:
                    calls.Add(NativeCall(stack, instruction, k, current));
                    pri = null;
                    break;
                case VanBurenSmallOpcode.Call:
                    calls.Add(ScriptCall(stack, instruction, k, current, nameAt));
                    pri = null;
                    break;
                case VanBurenSmallOpcode.ConstPri:
                    pri = instruction.Operand;
                    break;
                case VanBurenSmallOpcode.ZeroPri:
                    pri = 0;
                    break;
                default:
                    pri = null;
                    break;
            }
        }

        return calls;
    }

    /// <summary>
    ///     A SYSREQ.C's call: the byte count on top of the replayed stack, the arguments below it, read in place (the
    ///     STACK after the call removes them).
    /// </summary>
    private VanBurenSmallCall NativeCall(List<int?> stack, VanBurenSmallInstruction instruction, int index,
        int function)
    {
        var byteCount = stack.Count > 0 ? stack[^1] : null;
        var count = ArgumentCountOf(byteCount);
        var arguments = new int?[count];
        for (var j = 0; j < count; j++)
        {
            var at = stack.Count - 2 - j;
            arguments[j] = at >= 0 ? stack[at] : null;
        }

        var native = instruction.Operand >= 0 && instruction.Operand < Natives.Count
            ? Natives[instruction.Operand].Name
            : "#" + instruction.Operand.ToString(CultureInfo.InvariantCulture);
        return new VanBurenSmallCall(index, function, true, native, arguments, byteCount);
    }

    /// <summary>
    ///     A CALL's call: the byte count and the arguments popped from the replayed stack (the callee's RETN removes
    ///     them, VERIFY 36); the target named by the function at its offset.
    /// </summary>
    private static VanBurenSmallCall ScriptCall(List<int?> stack, VanBurenSmallInstruction instruction, int index,
        int function, Dictionary<int, string> nameAt)
    {
        var byteCount = Pop(stack);
        var count = ArgumentCountOf(byteCount);
        var arguments = new int?[count];
        for (var j = 0; j < count; j++)
        {
            arguments[j] = Pop(stack);
        }

        var target = nameAt.TryGetValue(instruction.Operand, out var name)
            ? name
            : "@" + instruction.Operand.ToString("X", CultureInfo.InvariantCulture);
        return new VanBurenSmallCall(index, function, false, target, arguments, byteCount);
    }

    private static int? Pop(List<int?> stack)
    {
        if (stack.Count == 0)
        {
            return null;
        }

        var top = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return top;
    }

    private static void MoveStack(List<int?> stack, int bytes)
    {
        if (bytes >= 0)
        {
            for (var i = 0; i < bytes / 4 && stack.Count > 0; i++)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            return;
        }

        for (var i = 0; i < -(long)bytes / 4 && i < 4096; i++)
        {
            stack.Add(null);
        }
    }

    private static int ArgumentCountOf(int? byteCount)
    {
        return byteCount is >= 0 and <= 4096 && byteCount.Value % 4 == 0 ? byteCount.Value / 4 : 0;
    }
}

/// <summary>
///     The argument counts F3.exe's natives check through 0x59af40 (<c>params[0] &gt;&gt; 2 == expected</c>, else
///     "Invalid number of paramters passed to function %s()."), for the natives whose check was read in code (VERIFY
///     25, v_arity_exe). A call passing another count is refused at run time: the 14 three-argument
///     <c>FloatingSpeechText</c> calls (13 in <c>04 Marie</c>) never show their line, and one two-argument
///     <c>GetGlobal</c> call fails. <c>SendMessage</c> and <c>SendMessageToTeam</c> call no check in their first 0x200
///     bytes, and every other native's check is not read: they are absent here, never guessed.
/// </summary>
internal static class VanBurenSmallNatives
{
    private static readonly Dictionary<string, int> Checked = new(StringComparer.Ordinal)
    {
        ["A_FloatingSpeechText"] = 6,
        ["AddEntry"] = 2,
        ["CloseTask"] = 2,
        ["DisplayStringRef"] = 4,
        ["FloatingSpeechText"] = 6,
        ["GetGlobal"] = 1,
        ["OpenTask"] = 2,
        ["RegisterNodeText"] = 1,
        ["RegisterReply"] = 4,
        ["SetNodeTextFunction"] = 1
    };

    /// <summary>The argument count F3.exe checks for <paramref name="native" />, or null when not read.</summary>
    /// <param name="native">The native's name.</param>
    /// <returns>The count, or null.</returns>
    public static int? CheckedArgumentCount(string native)
    {
        ArgumentNullException.ThrowIfNull(native);
        return Checked.TryGetValue(native, out var count) ? count : null;
    }

    /// <summary>
    ///     Whether F3.exe refuses <paramref name="call" />: a native whose check was read, called with a constant byte
    ///     count giving another argument count.
    /// </summary>
    /// <param name="call">A call site.</param>
    /// <returns>True when the game refuses it.</returns>
    public static bool IsRefused(VanBurenSmallCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return call.Native && call.ArgumentCount is { } passed && CheckedArgumentCount(call.Name) is { } expected &&
               passed != expected;
    }
}
