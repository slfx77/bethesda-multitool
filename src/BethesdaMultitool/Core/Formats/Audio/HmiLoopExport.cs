using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     How an HMI playback treats the song's global loop (<c>audio decode --loop</c>; see <see cref="HmiPlayer" />).
/// </summary>
internal enum HmiLoopMode
{
    /// <summary>
    ///     FALL.EXE's playback until the global loop end (FE 15) would jump back the first time: the intro and one
    ///     pass, what the game plays before it repeats. A song without a global loop plays to its end of track, and so
    ///     does one whose loop counter resets to 0 (its FE 15 falls through).
    /// </summary>
    Once,

    /// <summary>
    ///     FALL.EXE's playback until the global loop end would jump back the K-th time: the intro and K passes, with
    ///     the engine's jumps between them (read from FALL.EXE and verified against its emulated player:
    ///     <see cref="HmiLoopExport.JumpRuleStatus" />).
    /// </summary>
    Passes,

    /// <summary>
    ///     The stored events once straight through, every FE event sending nothing (for the FE 13 and FE 15, which test
    ///     a counter, the engine's play with its loop counters at 0): every event of every track, the tail after the
    ///     loop end included; the .mid carries <c>loopStart</c> and <c>loopEnd</c> markers for a looping player.
    /// </summary>
    Stream
}

/// <summary>
///     An HMI playback's loop choice: an <see cref="HmiLoopMode" /> and, for <see cref="HmiLoopMode.Passes" />, the
///     pass count. <see cref="Once" /> is the default for the .mid and for every render (owner decisions D2 and D3,
///     2026-10-21, taking C6's recommendation: the .mid once through, C6's choice B in section 7 of
///     TestOutput/quiet-music-investigation-20261020/DESIGN.md, whose section 0b holds the decisions). The CLI reads
///     the one <c>--loop</c> vocabulary XMIDI uses (<see cref="XmidiLoopExport.Parse" />) and converts it with
///     <see cref="From" />; XMIDI's <c>markers</c> has no HMI counterpart, since an HMI stream already carries the
///     markers.
/// </summary>
internal sealed record HmiLoopExport
{
    /// <summary>
    ///     The largest pass count <see cref="ForPasses" /> accepts: XMIDI's
    ///     (<see cref="XmidiLoopExport.MaximumPasses" />).
    /// </summary>
    public const int MaximumPasses = XmidiLoopExport.MaximumPasses;

    /// <summary>
    ///     How far the jump rules a <see cref="HmiLoopMode.Passes" /> playback applies are established: read from
    ///     FALL.EXE (TestOutput/daggerfall-hmi-re-20261013/REPORT.md:57-63, :132) and verified by V-JUMP
    ///     (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 4; TestOutput/re-batch-20261022/loop-jump,
    ///     REPORT-from-journal.md, reproduced by an independent harness in VERDICT-from-journal.json): FALL.EXE 1.07's
    ///     own player, emulated with its loop counters as stored, hands the driver exactly the messages of the S1
    ///     package's Python mirror of <see cref="HmiPlayer" /> (TestOutput/music-s1-hmi-loop-20261021,
    ///     receipts/scripts/hmi_s1_mirror.py), message for message, on all 130 looping MIDI.BSA songs through three
    ///     jumps (1,038,095 messages) and through ten, and on synthetic songs carrying the rules no shipped jump
    ///     exercises. The C# itself was not run there; its tests pin it to that mirror (the synthetic expectations, and
    ///     in DaggerfallHmiRetailTests the jump figures and every song's passes:2 file). Scope: device A001, whose
    ///     channel table is A000's (twelve songs also on A002, through two jumps), master 127 (LOOPVEC also at 100), a
    ///     freshly initialized driver (<see cref="HmiPlayer.InitAssumption" />); the emulation ran no other device type
    ///     and not the loaded-save master 128 (of a jump's messages only a restored CC 7 reads the master volume, and
    ///     no shipped jump restores one). The 1.0 CD build's player is instruction-identical by masked comparison (161
    ///     functions, the whole jump path) but was not emulated.
    /// </summary>
    public const string JumpRuleStatus = "jump rules verified against FALL.EXE 1.07 by emulation";

    /// <summary>Why <see cref="From" /> refuses XMIDI's <c>markers</c> for an HMI song.</summary>
    public const string MarkersRefusal =
        "'markers' applies to XMIDI songs only; an HMI song takes once, passes:K or stream (an HMI stream keeps its loopStart and loopEnd markers).";

    private const string PassesPrefix = "passes:";

    private HmiLoopExport(HmiLoopMode mode, int passes)
    {
        Mode = mode;
        Passes = passes;
    }

    /// <summary>The intro and one pass of the loop, to the global loop end (the default).</summary>
    public static HmiLoopExport Once { get; } = new(HmiLoopMode.Once, 1);

    /// <summary>The stored stream straight through, with <c>loopStart</c> and <c>loopEnd</c> markers.</summary>
    public static HmiLoopExport Stream { get; } = new(HmiLoopMode.Stream, 1);

    /// <summary>How the loop is treated.</summary>
    public HmiLoopMode Mode { get; }

    /// <summary>
    ///     Passes of the loop the playback plays: the count for <see cref="HmiLoopMode.Passes" />, else 1.
    /// </summary>
    public int Passes { get; }

    /// <summary><paramref name="passes" /> passes of the loop; 1 is <see cref="Once" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="passes" /> is outside 1 to <see cref="MaximumPasses" />.
    /// </exception>
    public static HmiLoopExport ForPasses(int passes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(passes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(passes, MaximumPasses);
        return passes == 1 ? Once : new HmiLoopExport(HmiLoopMode.Passes, passes);
    }

    /// <summary>The HMI counterpart of a parsed <c>--loop</c> value: once, passes:K and stream carry over.</summary>
    /// <exception cref="InvalidOperationException">
    ///     The choice is <c>markers</c> (<see cref="MarkersRefusal" />).
    /// </exception>
    public static HmiLoopExport From(XmidiLoopExport choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return choice.Mode switch
        {
            XmidiLoopMode.Once => Once,
            XmidiLoopMode.Passes => ForPasses(choice.Passes),
            XmidiLoopMode.Stream => Stream,
            _ => throw new InvalidOperationException(MarkersRefusal)
        };
    }

    /// <summary>The choice as the CLI prints it, for example "loop: 3 passes".</summary>
    public string Describe()
    {
        return Mode switch
        {
            HmiLoopMode.Passes => string.Create(CultureInfo.InvariantCulture, $"loop: {Passes} passes"),
            HmiLoopMode.Stream => "loop: the stored stream straight through",
            _ => "loop: once through"
        };
    }

    /// <summary>
    ///     The choice as a conversion's song text names it when the loop was applied: "loop: once through", or
    ///     "loop: 3 passes, jump rules verified against FALL.EXE 1.07 by emulation".
    /// </summary>
    public string DescribeApplied()
    {
        return Mode == HmiLoopMode.Passes
            ? string.Create(CultureInfo.InvariantCulture, $"loop: {Passes} passes, {JumpRuleStatus}")
            : Describe();
    }

    /// <summary>The <c>--loop</c> value that selects this choice.</summary>
    public override string ToString()
    {
        return Mode switch
        {
            HmiLoopMode.Passes => string.Create(CultureInfo.InvariantCulture, $"{PassesPrefix}{Passes}"),
            HmiLoopMode.Stream => "stream",
            _ => "once"
        };
    }
}
