using System.Buffers.Binary;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     A compiled Fallout (1997) or Fallout 2 (1998) script, a <c>.INT</c>, read the way the two executables load it.
///     Everything is BIG-endian and there is no magic and no version, so the GAME comes from the install the file came
///     from and is an argument here, never guessed (see <see cref="FalloutScriptOpcodeTable" />). Layout (REPORT.md
///     part 1, FALLOUTW 0x45ba68; VERIFY.md V1):
///     <list type="number">
///         <item>
///             0x00: a 42-byte bootstrap, identical in every script of the six builds but for the init operand at
///             0x0C (8002; C001 0x12; 800D; C001 init; 8004; at 0x12 exit_prog 8010; then the return stubs).
///         </item>
///         <item>0x2A: u32 N; 0x2E: N procedure entries of 24 bytes (<see cref="FalloutScriptProcedure" />).</item>
///         <item>
///             T = 0x2E + 24N: the identifier table; S = T + 4 + its size is its terminator; S + 4: the string table,
///             or the single word FFFFFFFF (<see cref="FalloutScriptTable" />).
///         </item>
///         <item>
///             Then the init code (it starts at the bootstrap's operand in 952 of 952 and 1,443 of 1,443 scripts),
///             then the procedure bodies to the end of the file; a body ends where the next distinct body starts.
///         </item>
///     </list>
///     <para>
///         Each region (the init code, each distinct body) is decoded on its own, so a bad word stops one body and
///         not the script; then a bounded walk of the stacks (<see cref="FalloutScriptStackWalk" />) reports the
///         conditions of broken scripts. A script is never refused once its tables are located: every condition is
///         reported in <see cref="Conditions" />. The Dialogue view, which reads neither the walk's conditions nor
///         <see cref="LeakedResults" />, skips the walk (TryParse's <c>walkStacks</c>); every other caller runs it.
///     </para>
/// </summary>
internal sealed class FalloutScriptFile
{
    /// <summary>Bytes of the bootstrap.</summary>
    public const int BootstrapLength = 0x2A;

    /// <summary>Offset of the procedure count.</summary>
    public const int ProcedureCountOffset = 0x2A;

    /// <summary>Offset of the first procedure entry.</summary>
    public const int ProcedureTableOffset = 0x2E;

    /// <summary>Bytes of one procedure entry.</summary>
    public const int ProcedureEntryLength = 24;

    /// <summary>Offset of the bootstrap's init operand.</summary>
    public const int InitOperandOffset = 0x0C;

    /// <summary>The bootstrap's exit_prog, the target of the jumps SURF, MIJERKY and MIJOSHLF make into it.</summary>
    public const int BootstrapExitOffset = 0x12;

    /// <summary>The largest file read (the largest of the six builds is 485,492 bytes, BHRNDDST).</summary>
    public const int MaximumFileBytes = 1 << 20;

    /// <summary>
    ///     The most instructions decoded for one script (the largest, BHRNDDST, has 118,896 on the 1998 CD and 118,898
    ///     in the Steam build).
    /// </summary>
    public const int MaximumInstructions = 200_000;

    /// <summary>The most instructions decoded for one body (the largest has 30,109).</summary>
    public const int MaximumBodyInstructions = 50_000;

    /// <summary>The standard bootstrap, with the init operand (0x0C to 0x0F) zero.</summary>
    private static readonly byte[] StandardBootstrap =
    [
        0x80, 0x02, 0xC0, 0x01, 0x00, 0x00, 0x00, 0x12, 0x80, 0x0D, 0xC0, 0x01, 0x00, 0x00, 0x00, 0x00, 0x80, 0x04,
        0x80, 0x10, 0x80, 0x1A, 0x80, 0x20, 0x80, 0x1A, 0x80, 0x21, 0x80, 0x1A, 0x80, 0x22, 0x80, 0x1A, 0x80, 0x23,
        0x80, 0x24, 0x80, 0x25, 0x80, 0x26
    ];

    private Dictionary<int, int>? _indexByOffset;
    private bool? _offsetsAscend;
    private FalloutScriptExpressionReader? _reader;

    private FalloutScriptFile()
    {
    }

    /// <summary>The file's name, for messages and the listing's header.</summary>
    public required string Name { get; init; }

    /// <summary>The whole file.</summary>
    public required ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>The game of the install the script came from, as the caller stated it.</summary>
    public required BethesdaGame Game { get; init; }

    /// <summary>That game's opcode table.</summary>
    public required FalloutScriptOpcodeTable OpcodeTable { get; init; }

    /// <summary>Whether the 42-byte bootstrap is the standard one (its init operand aside).</summary>
    public required bool HasStandardBootstrap { get; init; }

