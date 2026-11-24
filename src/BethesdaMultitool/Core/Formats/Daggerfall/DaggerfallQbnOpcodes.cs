using System.Globalization;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>The FALL.EXE build whose quest tables apply. Chosen by the caller, never inferred from a quest file.</summary>
internal enum DaggerfallQbnBuild
{
    /// <summary>1.07 (the Steam release): an 88-entry dispatch table, opcodes 0..87.</summary>
    Release107,

    /// <summary>1.0 (the September 1996 CD): an 87-entry dispatch table, opcodes 0..86.</summary>
    Release10
}

/// <summary>How the 1.07 game runs an opcode.</summary>
internal enum DaggerfallQbnDispatch
{
    /// <summary>The tick dispatcher (<c>sub_29958</c>, jump table 0x299B4) has a handler for it.</summary>
    Tick,

    /// <summary>
    ///     The tick dispatcher skips it and the event walker (<c>sub_2B26B</c>; <c>sub_2C406</c> for op 78) handles it:
    ///     ops 1, 2, 3, 5, 21, 28, 71, 73 and 78.
    /// </summary>
    Event,

    /// <summary>No handler in either walker (ops 14, 15, 18, 32, 40, 41), or past the build's table.</summary>
    None
}

/// <summary>
///     What an operand slot holds where the opcode's handler fixes it, for the slots read from FALL.EXE and
///     independently verified (<see cref="DaggerfallQbnOpcodes.UnitOf" />). Each of these handlers reads the slot's i32
///     at +7 whatever the slot's kind; retail stores an immediate in every one of them.
/// </summary>
internal enum DaggerfallQbnOperandUnit
{
    /// <summary>No unit is read for the slot: it is shown as stored.</summary>
    None,

    /// <summary>
    ///     A DAGGER.SND sound id, slot 1 of op 60 (play sound) and op 84 (play sound every): both handlers pass action
    ///     +0x1C to the play routine (1.07 0x2A992 and 0x2B147), which finds the FIRST directory entry carrying the id
    ///     (<c>bsa_find</c>, 0x13087..0x1308F) and stops the game with an internal error when none does and sound is
    ///     on.
    /// </summary>
    SoundId,

    /// <summary>
    ///     Op 84's slot 2: an interval in game minutes. The handler plays only when the minute clock
    ///     (<c>[0x195BF4]</c>, the SAVEVARS minute count) modulo action +0x2B is 0, once per clock value (1.07
    ///     0x2B0EF..0x2B110).
    /// </summary>
    IntervalMinutes,

    /// <summary>
    ///     Op 50's slot 1: the movie number the handler formats as <c>anim%04d.vid</c> (action +0x1C, 1.07 0x2A660).
    /// </summary>
    MovieNumber,

    /// <summary>
    ///     Op 8's slot 1: the lowest quest number. The handler loads <c>s%07d.qbn</c> for a random number in [slot 1,
    ///     slot 2] (action +0x1C and +0x2B passed to the random routine, 1.07 0x29BE2..0x29BEE).
    /// </summary>
    QuestFirst,

    /// <summary>Op 8's slot 2: the highest quest number of that range.</summary>
    QuestLast
}

