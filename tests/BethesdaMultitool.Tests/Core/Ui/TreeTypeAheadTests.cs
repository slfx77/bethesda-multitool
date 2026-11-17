using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     Type-ahead of the browser trees (design P3 section 3.3): prefix match, case ignored, wrapping, a repeated
///     letter cycling, a longer prefix keeping its row, and the 1 s reset read from an injected clock.
/// </summary>
public sealed class TreeTypeAheadTests
{
    private static readonly string?[] Rows =
    [
        "Characters",
        "Quests & Dialogue",
        "Items",
        "Newheim's Flagon",
        "New Vegas",
        "Nellie",
        null,
        "  Notes"
    ];

    /// <summary>One letter picks the first row after the selection that starts with it, case ignored.</summary>
    [Fact]
    public void Letter_PicksTheNextRowStartingWithIt()
    {
        var typeAhead = new TreeTypeAhead(new ManualClock());

        Assert.Equal(1, typeAhead.Next('q', Rows, -1));
    }

    /// <summary>
    ///     "N", "N", "N", "N" steps through the four rows starting with N (one with leading spaces) and wraps.
    ///     Near miss: a repeated letter read as the prefix "nn", which matches nothing.
    /// </summary>
    [Fact]
    public void RepeatedLetter_CyclesAndWraps()
    {
        var clock = new ManualClock();
        var typeAhead = new TreeTypeAhead(clock);

        var first = typeAhead.Next('N', Rows, 0);
        var second = typeAhead.Next('n', Rows, first ?? -1);
        var third = typeAhead.Next('N', Rows, second ?? -1);
        var fourth = typeAhead.Next('N', Rows, third ?? -1);
        var fifth = typeAhead.Next('N', Rows, fourth ?? -1);

        Assert.Equal(3, first);
        Assert.Equal(4, second);
        Assert.Equal(5, third);
        Assert.Equal(7, fourth);
        Assert.Equal(3, fifth);
    }

    /// <summary>
    ///     "Ne" then "w" lands on "Newheim's Flagon" and stays there; "New V" moves on to "New Vegas" (the design's
    ///     look: type "Ne" in the Dialogue tree). Near miss: each letter searched from the row after the selection,
    ///     which skips the row the longer prefix still names.
    /// </summary>
    [Fact]
    public void LongerPrefix_KeepsTheCurrentRowWhileItMatches()
    {
        var typeAhead = new TreeTypeAhead(new ManualClock());

        var n = typeAhead.Next('N', Rows, -1);
        var ne = typeAhead.Next('e', Rows, n ?? -1);
        var nel = typeAhead.Next('l', Rows, ne ?? -1);

        Assert.Equal(3, n);
        Assert.Equal(3, ne);
        Assert.Equal(5, nel);
        Assert.Equal("Nel", typeAhead.Prefix);
    }

    /// <summary>
    ///     A pause longer than one second starts a new prefix; a shorter one keeps it. Near miss: no reset (after the
    ///     pause "I" would extend "Q" into "QI" and match nothing).
    /// </summary>
    [Fact]
    public void Pause_ResetsThePrefix()
    {
        var clock = new ManualClock();
        var typeAhead = new TreeTypeAhead(clock);

        Assert.Equal(1, typeAhead.Next('Q', Rows, -1));
        clock.Advance(TimeSpan.FromMilliseconds(1001));
        Assert.Equal(2, typeAhead.Next('i', Rows, 1));
        Assert.Equal("i", typeAhead.Prefix);

        clock.Advance(TimeSpan.FromMilliseconds(900));
        Assert.Null(typeAhead.Next('z', Rows, 2));
        Assert.Equal("iz", typeAhead.Prefix);
    }

    /// <summary>A control character is ignored and leaves the prefix alone; an empty tree matches nothing.</summary>
    [Fact]
    public void ControlCharacterAndEmptyTree_PickNothing()
    {
        var typeAhead = new TreeTypeAhead(new ManualClock());

        Assert.Null(typeAhead.Next('\t', Rows, -1));
        Assert.Equal("", typeAhead.Prefix);
        Assert.Null(typeAhead.Next('a', Array.Empty<string?>(), -1));
    }

    /// <summary>A clock the test moves by hand.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 17, 5, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