    /// <summary>The bootstrap's init operand (at 0x0C): where the init code starts.</summary>
    public required uint InitOperand { get; init; }

    /// <summary>The procedures, in table order.</summary>
    public required IReadOnlyList<FalloutScriptProcedure> Procedures { get; init; }

    /// <summary>The identifier table: procedure, variable and export names.</summary>
    public required FalloutScriptTable Identifiers { get; init; }

    /// <summary>The string table: the texts 9001 pushes.</summary>
    public required FalloutScriptTable Strings { get; init; }

    /// <summary>Where the code (the init code) starts: after the string table.</summary>
    public required int CodeStart { get; init; }

    /// <summary>Where the init code ends: the first body, or the file's end.</summary>
    public required int InitEnd { get; init; }

    /// <summary>Every decoded instruction, init code first, then each distinct body, in file order.</summary>
    public required IReadOnlyList<FalloutScriptInstruction> Instructions { get; init; }

    /// <summary>Every tolerated condition, in the order found (the stack walk's only when the walk ran).</summary>
    public required IReadOnlyList<FalloutScriptCondition> Conditions { get; init; }

    /// <summary>
    ///     How many results the script's procedures leave on the stack that nothing pops (the stack walk's count; 0
    ///     when the walk was skipped).
    /// </summary>
    public required int LeakedResults { get; init; }

    /// <summary>The expression reader over <see cref="Instructions" />, built on first use.</summary>
    public FalloutScriptExpressionReader Reader => _reader ??= FalloutScriptExpressionReader.For(this);

    /// <summary>
    ///     The index in <see cref="Instructions" /> of the instruction at <paramref name="offset" />, or -1.
    /// </summary>
    /// <param name="offset">A file offset.</param>
    /// <returns>The index, or -1 when no decoded instruction starts there.</returns>
    /// <remarks>
    ///     Decode adds the regions in file order and never adds an instruction past its region's end, so the offsets
    ///     strictly ascend and a binary search finds each one's only index. That is checked once; a list whose offsets
    ///     did not ascend would keep the dictionary of each offset's last index, as before.
    /// </remarks>
    public int IndexOf(int offset)
    {
        if (_offsetsAscend ??= OffsetsAscend(Instructions))
        {
            return Search(Instructions, offset);
        }

        if (_indexByOffset is null)
        {
            var map = new Dictionary<int, int>(Instructions.Count);
            for (var i = 0; i < Instructions.Count; i++)
            {
                map[Instructions[i].Offset] = i;
            }

            _indexByOffset = map;
        }

        return _indexByOffset.TryGetValue(offset, out var index) ? index : -1;
    }

