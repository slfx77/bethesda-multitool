namespace BethesdaMultitool.Core.Diagnostics;

/// <summary>
///     Decides whether a request from outside for a full garbage collection is granted. WinUI holds its reference lock
///     from the start of every full collection to its end, a background one too, so each stops the window: 150 to 250 ms
///     with a game world in memory. The collector runs the ones it needs by itself; a request on top of those is granted
///     only when none has run for a while.
/// </summary>
/// <param name="clock">Times the spacing.</param>
/// <param name="completed">The number of full collections so far.</param>
/// <param name="spacing">How long no full collection may have run before a request is granted.</param>
internal sealed class FullCollectionSpacing(TimeProvider clock, Func<int> completed, TimeSpan spacing)
{
    private int _known = completed();
    private long _last = clock.GetTimestamp();

    /// <summary>
    ///     Whether the request is granted. Called from one thread. A request that finds a collection it did not know of
    ///     counts the time from there, since the collector does not say when it ran.
    /// </summary>
    internal bool Grant()
    {
        var now = clock.GetTimestamp();
        var known = completed();
        if (known != _known)
        {
            _known = known;
            _last = now;
            return false;
        }

        if (clock.GetElapsedTime(_last, now) < spacing)
        {
            return false;
        }

        _last = now;
        return true;
    }
}
