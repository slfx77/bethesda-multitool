using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One of Daggerfall's monster animation scripts, an ASCRnnnn.ANC entry of MONSTER.BSA, walked as FALL.EXE runs it
///     (docs/formats/reference/daggerfall.md keeps the reads and their addresses). The file is a u16 size, the u16
///     offset of the first program (6 + 3 x the table bytes), the u16 byte length of each of three u16 tables, the
///     tables (each state's program offset, 0x8000 for none, where the runner plays state 0's program; a zero table;
///     each state's record base, which the program's own 0x0B sets again) and the programs. A creature's script is ASCR
///     plus its creature id (a class enemy's: its type + 0x55, 0x786CB).
///     <para>
///         The runner takes one step a tick of the drawn record's frame period. Ops: a byte 0x80 or more draws frame
///         0xFF - b of record base + view and ends the step; 0x0B b sets the record base; 0x02 w ORs w into the flags
///         (1 the melee strike, 2 the missile); 0x03 f n draws frame f and holds it n more steps, forever when n is 0;
///         0x04 w goes to offset w; 0x07 p w goes to offset w when a random 0 to 100 is p or less. Every random branch
///         is followed, so a state lists each way it can play. A path ends where it returns to an op it ran (a loop),
///         holds forever, or goes to another state's first op (the game's +0x17 state is unchanged; that state's
///         program then runs). The other seven ops of the runner's table occur in no retail script and are refused.
///     </para>
/// </summary>
internal sealed class DaggerfallMonsterScript
{
    /// <summary>The archive that holds the scripts.</summary>
    internal const string ArchiveName = "MONSTER.BSA";

    private const int HeaderLength = 6;
    private const int NoProgram = 0x8000;
    private const int MostPathsPerState = 64;
    private const int MostStepsPerPath = 4096;

    private DaggerfallMonsterScript(string name, IReadOnlyList<DaggerfallMonsterState> states)
    {
        Name = name;
        States = states;
    }

    /// <summary>The entry's name, ASCR0007.ANC.</summary>
    internal string Name { get; }

    /// <summary>The states that have a program, in state order.</summary>
    internal IReadOnlyList<DaggerfallMonsterState> States { get; }

