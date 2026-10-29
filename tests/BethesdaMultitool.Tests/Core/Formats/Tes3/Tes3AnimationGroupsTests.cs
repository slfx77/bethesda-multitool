using System.Text;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Morrowind.exe's animation-group tables and text-key parser (MW-K8 rule R6, <see cref="Tes3AnimationGroups" />):
///     the table shapes read from the executable, the per-group key lists of 0x78b300, the note split, the folded prefix
///     matches, the sound notes, the frames and the kind-gated order warnings, each with a near miss.
/// </summary>
public sealed class Tes3AnimationGroupsTests
{
    /// <summary>
    ///     150 groups with their kind counts (1 x 112, 0 x 22, 2 x 6, 7 x 4, 3 x 3, 4, 5 and 6 one each), every Idle*
    ///     group kind 1, and the key table indexed table[kind + 8 key]. Near miss: the row-major index table[8 kind + key]
    ///     gives another name for (1, 2) ("Hit" in the executable, the design's "Equip Stop" was wrong: review DR-6).
    /// </summary>
    [Fact]
    public void TablesHaveTheExecutablesShape()
    {
        var counts = Enumerable.Range(0, Tes3AnimationGroups.GroupCount)
            .GroupBy(Tes3AnimationGroups.Kind).ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(112, counts[1]);
        Assert.Equal(22, counts[0]);
        Assert.Equal(6, counts[2]);
        Assert.Equal(4, counts[7]);
        Assert.Equal(3, counts[3]);
        Assert.Equal(1, counts[4]);
        Assert.Equal(1, counts[5]);
        Assert.Equal(1, counts[6]);
        Assert.All(Enumerable.Range(0, Tes3AnimationGroups.GroupCount)
                .Where(group => Tes3AnimationGroups.GroupName(group).StartsWith("Idle", StringComparison.Ordinal)),
            group => Assert.Equal(1, Tes3AnimationGroups.Kind(group)));
        Assert.Equal("Thrust Large Follow Stop", Tes3AnimationGroups.KeyName(7, 38));
        Assert.Equal("Loop Start", Tes3AnimationGroups.KeyName(1, 2));
        Assert.Equal("", Tes3AnimationGroups.KeyName(0, 2));
        var rowMajor = Tes3AnimationGroups.KeyName((8 * 1 + 2) % 8, (8 * 1 + 2) / 8);
        Assert.Equal("Hit", rowMajor);
        Assert.NotEqual(Tes3AnimationGroups.KeyName(1, 2), rowMajor);
    }

    /// <summary>
    ///     The frame slots are the kind's leading non-empty names: 2, 4, 3, 15, 3, 8, 15 and 39 for kinds 0 to 7.
    /// </summary>
    [Fact]
    public void FrameSlotsAreTheLeadingNames()
    {
        Assert.Equal([2, 4, 3, 15, 3, 8, 15, 39],
            Enumerable.Range(0, Tes3AnimationGroups.KindCount).Select(Tes3AnimationGroups.FrameSlots).ToArray());
    }

    /// <summary>
    ///     Group keys parse with folded prefixes: "Idle: Start", "idle: loop start" and "Idle2: Stop" are group keys,
    ///     "Idle: Hit" names no key of Idle's list and "Foo" no group, both bad notes. Near miss: "Idle2: Stop" does not
    ///     take group Idle, whose "Idle:" is no prefix of it.
    /// </summary>
    [Fact]
    public void GroupKeysParseByFoldedPrefix()
    {
        var parse = Tes3AnimationGroups.Parse((0f, "Idle: Start"), (0.5f, "idle: loop start"), (1f, "Idle2: Stop"),
            (1f, "Idle: Hit"), (1f, "Foo"));
        Assert.Equal(
            [
                Tes3TextNoteKind.GroupKey, Tes3TextNoteKind.GroupKey, Tes3TextNoteKind.GroupKey,
                Tes3TextNoteKind.BadNote, Tes3TextNoteKind.BadNote
            ],
            parse.Notes.Select(note => note.Kind).ToArray());
        Assert.Equal("Idle", Tes3AnimationGroups.GroupName(parse.Notes[0].Group));
        Assert.Equal(2, parse.Notes[1].Key);
        Assert.Equal("Idle2", Tes3AnimationGroups.GroupName(parse.Notes[2].Group));
        Assert.Equal("Idle", Tes3AnimationGroups.GroupName(parse.Notes[3].Group));
        Assert.Equal(-1, parse.Notes[3].Key);
        Assert.Equal(-1, parse.Notes[4].Group);
    }