/// <summary>
///     The opcode side of a quest program: the operand count the loader writes over each action, and the opcode names.
///     Read from FALL.EXE 1.07 and the 1.0 CD and independently verified, 2026-10-13
///     (<c>TestOutput/daggerfall-qbn-re-20261013/REPORT.md</c>, <c>TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md</c>).
/// </summary>
/// <remarks>
///     <para>
///         The loader sets <c>[action + 4] = COUNT.DAT[i16 opcode] - '0'</c> (1.07 0x3359B..0x335B0; the buffer is ARENA2's
///         <c>count.dat</c>, read at 0x4EFC6), so an action's EFFECTIVE operand count is COUNT.DAT's, not the file's: 8 retail
///         op-7 records store 2 where COUNT.DAT says 5, and the game resolves their slots 2..4 (residue copied from the
///         previous record). <see cref="ForDataRoot" /> reads the install's COUNT.DAT and checks it against the baked table of
///         the chosen build; without one the baked table is used. The table's LENGTH is the exe's (88 opcodes in 1.07, 87 in
///         1.0), not the number of digits: the Steam COUNT.DAT holds 89 digits (op 88 is '0' and unused) and the CD's 88
///         (op 87 is '0', where 1.07's is '5').
///     </para>
///     <para>
///         Names: the investigator matched 3,824 of 5,518 actions uniquely to daggerfall-unity's decompiled scripts of these
///         exact files (MIT, used as a naming oracle only) and the verifier checked 25 handlers against them. Opcodes no
///         source names are <c>op&lt;N&gt;</c>: 14, 15, 16, 17, 18, 20, 25, 32, 33, 40, 41, 42, 45, 47, 62, 66, 67, 74,
///         75 and 80 (17 occurs in retail in both builds, 42 only on the CD).
///     </para>
///     <para>
///         Ops 60 and 63 were read from their handlers in both builds and independently verified on 2026-10-14
///         (<c>TestOutput/qbn-60-63-re-20261014</c> and its <c>-verify</c>; the reports, lost in the 2026-10-15
///         TestOutput wipe, are restored from the session transcript in
///         <c>TestOutput/daggerfall-quest-q1q2-20261015/receipts</c>). "play sound" (60) is BMT's name, as no source
///         names it (daggerfall-unity prints <c>_0x3c_</c>): its handler (1.07 0x2A976) makes op 84's play call without
///         op 84's interval, chance and timestamp gates and without a done check, so it plays again on every quest tick
///         while its owner is set. "add foe face" (63) is op 55's add-face worker given a foe, and matches
///         daggerfall-unity's "add foe _x_ face"; it keys the face by the foe object's u16 serial while op 64 drops by
///         its u32 record id, so op 64 never removes a face op 63 added.
///     </para>
/// </remarks>
internal sealed class DaggerfallQbnOpcodes
{
    /// <summary>The operand-count file's name in ARENA2.</summary>
    public const string CountFileName = "COUNT.DAT";

    /// <summary>The operand slots an action has.</summary>
    public const int MaximumOperands = 5;

    // COUNT.DAT's digits for the opcodes each exe dispatches: the Steam file's first 88 bytes and the CD file's first 87
    // (the two files agree on every opcode below 87).
    private const string Baked107 = "3332531535442255343222332334243333552423444322222221552223112332222433542335222313244225";
    private const string Baked10 = "333253153544225534322233233424333355242344432222222155222311233222243354233522231324422";

    private static readonly string?[] Names =
    [
        "place item at", "toting item and npc clicked", "killed foe", "clicked item", "give pc", // 0-4
        "dropped item at", "end quest", "clear", "start quest", "create foe every", // 5-9
        "add dialog", "dialog link", "start timer", "stop timer", null, // 10-14
        null, null, null, null, "reveal place", // 15-19
        null, "injured foe", "place foe at", "log step", "remove log step", // 20-24
        null, "get item", "reveal place in province", "clicked npc", "prompt", // 25-29
        "place npc at", "daily from to", null, null, "pick one of", // 30-34
        "start task", "take item from pc", "repute with npc exceeds do", "rumor mill", "give item to foe", // 35-39
        null, null, null, "pc at place set", "destroy npc", // 40-44
        null, "hide npc", null, "restore npc", "cure disease", // 45-49
        "play video", "say", "when and", "when or", "make item permanent", // 50-54
        "add npc face", "drop npc face", "item used do", "cure vampirism", "cure lycanthropy", // 55-59
        "play sound", "change repute with", null, "add foe face", "drop foe face", // 60-64
        "legal repute", null, null, "restrain foe", "cast spell on foe", // 65-69
        "have item set", "clicked npc with gold otherwise do", "make pc ill with", "cast spell do", null, // 70-74
        null, "give pc notify", "level completed", "when individual available", "when repute with individual at least", // 75-79
        null, "create npc at", "mute npc", "transfer pc inside", "play sound every", // 80-84
        "add npc as questor", "drop npc as questor", "send foe every" // 85-87
    ];

    private static readonly HashSet<int> EventOpcodes = [1, 2, 3, 5, 21, 28, 71, 73, 78];