    /// <summary>The entry name of a script.</summary>
    /// <param name="script">The script number: a creature's id, a class enemy's type + 0x55.</param>
    /// <returns>ASCR0007.ANC.</returns>
    internal static string NameFor(int script)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(script);
        return string.Create(CultureInfo.InvariantCulture, $"ASCR{script:D4}.ANC");
    }

    /// <summary>Reads one script from MONSTER.BSA.</summary>
    /// <param name="monsterArchive">The whole archive.</param>
    /// <param name="script">The script number.</param>
    /// <returns>The script, or null when the archive holds no entry for it.</returns>
    /// <exception cref="InvalidDataException">The archive is not a named BSA, or the entry does not walk.</exception>
    internal static DaggerfallMonsterScript? TryRead(byte[] monsterArchive, int script)
    {
        ArgumentNullException.ThrowIfNull(monsterArchive);
        var archive = XnGineBsaParser.TryParse(monsterArchive, ArchiveName);
        if (archive is null || archive.IsNumbered)
        {
            throw new InvalidDataException(ArchiveName + " is not an archive of named entries.");
        }

        var name = NameFor(script);
        foreach (var entry in archive.Entries)
        {
            if (!entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (entry.Compressed)
            {
                throw new InvalidDataException($"{ArchiveName} stores {name} compressed.");
            }

            return Parse(monsterArchive.AsSpan(checked((int)entry.Offset), entry.Size), name);
        }

        return null;
    }

    /// <summary>Reads a script and walks every path of every state.</summary>
    /// <param name="bytes">The ANC entry.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <returns>The script.</returns>
    /// <exception cref="InvalidDataException">The header, a table or a program does not hold together.</exception>
    internal static DaggerfallMonsterScript Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (bytes.Length < HeaderLength)
        {
            throw new InvalidDataException($"{name} is shorter than its {HeaderLength}-byte header.");
        }

        int size = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        int start = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        int tableBytes = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        if (size != bytes.Length || tableBytes == 0 || tableBytes % 2 != 0 || start != HeaderLength + 3 * tableBytes ||
            start >= bytes.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}'s header (size {size}, programs at {start}, tables of {tableBytes} bytes) does not fit its " +
                $"{bytes.Length} bytes."));
        }

        var programs = new int[tableBytes / 2];
        var firstStateAt = new Dictionary<int, int>();
        for (var state = 0; state < programs.Length; state++)
        {
            programs[state] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(HeaderLength + 2 * state)..]);
            if (programs[state] != NoProgram)
            {
                firstStateAt.TryAdd(programs[state], state);
            }
        }

        var copy = bytes.ToArray();
        var states = new List<DaggerfallMonsterState>();
        for (var state = 0; state < programs.Length; state++)
        {
            if (programs[state] == NoProgram)
            {
                continue;
            }

            var walk = new Walk(copy, name, state, firstStateAt);
            walk.Follow(programs[state], -1, [], new Dictionary<int, int>(), 0);
            states.Add(new DaggerfallMonsterState(state, walk.Paths));
        }

        return new DaggerfallMonsterScript(name, states);
    }

    /// <summary>The walk of one state's program, depth first, a random branch's jump before its fall-through.</summary>
    private sealed class Walk(byte[] bytes, string name, int state, Dictionary<int, int> firstStateAt)
    {
        internal List<DaggerfallMonsterPath> Paths { get; } = [];

        internal void Follow(int at, int recordBase, List<DaggerfallMonsterStep> steps, Dictionary<int, int> seen,
            int flags)
        {
            while (true)
            {
                if (seen.TryGetValue(at, out var loopStep))
                {
                    Add(steps, DaggerfallMonsterPathEnd.Loop, loopStep);
                    return;
                }

                seen[at] = steps.Count;
                var op = Byte(at);
                if (op >= 0x80)
                {
                    Step(steps, recordBase, 0xFF - op, flags, at);
                    flags = 0;
                    at++;
                    continue;
                }

                switch (op)
                {
                    case 0x0B:
                        recordBase = Byte(at + 1);
                        at += 2;
                        break;
                    case 0x02:
                        flags |= Word(at + 1);
                        at += 3;
                        break;
                    case 0x03:
                        var frame = Byte(at + 1);
                        var hold = Byte(at + 2);
                        Step(steps, recordBase, frame, flags, at);
                        if (hold == 0)
                        {
                            Add(steps, DaggerfallMonsterPathEnd.Hold, 0);
                            return;
                        }

                        for (var extra = 0; extra < hold; extra++)
                        {
                            Step(steps, recordBase, frame, 0, at);
                        }

                        flags = 0;
                        at += 3;
                        break;
                    case 0x04:
                        var target = Target(at + 1);
                        if (EntersAnotherState(target, seen) is { } next)
                        {
                            Add(steps, DaggerfallMonsterPathEnd.NextState, next);
                            return;
                        }

                        at = target;
                        break;
                    case 0x07:
                        var branch = Target(at + 2);
                        if (EntersAnotherState(branch, seen) is { } other)
                        {
                            Add(steps, DaggerfallMonsterPathEnd.NextState, other);
                        }
                        else
                        {
                            Follow(branch, recordBase, [.. steps], new Dictionary<int, int>(seen), flags);
                        }

                        at += 4;
                        break;
                    default:
                        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                            $"{name} state {state}: op {op} at offset {at} is not one the retail scripts use."));
                }
            }
        }

        private int? EntersAnotherState(int target, Dictionary<int, int> seen) =>
            !seen.ContainsKey(target) && firstStateAt.TryGetValue(target, out var next) && next != state ? next : null;

        private void Step(List<DaggerfallMonsterStep> steps, int recordBase, int frame, int flags, int at)
        {
            if (recordBase < 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name} state {state} draws a frame at offset {at} before it sets its record base."));
            }

            if (steps.Count == MostStepsPerPath)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name} state {state} runs more than {MostStepsPerPath} steps without a loop or an end."));
            }

            steps.Add(new DaggerfallMonsterStep(recordBase, frame, flags));
        }

        private void Add(List<DaggerfallMonsterStep> steps, DaggerfallMonsterPathEnd end, int target)
        {
            if (Paths.Count == MostPathsPerState)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name} state {state} branches into more than {MostPathsPerState} ways."));
            }

            Paths.Add(new DaggerfallMonsterPath(steps.ToArray(), end, target));
        }

        private int Target(int at)
        {
            var target = Word(at);
            return target < bytes.Length
                ? target
                : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name} state {state} jumps to offset {target}, past its {bytes.Length} bytes."));
        }

        private int Byte(int at) => at < bytes.Length
            ? bytes[at]
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name} state {state} runs past its {bytes.Length} bytes."));

        private int Word(int at) => at + 1 < bytes.Length
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at))
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name} state {state} runs past its {bytes.Length} bytes."));
    }
}
