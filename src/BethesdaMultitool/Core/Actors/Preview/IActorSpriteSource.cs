namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     A game's adapter for one sprite actor: the catalog the view lists at once, and each clip's frames read on demand
///     (a Fallout critter can have more than a hundred animation files, so nothing past the catalog is read up front).
///     Implementations decode through the game's existing route (the Fallout critter mount, the shared sprite pipeline)
///     and never through a decoder of their own.
/// </summary>
internal interface IActorSpriteSource
{
    /// <summary>The actor's clips, directions and variants; known when the source is opened.</summary>
    ActorSpriteCatalog Catalog { get; }

    /// <summary>Reads one clip's frames. Called on a worker thread; it may be called again for the same clip.</summary>
    /// <param name="clip">The clip's index in <see cref="ActorSpriteCatalog.Clips" />.</param>
    /// <param name="cancellationToken">Checked between files and directions.</param>
    /// <returns>The clip; its entry is the catalog's own instance.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the catalog.</exception>
    /// <exception cref="InvalidDataException">The clip's files do not decode, or exceed the clip budget.</exception>
    /// <exception cref="IOException">A file could not be read.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    ActorSpriteClip LoadClip(int clip, CancellationToken cancellationToken);
}