    private static readonly HashSet<int> UnhandledOpcodes = [14, 15, 18, 32, 40, 41];

    private readonly int[] _counts;

    private DaggerfallQbnOpcodes(DaggerfallQbnBuild build, int[] counts, string source,
        IReadOnlyList<DaggerfallQbnDiagnostic> diagnostics)
    {
        Build = build;
        _counts = counts;
        Source = source;
        Diagnostics = diagnostics;
    }

    /// <summary>The build whose table length and baked counts apply.</summary>
    public DaggerfallQbnBuild Build { get; }

    /// <summary>How many opcodes the build's dispatcher has entries for (88 or 87).</summary>
    public int OpcodeCount => _counts.Length;

    /// <summary>The operand count per opcode, 0..5.</summary>
    public IReadOnlyList<int> OperandCounts => _counts;

    /// <summary>
    ///     Where the counts came from: COUNT.DAT as the caller names it (<c>ARENA2\COUNT.DAT</c> from
    ///     <see cref="ForDataRoot" />), or the baked table.
    /// </summary>
    public string Source { get; }

    /// <summary>Where COUNT.DAT disagrees with, or falls short of, the baked table of <see cref="Build" />.</summary>
    public IReadOnlyList<DaggerfallQbnDiagnostic> Diagnostics { get; }

    /// <summary>The baked table of a build (1.07 unless told otherwise).</summary>
    public static DaggerfallQbnOpcodes ForBuild(DaggerfallQbnBuild build = DaggerfallQbnBuild.Release107)
    {
        var baked = BakedDigits(build);
        var counts = new int[baked.Length];
        for (var op = 0; op < counts.Length; op++)
        {
            counts[op] = baked[op] - '0';
        }

        return new DaggerfallQbnOpcodes(build, counts, string.Create(CultureInfo.InvariantCulture,
            $"baked {BuildLabel(build)} table"), []);
    }

    /// <summary>
    ///     The table the game would load from a COUNT.DAT image: byte <c>op</c> minus '0' for every opcode the build
    ///     dispatches. A byte that is not '0'..'5', or a file too short to reach an opcode, keeps the baked value and
    ///     raises a diagnostic; so does every digit that differs from the baked table.
    /// </summary>
    public static DaggerfallQbnOpcodes FromCountDat(ReadOnlySpan<byte> countDat,
        DaggerfallQbnBuild build = DaggerfallQbnBuild.Release107, string source = CountFileName)
    {
        ArgumentNullException.ThrowIfNull(source);

        var culture = CultureInfo.InvariantCulture;
        var baked = BakedDigits(build);
        var label = BuildLabel(build);
        var counts = new int[baked.Length];
        var diagnostics = new List<DaggerfallQbnDiagnostic>();
        for (var op = 0; op < counts.Length; op++)
        {
            var bakedCount = baked[op] - '0';
            if (op >= countDat.Length)
            {
                counts[op] = bakedCount;
                continue;
            }

            var value = countDat[op];
            if (value is < (byte)'0' or > (byte)'5')
            {
                counts[op] = bakedCount;
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.CountTableEntryInvalid,
                    string.Create(culture,
                        $"{source}: byte {op} is 0x{value:X2}, not an operand count '0'..'5'; op {op} keeps the baked {label} count {bakedCount}")));
                continue;
            }

