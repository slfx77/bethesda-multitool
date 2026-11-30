namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>A sprite actor's clip with its frames: one run per catalog direction, null where the clip has no art.</summary>
internal sealed class ActorSpriteClip
{
    /// <summary>Creates a loaded clip.</summary>
    /// <param name="entry">The catalog entry the clip was read for (the same instance the catalog lists).</param>
    /// <param name="runs">One entry per catalog direction, in catalog order; at least one is not null.</param>
    /// <param name="actionFrame">The frame the file stores as the action's (a Fallout FRM's word), or null.</param>
    /// <exception cref="ArgumentException">Every run is null.</exception>
    internal ActorSpriteClip(ActorSpriteClipEntry entry, IReadOnlyList<ActorSpriteRun?> runs, int? actionFrame)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(runs);
        if (runs.All(static run => run is null))
        {
            throw new ArgumentException("A loaded clip holds art for at least one direction.", nameof(runs));
        }

        Entry = entry;
        Runs = runs;
        ActionFrame = actionFrame;
    }

    /// <summary>The catalog entry the clip was read for.</summary>
    internal ActorSpriteClipEntry Entry { get; }

    /// <summary>One run per catalog direction; null where the clip has no art for that direction.</summary>
    internal IReadOnlyList<ActorSpriteRun?> Runs { get; }

    /// <summary>The stored action frame, or null.</summary>
    internal int? ActionFrame { get; }

    /// <summary>The bytes every run's frames hold.</summary>
    internal long ByteCount => Runs.Sum(static run => run?.ByteCount ?? 0);

    /// <summary>The first direction at or after <paramref name="preferred" /> (wrapping) that has art.</summary>
    /// <param name="preferred">The direction asked for.</param>
    /// <returns>A direction with a run.</returns>
    internal int DirectionWithArt(int preferred)
    {
        var count = Runs.Count;
        var start = preferred >= 0 && preferred < count ? preferred : 0;
        for (var step = 0; step < count; step++)
        {
            var direction = (start + step) % count;
            if (Runs[direction] is not null)
            {
                return direction;
            }
        }

        throw new InvalidOperationException("A loaded clip holds art for at least one direction.");
    }
}
