using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The one dispatch from a classic actor's <see cref="ClassicActorPicture" /> to its actor-view source, beside
///     <see cref="ClassicActorPictureSource" /> (which stays the portrait and <c>classic actors export</c> route): Fallout
///     and Fallout 2 critters through the tab's critter mount (<see cref="FalloutCritterSpriteSource" />), Daggerfall
///     creatures through the shared sprite pipeline (<see cref="DaggerfallCreatureSpriteSource" />), and every other
///     picture set as stills (<see cref="ClassicPictureSetSpriteSource" />).
/// </summary>
internal static class ClassicActorSpriteSources
{
    /// <summary>Opens an actor's source. Runs on a worker thread.</summary>
    /// <param name="installRoot">The install the actor was read from.</param>
    /// <param name="picture">The actor's picture description.</param>
    /// <param name="fallout">The install's critter reader; required for a Fallout or Fallout 2 critter.</param>
    /// <param name="cancellationToken">Handed to the adapter.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException">A Fallout critter without its install's reader.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The picture names a game with no drawing.</exception>
    internal static IActorSpriteSource Open(string installRoot, ClassicActorPicture picture,
        FalloutCritterPictures? fallout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentNullException.ThrowIfNull(picture);
        cancellationToken.ThrowIfCancellationRequested();
        switch (picture.Game)
        {
            case nameof(BethesdaGame.Fallout1) or nameof(BethesdaGame.Fallout2):
                ArgumentNullException.ThrowIfNull(fallout);
                return FalloutCritterSpriteSource.Open(fallout, picture.Key, cancellationToken);
            case nameof(BethesdaGame.Daggerfall):
                return DaggerfallCreatureSpriteSource.Open(installRoot, picture.Key, cancellationToken);
            default:
                return ClassicPictureSetSpriteSource.From(
                    ClassicActorPictureSource.Draw(installRoot, picture, cancellationToken, fallout));
        }
    }
}
