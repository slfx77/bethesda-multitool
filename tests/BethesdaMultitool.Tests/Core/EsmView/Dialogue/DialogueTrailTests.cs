using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     CHOICES-STEPPER M3: the conversation path. A pick appends a stop (or moves onto the same stop ahead and keeps
///     the path), Back and Forward move the shown stop only, a stamp keeps the selection and scroll row of the stop
///     left, the path keeps its newest hundred stops, and every move returns a new trail (a window entry's copy holds).
///     Synthetic reply steps; no node (resolved by id).
/// </summary>
public sealed class DialogueTrailTests
{
    private const uint A = 0xA;
    private const uint B = 0xB;
    private const uint C = 0xC;
    private const uint D = 0xD;
    private const uint FirstSource = 0x101;
    private const uint SecondSource = 0x102;
    private const uint ThirdSource = 0x103;

    private static readonly uint[] AThenD = [A, D];
    private static readonly uint[] AThenB = [A, B];

    /// <summary>
    ///     A started path holds one stop, shown, with nowhere to move and no choice taken from it. The empty path has
    ///     no stop (cursor -1), a stamp leaves it as it is, and its first pick starts a path. Near misses: a cursor of
    ///     1, or Back possible from the first stop.
    /// </summary>
    [Fact]
    public void Start_holds_one_stop()
    {
        var trail = DialogueTrail.Start(Step(A), null);
        var fromEmpty = DialogueTrail.Empty.Take(Step(A), null);

        Assert.Equal(A, Assert.Single(trail.Entries).Step.TopicFormId);
        Assert.Equal(0, trail.Cursor);
        Assert.False(trail.CanBack);
        Assert.False(trail.CanForward);
        Assert.Null(trail.Taken);
        Assert.Equal(A, trail.Current!.Step.TopicFormId);
        Assert.Equal(-1, DialogueTrail.Empty.Cursor);
        Assert.Null(DialogueTrail.Empty.Current);
        Assert.Same(DialogueTrail.Empty, DialogueTrail.Empty.Stamp(Step(A), 3));
        Assert.Equal(0, fromEmpty.Cursor);
        Assert.Equal(A, Assert.Single(fromEmpty.Entries).Step.TopicFormId);
    }

    /// <summary>
    ///     A, B, C, then Back shows B with C as the choice taken from it and Forward possible; Forward shows C again.
    ///     Near misses: Back dropping C from the path, or Taken naming the stop shown.
    /// </summary>
    [Fact]
    public void Back_and_Forward_keep_the_path()
    {
        var trail = DialogueTrail.Start(Step(A), null).Take(Step(B, FirstSource), null)
            .Take(Step(C, SecondSource), null);

        var back = trail.Back();
        var forward = back.Forward();

        Assert.Equal(B, back.Current!.Step.TopicFormId);
        Assert.Equal(C, back.Taken);
        Assert.True(back.CanForward);
        Assert.True(back.CanBack);
        Assert.Equal(3, back.Entries.Count);
        Assert.Equal(C, forward.Current!.Step.TopicFormId);
        Assert.False(forward.CanForward);
        Assert.Null(forward.Taken);
    }

    /// <summary>
    ///     Back twice to A, then the same choice again (B from the same source INFO) moves onto the stop ahead: the
    ///     path ahead (C) is kept and B keeps the selection and scroll row stamped when it was left. Near misses: C
    ///     cut, or B replaced by a new stop without its selection.
    /// </summary>
    [Fact]
    public void The_same_choice_keeps_the_path_ahead()
    {
        var trail = DialogueTrail.Start(Step(A), null)
            .Take(Step(B, FirstSource), null)
            .Stamp(DialogueStepRules.WithSelection(Step(B, FirstSource), 0x77), 5)
            .Take(Step(C, SecondSource), null)
            .Back()
            .Back()
            .Take(Step(B, FirstSource), null);

        var current = trail.Current!;
        Assert.Equal(1, trail.Cursor);
        Assert.Equal(3, trail.Entries.Count);
        Assert.Equal(0x77u, current.Step.SelectedResponseFormId);
        Assert.Equal(5, current.FirstVisibleRow);
        Assert.Equal(C, trail.Taken);
    }

    /// <summary>
    ///     Back twice to A, then another choice cuts what was ahead and appends: D, or B from another source INFO, is
    ///     the new second stop and nothing follows it. Near misses: D inserted before B and C, or B from another source
    ///     taken for the same stop.
    /// </summary>
    [Fact]
    public void Another_choice_cuts_the_path_ahead()
    {
        var atA = DialogueTrail.Start(Step(A), null)
            .Take(Step(B, FirstSource), null)
            .Take(Step(C, SecondSource), null)
            .Back()
            .Back();

        var other = atA.Take(Step(D, FirstSource), null);
        var otherSource = atA.Take(Step(B, ThirdSource), null);

        Assert.Equal(AThenD, other.Entries.Select(entry => entry.Step.TopicFormId));
        Assert.Equal(1, other.Cursor);
        Assert.False(other.CanForward);
        Assert.Equal(AThenB, otherSource.Entries.Select(entry => entry.Step.TopicFormId));
        Assert.Equal(ThirdSource, otherSource.Current!.Step.PromptSourceInfoFormId);
        Assert.Equal(1, otherSource.Cursor);
        Assert.False(otherSource.CanForward);
    }

    /// <summary>
    ///     The stop left keeps what was stamped on it before the pick (its selection 0x77 and first visible row 12);
    ///     the new stop starts unselected at the top. The trail's Take does not stamp: its caller stamps first
    ///     (DialogueStepper.Take through Capture, M3's "Take stamps the stop left"), as this test does by hand. Near
    ///     misses: the stamp lost by the pick, or the stamp copied onto the new stop.
    /// </summary>
    [Fact]
    public void Take_stamps_the_stop_left()
    {
        var trail = DialogueTrail.Start(Step(A), null)
            .Stamp(DialogueStepRules.WithSelection(Step(A), 0x77), 12)
            .Take(Step(B, FirstSource), null);

        Assert.Equal(0x77u, trail.Entries[0].Step.SelectedResponseFormId);
        Assert.Equal(12, trail.Entries[0].FirstVisibleRow);
        Assert.Null(trail.Entries[1].Step.SelectedResponseFormId);
        Assert.Equal(0, trail.Entries[1].FirstVisibleRow);
    }

    /// <summary>
    ///     A start and 120 picks keep the newest 100 stops (the window history's limit): the last pick shown, the 21st
    ///     pick first. Near misses: 101 stops kept, or the newest stop dropped instead of the oldest.
    /// </summary>
    [Fact]
    public void The_path_keeps_the_newest_hundred()
    {
        var trail = DialogueTrail.Start(Step(0x1000), null);
        for (uint topic = 1; topic <= 120; topic++)
        {
            trail = trail.Take(Step(topic, topic), null);
        }

        Assert.Equal(100, trail.Entries.Count);
        Assert.Equal(99, trail.Cursor);
        Assert.Equal(120u, trail.Current!.Step.TopicFormId);
        Assert.Equal(21u, trail.Entries[0].Step.TopicFormId);
    }

    /// <summary>
    ///     A move, a stamp and a pick each return a new trail: the trail they were called on keeps its cursor, its
    ///     stops and its stamps, so a window entry's copy holds. Near misses: a cursor or a list changed in place.
    /// </summary>
    [Fact]
    public void A_move_returns_a_new_trail()
    {
        var trail = DialogueTrail.Start(Step(A), null).Take(Step(B, FirstSource), null)
            .Take(Step(C, SecondSource), null);

        var back = trail.Back();
        _ = back.Stamp(DialogueStepRules.WithSelection(Step(B, FirstSource), 0x77), 3);
        _ = back.Take(Step(D, ThirdSource), null);

        Assert.Equal(2, trail.Cursor);
        Assert.Equal(C, trail.Current!.Step.TopicFormId);
        Assert.Equal(1, back.Cursor);
        Assert.Null(back.Current!.Step.SelectedResponseFormId);
        Assert.Equal(3, back.Entries.Count);
        Assert.Equal(C, back.Taken);
    }

    /// <summary>
    ///     Back at the first stop and Forward at the last leave the path as it is, and so do both on the empty path.
    ///     Near misses: a cursor past either end, or a wrap to the other end.
    /// </summary>
    [Fact]
    public void The_ends_do_not_move()
    {
        var trail = DialogueTrail.Start(Step(A), null).Take(Step(B, FirstSource), null);

        var atLast = trail.Forward();
        var atFirst = trail.Back().Back();

        Assert.Equal(1, atLast.Cursor);
        Assert.Equal(2, atLast.Entries.Count);
        Assert.Equal(0, atFirst.Cursor);
        Assert.Equal(2, atFirst.Entries.Count);
        Assert.Equal(-1, DialogueTrail.Empty.Back().Cursor);
        Assert.Equal(-1, DialogueTrail.Empty.Forward().Cursor);
    }

    /// <summary>A reply step to the topic from the source INFO, with no selection or filters.</summary>
    private static DialogueStep Step(uint topic, uint? source = null) =>
        new(topic, "A prompt.", source, null, null, null, DialogueStepEntry.Reply);
}