    /// <summary>The procedure's name, or a stand-in naming its index.</summary>
    /// <param name="index">A procedure index.</param>
    /// <returns>The name, or "procedure N".</returns>
    public string ProcedureName(int index)
    {
        return index >= 0 && index < Procedures.Count && Procedures[index].Name is { Length: > 0 } name
            ? name
            : "procedure " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Parses a script, throwing <see cref="InvalidDataException" /> when its tables cannot be located.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="game">The game of the install the file came from: Fallout1 or Fallout2.</param>
    /// <returns>The script.</returns>
    public static FalloutScriptFile Parse(ReadOnlyMemory<byte> bytes, string name, BethesdaGame game)
    {
        if (!TryParse(bytes, name, game, out var file, out var error))
        {
            throw new InvalidDataException(error);
        }

        return file;
    }

    /// <summary>
    ///     Parses a script. It fails only when no table can be located (a file shorter than 0x2E, a procedure table or
    ///     a name table past the end, a file over the size bound); everything else is a reported condition.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="game">The game of the install the file came from: Fallout1 or Fallout2 (any other throws).</param>
    /// <param name="file">The script.</param>
    /// <param name="error">Why its tables could not be located.</param>
    /// <param name="walkStacks">
    ///     False skips the stack walk (<see cref="FalloutScriptStackWalk" />) and nothing else: the script then holds
    ///     none of the walk's conditions, no leaked-result condition, and <see cref="LeakedResults" /> 0. The Dialogue
    ///     view passes false; every caller that leaves the default (true) gets exactly the script it got before.
    /// </param>
    /// <returns>True when the script was read.</returns>
    public static bool TryParse(
        ReadOnlyMemory<byte> bytes, string name, BethesdaGame game, out FalloutScriptFile file, out string error,
        bool walkStacks = true)
    {
        return TryParse(bytes, name, FalloutScriptOpcodeTable.For(game), out file, out error, walkStacks);
    }

    /// <summary>
    ///     Parses a script with a given table, whose game it takes: the seam through which a test reads a script with
    ///     a deliberately wrong table (the near misses of VERIFY.md V7). Callers with an install use the game overload.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="table">The opcode table.</param>
    /// <param name="file">The script.</param>
    /// <param name="error">Why its tables could not be located.</param>
    /// <param name="walkStacks">
    ///     False skips the stack walk (<see cref="FalloutScriptStackWalk" />) and nothing else: the script then holds
    ///     none of the walk's conditions, no leaked-result condition, and <see cref="LeakedResults" /> 0. The Dialogue
    ///     view passes false; every caller that leaves the default (true) gets exactly the script it got before.
    /// </param>
    /// <returns>True when the script was read.</returns>
    public static bool TryParse(
        ReadOnlyMemory<byte> bytes, string name, FalloutScriptOpcodeTable table, out FalloutScriptFile file,
        out string error, bool walkStacks = true)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(table);
        var game = table.Game;
        file = null!;
        var span = bytes.Span;
        if (span.Length < ProcedureTableOffset)
        {
            error = $"{name}: {span.Length} bytes is shorter than the 0x2E bytes of bootstrap and procedure count.";
            return false;
        }

        if (span.Length > MaximumFileBytes)
        {
            error = $"{name}: {span.Length} bytes is over the {MaximumFileBytes}-byte bound of a script.";
            return false;
        }

        var count = BinaryPrimitives.ReadUInt32BigEndian(span[ProcedureCountOffset..]);
        var identifierOffset = (long)ProcedureTableOffset + (long)ProcedureEntryLength * count;
        if (identifierOffset + 4 > span.Length)
        {
            error = $"{name}: {count} procedures put the identifier table past the end ({span.Length} bytes).";
            return false;
        }

        if (!FalloutScriptTable.TryRead(span, (int)identifierOffset, false, out var identifiers, out var why))
        {
            error = $"{name}: identifier table: {why}.";
            return false;
        }

        if (!FalloutScriptTable.TryRead(span, identifiers.End, true, out var strings, out why))
        {
            error = $"{name}: string table: {why}.";
            return false;
        }

        var conditions = new List<FalloutScriptCondition>();
        var standard = span[..InitOperandOffset].SequenceEqual(StandardBootstrap.AsSpan(0, InitOperandOffset))
                       && span[(InitOperandOffset + 4)..BootstrapLength]
                           .SequenceEqual(StandardBootstrap.AsSpan(InitOperandOffset + 4));
        var init = BinaryPrimitives.ReadUInt32BigEndian(span[InitOperandOffset..]);
        var codeStart = strings.End;
        if (!standard)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.NonStandardBootstrap, 0, null,
                "the 42-byte bootstrap is not the standard one"));
        }
        else if (init != codeStart)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.NonStandardBootstrap,
                InitOperandOffset, null, $"the init operand 0x{init:X} is not where the code starts, 0x{codeStart:X}"));
        }

        if (!identifiers.TerminatorStands || !strings.TerminatorStands)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.TableTerminatorMissing,
                identifiers.TerminatorStands ? strings.Offset : identifiers.Offset, null,
                "a table's terminator word is not FFFFFFFF"));
        }

        var procedures = ReadProcedures(span, (int)count, identifiers, codeStart, conditions);
        var length = span.Length;
        var initEnd = procedures.Where(p => p.BodyOffset >= codeStart && p.BodyOffset < length)
            .Select(p => (int)p.BodyOffset).DefaultIfEmpty(length).Min();
        var instructions = Decode(span, table, codeStart, initEnd, procedures, conditions);

        file = new FalloutScriptFile
        {
            Name = name,
            Bytes = bytes,
            Game = game,
            OpcodeTable = table,
            HasStandardBootstrap = standard,
            InitOperand = init,
            Procedures = procedures,
            Identifiers = identifiers,
            Strings = strings,
            CodeStart = codeStart,
            InitEnd = initEnd,
            Instructions = instructions,
            Conditions = conditions,
            LeakedResults = 0
        };

        if (!walkStacks)
        {
            // The walk's conditions and leaked result stay absent; the linear look is the same as below.
            conditions.AddRange(FindOperandConditions(file));
            error = string.Empty;
            return true;
        }

        var walk = FalloutScriptStackWalk.Run(file);
        conditions.AddRange(walk.Conditions);
        if (walk.LeakedResults > 0)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.LeakedResult, null, null,
                $"{walk.LeakedResults} result(s) left on the stack that nothing pops"));
        }

        conditions.AddRange(FindOperandConditions(file));

        // The walk's offset index (and the check that the offsets ascend) is over this same instruction list; the
        // returned script keeps it rather than building it again (a pure function of the list, which nothing changes
        // after Decode).
        var walked = file;
        file = new FalloutScriptFile
        {
            Name = name,
            Bytes = bytes,
            Game = game,
            OpcodeTable = table,
            HasStandardBootstrap = standard,
            InitOperand = init,
            Procedures = procedures,
            Identifiers = identifiers,
            Strings = strings,
            CodeStart = codeStart,
            InitEnd = initEnd,
            Instructions = instructions,
            Conditions = conditions,
            LeakedResults = walk.LeakedResults,
            _indexByOffset = walked._indexByOffset,
            _offsetsAscend = walked._offsetsAscend
        };
        error = string.Empty;
        return true;
    }

    private static List<FalloutScriptProcedure> ReadProcedures(
        ReadOnlySpan<byte> span, int count, FalloutScriptTable identifiers, int codeStart,
        List<FalloutScriptCondition> conditions)
    {
        var raw = new (uint Name, uint Flags, uint Time, uint Condition, uint Body, uint Arguments)[count];
        for (var i = 0; i < count; i++)
        {
            var at = span[(ProcedureTableOffset + ProcedureEntryLength * i)..];
            raw[i] = (BinaryPrimitives.ReadUInt32BigEndian(at), BinaryPrimitives.ReadUInt32BigEndian(at[4..]),
                BinaryPrimitives.ReadUInt32BigEndian(at[8..]), BinaryPrimitives.ReadUInt32BigEndian(at[12..]),
                BinaryPrimitives.ReadUInt32BigEndian(at[16..]), BinaryPrimitives.ReadUInt32BigEndian(at[20..]));
        }

        // A body ends where the next DISTINCT body starts, or at the file's end.
        var length = span.Length;
        var starts = raw.Select(r => r.Body).Where(b => b >= codeStart && b < length).Distinct().Order()
            .ToArray();
        var owners = new Dictionary<uint, int>();
        for (var i = 1; i < count; i++)
        {
            owners.TryAdd(raw[i].Body, i);
        }

        if (count > 0)
        {
            owners.TryAdd(raw[0].Body, 0);
        }

        if (count == 1)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.SingleProcedure, null, 0,
                "the script has one procedure, procedure 0"));
        }

        var procedures = new List<FalloutScriptProcedure>(count);
        for (var i = 0; i < count; i++)
        {
            var (nameOffset, flags, time, condition, body, arguments) = raw[i];
            var name = identifiers.Find(nameOffset);
            if (name is null)
            {
                conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.NameMissing,
                    ProcedureTableOffset + ProcedureEntryLength * i, i,
                    $"procedure {i}'s name offset 0x{nameOffset:X} names no identifier"));
            }

            var bodyEnd = BodyEndOf(body, starts, span.Length, codeStart, i, conditions);
            int? sharesWith = owners.TryGetValue(body, out var owner) && owner != i && body != 0 ? owner : null;
            if (sharesWith is not null && i != 0 && sharesWith != 0)
            {
                conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.SharedBody, (int)body, i,
                    $"procedure {i} shares the body of procedure {sharesWith}"));
            }

            procedures.Add(new FalloutScriptProcedure
            {
                Index = i,
                NameOffset = nameOffset,
                Name = name,
                Flags = flags,
                Time = time,
                ConditionOffset = condition,
                BodyOffset = body,
                ArgumentCount = arguments,
                BodyEnd = bodyEnd,
                SharesBodyWith = sharesWith
            });
        }

        return procedures;
    }

    private static int BodyEndOf(
        uint body, uint[] starts, int length, int codeStart, int index, List<FalloutScriptCondition> conditions)
    {
        if (body == 0)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.BodyOffsetZero, null, index,
                "the body offset is 0: no body (a truncated compile)"));
            return 0;
        }

        if (body == length)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.BodyAtEndOfFile, (int)body, index,
                "the body starts at the end of the file: an empty body"));
            return length;
        }

        if (body < codeStart || body > length)
        {
            conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.BodyOutsideCode, null, index,
                $"the body offset 0x{body:X} is not inside the code (0x{codeStart:X} to 0x{length:X})"));
            return 0;
        }

        var next = Array.BinarySearch(starts, body);
        return next >= 0 && next + 1 < starts.Length ? (int)starts[next + 1] : length;
    }

    private static List<FalloutScriptInstruction> Decode(
        ReadOnlySpan<byte> span, FalloutScriptOpcodeTable table, int codeStart, int initEnd,
        List<FalloutScriptProcedure> procedures, List<FalloutScriptCondition> conditions)
    {
        // A capacity from the code's length (3.72 bytes an instruction on the 1998 CD; 2 at the least, 6 at the most)
        // grows the list once at worst instead of from empty; it bounds nothing.
        var instructions = new List<FalloutScriptInstruction>(
            Math.Min(MaximumInstructions, Math.Max(0, span.Length - codeStart) / 3 + 16));
        var regions = new List<(int Start, int End, int? Procedure)>();
        if (codeStart < initEnd)
        {
            regions.Add((codeStart, initEnd, null));
        }

        foreach (var procedure in procedures.Where(p => p.HasBody).GroupBy(p => p.BodyOffset)
                     .Select(g => g.OrderBy(p => p.SharesBodyWith is null ? 0 : 1).First())
                     .OrderBy(p => p.BodyOffset))
        {
            regions.Add(((int)procedure.BodyOffset, procedure.BodyEnd, procedure.Index));
        }

        foreach (var (start, end, procedure) in regions)
        {
            var left = MaximumInstructions - instructions.Count;
            if (left <= 0)
            {
                conditions.Add(new FalloutScriptCondition(FalloutScriptConditionKind.OverBound, start, procedure,
                    $"the script has more than {MaximumInstructions} instructions; this code is not decoded"));
                continue;
            }

            var stop = FalloutScriptDisassembler.Decode(
                span, start, end, table, Math.Min(left, MaximumBodyInstructions), instructions, procedure);
            if (stop is not null)
            {
                conditions.Add(stop);
            }
        }

        return instructions;
    }

    /// <summary>
    ///     The operand conditions a linear look finds: string and name operands that name no entry, 0x8015's string
    ///     value, and uses of an opcode whose effect is not settled.
    /// </summary>
    private static IEnumerable<FalloutScriptCondition> FindOperandConditions(FalloutScriptFile file)
    {
        var list = file.Instructions;
        for (var i = 0; i < list.Count; i++)
        {
            var instruction = list[i];
            var opcode = file.OpcodeTable.Find(instruction.Word);
            if (opcode is { IsEffectUnsettled: true })
            {
                yield return new FalloutScriptCondition(FalloutScriptConditionKind.EffectNotSettled,
                    instruction.Offset, file.ProcedureAt(instruction.Offset),
                    $"{opcode.Name}: the two readers read this handler's effect differently");
            }

            if (instruction.Word != FalloutScriptInstruction.StringPush || instruction.Operand is not { } operand)
            {
                continue;
            }

            var asName = FalloutScriptExpressionReader.IsNameOperand(list, i);
            var found = asName ? file.Identifiers.Find(operand) : file.Strings.Find(operand);
            if (found is null)
            {
                yield return new FalloutScriptCondition(FalloutScriptConditionKind.OperandOutsideTable,
                    instruction.Offset, file.ProcedureAt(instruction.Offset),
                    $"the {(asName ? "name" : "string")} operand 0x{operand:X} names no entry of its table");
            }

            if (!asName && i + 2 < list.Count && list[i + 2].Value == FalloutScriptExpressionReader.StoreExternalValue
                && list[i + 1].Word == FalloutScriptInstruction.StringPush)
            {
                yield return new FalloutScriptCondition(FalloutScriptConditionKind.StringValueAsName,
                    instruction.Offset, file.ProcedureAt(instruction.Offset),
                    "the value 0x8015 stores is a string, printed as a value");
            }
        }
    }

    private static bool OffsetsAscend(IReadOnlyList<FalloutScriptInstruction> instructions)
    {
        for (var i = 1; i < instructions.Count; i++)
        {
            if (instructions[i].Offset <= instructions[i - 1].Offset)
            {
                return false;
            }
        }

        return true;
    }

    private static int Search(IReadOnlyList<FalloutScriptInstruction> instructions, int offset)
    {
        var low = 0;
        var high = instructions.Count - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var at = instructions[middle].Offset;
            if (at == offset)
            {
                return middle;
            }

            if (at < offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
    }

    /// <summary>
    ///     The index of the procedure whose body holds <paramref name="offset" />, or null for the init code.
    /// </summary>
    /// <param name="offset">A file offset inside the code.</param>
    /// <returns>The owning procedure's index, or null.</returns>
    public int? ProcedureAt(int offset)
    {
        FalloutScriptProcedure? best = null;
        foreach (var procedure in Procedures)
        {
            if (procedure.HasBody && procedure.SharesBodyWith is null && offset >= procedure.BodyOffset
                && offset < procedure.BodyEnd)
            {
                best = procedure;
            }
        }

        return best?.Index;
    }
}