    /// <summary>
    ///     The key list is the group's own (0x78b300), not its kind's names: "HandToHand: Equip Attach" and "Crossbow: Shoot
    ///     Attach" are bad notes though their kinds name those keys. Control: "WeaponOneHand: Equip Attach" (kind 7, whose
    ///     list has it) is a group key.
    /// </summary>
    [Fact]
    public void KeysComeFromTheGroupsOwnList()
    {
        var parse = Tes3AnimationGroups.Parse((0f, "HandToHand: Equip Attach"), (0f, "Crossbow: Shoot Attach"),
            (0f, "WeaponOneHand: Equip Attach"));
        Assert.Equal(Tes3TextNoteKind.BadNote, parse.Notes[0].Kind);
        Assert.Equal(Tes3TextNoteKind.BadNote, parse.Notes[1].Kind);
        Assert.Equal(Tes3TextNoteKind.GroupKey, parse.Notes[2].Kind);
        var handToHand = Enumerable.Range(0, Tes3AnimationGroups.GroupCount)
            .Single(group => Tes3AnimationGroups.GroupName(group) == "HandToHand");
        var kind = Tes3AnimationGroups.Kind(handToHand);
        Assert.Contains("Equip Attach", Enumerable.Range(0, Tes3AnimationGroups.KeyRows)
            .Select(key => Tes3AnimationGroups.KeyName(kind, key)));
        Assert.DoesNotContain(Tes3AnimationGroups.KeyList(handToHand),
            key => Tes3AnimationGroups.KeyName(kind, key) == "Equip Attach");
    }

    /// <summary>
    ///     One key's string holds several notes split at LF (CR LF here), each parsed; a leading CR is skipped to the
    ///     first note after an LF. Near miss: reading the string as one note would make "Idle: Stop\r\nIdle2: Start" a
    ///     single Idle key.
    /// </summary>
    [Fact]
    public void NotesSplitAtLineFeeds()
    {
        var parse = Tes3AnimationGroups.Parse((0f, "Idle: Stop\r\nIdle2: Start"), (0f, "\r\nIdle3: Start"));
        Assert.Equal(3, parse.Notes.Count);
        Assert.Equal(["Idle: Stop", "Idle2: Start", "Idle3: Start"], parse.Notes.Select(note => note.Text).ToArray());
        Assert.All(parse.Notes, note => Assert.Equal(Tes3TextNoteKind.GroupKey, note.Kind));
        Assert.Equal(0, parse.Notes[1].KeyIndex);
        Assert.Equal(1, parse.Notes[2].KeyIndex);
    }

    /// <summary>
    ///     A sound note before any group key is passed over; after one it names its id, cut at ',' or ' '; a SoundGen
    ///     name must be one of the eight, folded. Near miss: "SoundGen: Growl" is a bad note though it is a sound note.
    /// </summary>
    [Fact]
    public void SoundNotesNeedAGroupAndAKnownGenerator()
    {
        var parse = Tes3AnimationGroups.Parse((0f, "Sound: AM_dart"), (0f, "Idle: Start"), (0.1f, "Sound: AM_dart 1.0 1.0"),
            (0.2f, "SoundGen: land"), (0.3f, "SoundGen: Growl"));
        Assert.Equal(Tes3TextNoteKind.IgnoredSound, parse.Notes[0].Kind);
        Assert.Equal(Tes3TextNoteKind.Sound, parse.Notes[2].Kind);
        Assert.Equal("AM_dart", parse.Notes[2].SoundName);
        Assert.Equal(Tes3TextNoteKind.SoundGen, parse.Notes[3].Kind);
        Assert.Equal("land", parse.Notes[3].SoundName);
        Assert.Equal(Tes3TextNoteKind.BadNote, parse.Notes[4].Kind);
        Assert.Equal("Growl", parse.Notes[4].SoundName);
    }

    /// <summary>
    ///     Frames are ROUND(float32(time x 15)), half to even (0.5 s x 15 = 7.5 gives 8, 0.1 s gives 2): the engine
    ///     stores the product to a float before its fistp, so 0.3f (4.5000002 in double, 4.5 as a float) gives 4 and
    ///     1f/30f (0.50000003, 0.5) gives 0, where rounding the double product gives 5 and 1 (near misses). A kind-1
    ///     Start sets Loop Start and a Stop sets Loop Stop while they are 0. Loop Stop before Loop Start warns for a
    ///     kind-1 group. Near miss: Start 1 and Stop 0 warns Stop-before-Start instead.
    /// </summary>
    [Fact]
    public void OrderWarningsFollowTheFrames()
    {
        Assert.Equal(8, Tes3AnimationGroups.Frame(0.5f));
        Assert.Equal(2, Tes3AnimationGroups.Frame(0.1f));
        Assert.Equal(4, Tes3AnimationGroups.Frame(0.3f));
        Assert.Equal(0, Tes3AnimationGroups.Frame(1f / 30f));
        Assert.Equal(int.MinValue, Tes3AnimationGroups.Frame(float.NaN));

        var loop = Tes3AnimationGroups.Parse((0f, "Idle: Start"), (1f, "Idle: Stop"), (0.2f, "Idle: Loop Stop"),
            (0.5f, "Idle: Loop Start"));
        var idle = Assert.Single(loop.Groups);
        Assert.Equal([0, 15, 8, 3], idle.Frames);
        var warning = Assert.Single(loop.Warnings);
        Assert.Equal(Tes3TextKeyOrderProblem.LoopStopBeforeLoopStart, warning.Problem);

        var stop = Tes3AnimationGroups.Parse((1f, "Idle: Start"), (0f, "Idle: Stop"));
        Assert.Equal([15, 0, 15, 0], Assert.Single(stop.Groups).Frames);
        Assert.Equal([Tes3TextKeyOrderProblem.LoopStopBeforeLoopStart, Tes3TextKeyOrderProblem.StopBeforeStart],
            stop.Warnings.Select(item => item.Problem).ToArray());
        Assert.Equal("Idle: Stop frame is before Start frame in \"m.nif\".",
            Tes3AnimationGroups.OrderWarningText(stop.Warnings[1], "m.nif"));
    }

