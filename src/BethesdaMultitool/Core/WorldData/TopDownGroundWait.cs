namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Decides whether the 2D map holds back an unfinished top-down overlay pass because some visible cell's ground was
///     not yet in the pass's depth. Such a pass draws partly buried objects whole, and the next pass hides them as their
///     ground arrives, so showing it made objects blink on and off while the ground streamed in. A pass is held while
///     the ground keeps arriving; ground that stops arriving (a cell held back by the memory limit) ends the wait after
///     <see cref="StalledPassLimit" /> passes without progress, so the overlay never waits for ground that cannot come.
/// </summary>
internal sealed class TopDownGroundWait
{
    /// <summary>The passes in a row without ground progress that end the wait.</summary>
    internal const int StalledPassLimit = 2;

    private int _lastPending = -1;
    private int _stalledPasses;

    /// <summary>Whether a pass with this many visible cells short of ground is held back.</summary>
    /// <param name="groundCellsPending">The visible cells whose ground was not in the pass's depth.</param>
    /// <returns>True to hold the pass back and ask again.</returns>
    public bool ShouldHold(int groundCellsPending)
    {
        if (groundCellsPending <= 0)
        {
            return false;
        }

        // Fewer cells pending is progress; more is a new view. Either starts the count again.
        _stalledPasses = groundCellsPending == _lastPending ? _stalledPasses + 1 : 0;
        _lastPending = groundCellsPending;
        return _stalledPasses < StalledPassLimit;
    }

    /// <summary>Forgets the passes held so far: called when a pass is shown or the overlay is dropped.</summary>
    public void Reset()
    {
        _lastPending = -1;
        _stalledPasses = 0;
    }
}