            counts[op] = value - '0';
            if (counts[op] != bakedCount)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.CountTableDiffers,
                    string.Create(culture,
                        $"{source} gives op {op} {counts[op]} operand(s); the baked {label} table gives {bakedCount}")));
            }
        }

        if (countDat.Length < counts.Length)
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.CountTableShort,
                string.Create(culture,
                    $"{source} holds {countDat.Length} byte(s) for the {counts.Length} opcodes of {label}; ops {countDat.Length}..{counts.Length - 1} keep the baked counts")));
        }

        return new DaggerfallQbnOpcodes(build, counts, source, diagnostics);
    }

    /// <summary>
    ///     The table for an install's data root (ARENA2): its COUNT.DAT when present (name matched ignoring case), else the
    ///     baked table of <paramref name="build" />. The table's <see cref="Source" /> names the file by the data root's
    ///     own folder name (taken from its full path, so <c>.</c> gives a real name) and the file's name as
    ///     <see cref="HostPath.TryResolveExisting" /> returns it (<c>ARENA2\COUNT.DAT</c>), never by its location on
    ///     this computer: it is shown on the quest page, in the listing and in the diagnostics. The name's case follows
    ///     the host: on Windows the exact probe succeeds whatever the file's own spelling, so it reads
    ///     <c>COUNT.DAT</c>; on a case-sensitive host it is the spelling found on disk.
    /// </summary>
    public static DaggerfallQbnOpcodes ForDataRoot(string dataRoot,
        DaggerfallQbnBuild build = DaggerfallQbnBuild.Release107)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);

        var path = Directory.Exists(dataRoot) ? HostPath.TryResolveExisting(dataRoot, CountFileName) : null;
        if (path is null || !File.Exists(path))
        {
            return ForBuild(build);
        }

        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot)));
        var name = Path.GetFileName(path);
        return FromCountDat(File.ReadAllBytes(path), build, folder.Length > 0 ? folder + "\\" + name : name);
    }

    /// <summary>The effective operand count of an opcode, when the table has an entry for it.</summary>
    public bool TryGetOperandCount(int opcode, out int count)
    {
        if (opcode >= 0 && opcode < _counts.Length)
        {
            count = _counts[opcode];
            return true;
        }

        count = 0;
        return false;
    }

    /// <summary>How the build runs an opcode (see <see cref="DaggerfallQbnDispatch" />).</summary>
    public DaggerfallQbnDispatch DispatchOf(int opcode)
    {
        if (opcode < 0 || opcode >= _counts.Length || UnhandledOpcodes.Contains(opcode))
        {
            return DaggerfallQbnDispatch.None;
        }

        return EventOpcodes.Contains(opcode) ? DaggerfallQbnDispatch.Event : DaggerfallQbnDispatch.Tick;
    }

    /// <summary>Whether a source names the opcode.</summary>
    public static bool IsNamed(int opcode)
    {
        return opcode >= 0 && opcode < Names.Length && Names[opcode] is not null;
    }

    /// <summary>The opcode's name, or <c>op&lt;N&gt;</c> when no source names it.</summary>
    public static string NameOf(int opcode)
    {
        return IsNamed(opcode) ? Names[opcode]! : string.Create(CultureInfo.InvariantCulture, $"op{opcode}");
    }

    /// <summary>
    ///     The unit of an operand slot whose meaning the opcode's handler fixes
    ///     (<see cref="DaggerfallQbnOperandUnit" />), or <see cref="DaggerfallQbnOperandUnit.None" />: slot 0 (the
    ///     owner) and every slot not read here. Op 84's slot 3 is its chance
    ///     (<see cref="DaggerfallQbnAction.TryGetChance" />), not a unit.
    /// </summary>
    public static DaggerfallQbnOperandUnit UnitOf(int opcode, int slot)
    {
        return (opcode, slot) switch
        {
            (8, 1) => DaggerfallQbnOperandUnit.QuestFirst,
            (8, 2) => DaggerfallQbnOperandUnit.QuestLast,
            (50, 1) => DaggerfallQbnOperandUnit.MovieNumber,
            (60, 1) or (84, 1) => DaggerfallQbnOperandUnit.SoundId,
            (84, 2) => DaggerfallQbnOperandUnit.IntervalMinutes,
            _ => DaggerfallQbnOperandUnit.None
        };
    }

    /// <summary>A short label for a build, e.g. "1.07".</summary>
    public static string BuildLabel(DaggerfallQbnBuild build)
    {
        return build == DaggerfallQbnBuild.Release10 ? "1.0" : "1.07";
    }

    private static string BakedDigits(DaggerfallQbnBuild build)
    {
        return build switch
        {
            DaggerfallQbnBuild.Release107 => Baked107,
            DaggerfallQbnBuild.Release10 => Baked10,
            _ => throw new ArgumentOutOfRangeException(nameof(build), build, "Unknown FALL.EXE build.")
        };
    }
}