    /// <summary>
    ///     Only kinds 0 and 1 are checked: the kind-2 group Attack1 with Stop before Start raises nothing, while the
    ///     kind-0 group Hit1 does (near miss: a check of every kind would warn for Attack1 too).
    /// </summary>
    [Fact]
    public void OnlyKindsZeroAndOneWarn()
    {
        Assert.Equal("Attack1", Tes3AnimationGroups.GroupName(131));
        Assert.Equal(2, Tes3AnimationGroups.Kind(131));
        var parse = Tes3AnimationGroups.Parse((1f, "Attack1: Start"), (0f, "Attack1: Stop"));
        Assert.Equal(2, parse.Notes.Count(note => note.Kind == Tes3TextNoteKind.GroupKey));
        Assert.Empty(parse.Warnings);

        Assert.Equal(0, Tes3AnimationGroups.Kind(19));
        Assert.Equal("Hit1", Tes3AnimationGroups.GroupName(19));
        var hit = Tes3AnimationGroups.Parse((1f, "Hit1: Start"), (0f, "Hit1: Stop"));
        Assert.Equal(Tes3TextKeyOrderProblem.StopBeforeStart, Assert.Single(hit.Warnings).Problem);
    }

    /// <summary>Admission counts LF-expanded notes and both retained strings of a sound before allocating them.</summary>
    [Fact]
    public void ExpansionBudgetsAdmitExactLimitsAndRefuseExcess()
    {
        Tes3TextKeyInput[] keys = [new(0f, Encoding.Latin1.GetBytes("Idle: Start\nSound: AM_dart"))];
        var parsed = Tes3AnimationGroups.Parse(keys, maximumNotes: 2, maximumTextCharacters: 32);
        Assert.Equal(2, parsed.Notes.Count);
        Assert.Equal("Idle: Start", parsed.Notes[0].Text);
        Assert.Equal(Tes3TextNoteKind.Sound, parsed.Notes[1].Kind);
        Assert.Equal("AM_dart", parsed.Notes[1].SoundName);
        Assert.Equal(32, parsed.RetainedTextCharacters); // 11 + 14 characters of note text, plus the 7-character id.
        Assert.Contains("1-note", Assert.Throws<NotSupportedException>(() =>
            Tes3AnimationGroups.Parse(keys, maximumNotes: 1, maximumTextCharacters: 32)).Message,
            StringComparison.Ordinal);
        Assert.Contains("character admission budget", Assert.Throws<NotSupportedException>(() =>
            Tes3AnimationGroups.Parse(keys, maximumNotes: 2, maximumTextCharacters: 31)).Message,
            StringComparison.Ordinal);
    }

    /// <summary>A cancellation raised while obtaining a key is observed before that key's notes are expanded.</summary>
    [Fact]
    public void CancellationDuringKeyReadStopsBeforeExpandingItsNotes()
    {
        using var cancellation = new CancellationTokenSource();
        var keys = new CancelingKeys(cancellation);
        var exception = Assert.Throws<OperationCanceledException>(() =>
            Tes3AnimationGroups.Parse(keys, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(1, keys.Reads);
    }

    /// <summary>Even an empty block must not return success to an already-canceled caller.</summary>
    [Fact]
    public void AlreadyCanceledTokenRejectsAnEmptyBlock()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            Tes3AnimationGroups.Parse(Array.Empty<Tes3TextKeyInput>(), cancellation.Token));
    }

    /// <summary>A deterministic cancellation source at the parser's existing key-list boundary.</summary>
    private sealed class CancelingKeys(CancellationTokenSource cancellation) : IReadOnlyList<Tes3TextKeyInput>
    {
        public int Count => 1;
        public int Reads { get; private set; }

        public Tes3TextKeyInput this[int index]
        {
            get
            {
                Assert.Equal(0, index);
                Reads++;
                cancellation.Cancel();
                return new Tes3TextKeyInput(0f, Encoding.Latin1.GetBytes("Idle: Start\nIdle: Stop"));
            }
        }

        public IEnumerator<Tes3TextKeyInput> GetEnumerator()
        {
            yield return this[0];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
