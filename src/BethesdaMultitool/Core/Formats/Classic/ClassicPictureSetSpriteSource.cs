using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     A classic actor whose drawing is a set of still pictures (<see cref="ClassicActorPictureSource.Draw" />) for the
///     actor view. Oblivion mobile's four standing facings (keys <c>facing1</c> to <c>facing4</c>) become one clip,
///     "Standing", with the facings as its directions, in the set's order; any other set (Stormhold's and Dawnstar's
///     near, middle and far pictures, which are distances, not directions) becomes one single-picture clip per picture
///     with one direction. Nothing plays: every run is one frame. A picture the drawing could not make keeps its reason
///     in the notes.
/// </summary>
internal sealed class ClassicPictureSetSpriteSource : IActorSpriteSource
{
    private const string FacingPrefix = "facing";

    private readonly ActorSpriteClip[] _clips;

    private ClassicPictureSetSpriteSource(ActorSpriteCatalog catalog, ActorSpriteClip[] clips)
    {
        Catalog = catalog;
        _clips = clips;
    }

    /// <inheritdoc />
    public ActorSpriteCatalog Catalog { get; }

    /// <summary>Builds the source from a drawn set.</summary>
    /// <param name="pictures">The set.</param>
    /// <returns>The source; an empty catalog when no picture was drawn.</returns>
    internal static ClassicPictureSetSpriteSource From(ClassicActorPictureSet pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var lines = pictures.Frames.Select(static frame => frame.Missing).OfType<string>().Prepend(pictures.Caption);
        var notes = lines.Where(static line => !string.IsNullOrWhiteSpace(line))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var facings = pictures.Frames.Count > 0 &&
                      pictures.Frames.All(static frame => frame.Key.StartsWith(FacingPrefix, StringComparison.Ordinal));
        return facings ? Facings(pictures, notes) : Pictures(pictures, notes);
    }

    /// <inheritdoc />
    public ActorSpriteClip LoadClip(int clip, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, _clips.Length);
        cancellationToken.ThrowIfCancellationRequested();
        return _clips[clip];
    }

    private static ClassicPictureSetSpriteSource Facings(ClassicActorPictureSet pictures, List<string> notes)
    {
        var directions = pictures.Frames
            .Select(static frame => new ActorSpriteDirection(frame.Key, frame.AccessibleName))
            .ToArray();
        var runs = pictures.Frames.Select(Run).ToArray();
        if (runs.All(static run => run is null))
        {
            return Empty(notes);
        }

        var entry = new ActorSpriteClipEntry("standing", "Standing", pictures.Caption, 0);
        var catalog = new ActorSpriteCatalog([entry], directions, ["All"], null, 0, 0, notes);
        return new ClassicPictureSetSpriteSource(catalog, [new ActorSpriteClip(entry, runs, null)]);
    }

    private static ClassicPictureSetSpriteSource Pictures(ClassicActorPictureSet pictures, List<string> notes)
    {
        var entries = new List<ActorSpriteClipEntry>();
        var clips = new List<ActorSpriteClip>();
        foreach (var frame in pictures.Frames)
        {
            if (Run(frame) is not { } run)
            {
                continue;
            }

            var entry = new ActorSpriteClipEntry(frame.Key, frame.AccessibleName, pictures.Caption, 0);
            entries.Add(entry);
            clips.Add(new ActorSpriteClip(entry, [run], null));
        }

        if (clips.Count == 0)
        {
            return Empty(notes);
        }

        var catalog = new ActorSpriteCatalog(entries, [new ActorSpriteDirection("drawn", "As drawn")], ["All"], null, 0,
            0, notes);
        return new ClassicPictureSetSpriteSource(catalog, [.. clips]);
    }

    private static ClassicPictureSetSpriteSource Empty(List<string> notes)
    {
        var reason = string.Join(" ", notes.Where(static note => !string.IsNullOrWhiteSpace(note)));
        return new ClassicPictureSetSpriteSource(
            ActorSpriteCatalog.Empty(reason.Length > 0 ? reason : "No picture was drawn."), []);
    }

    private static ActorSpriteRun? Run(ClassicActorFrame frame) =>
        frame is { Rgba: { } rgba, Width: > 0, Height: > 0 }
            ? new ActorSpriteRun([new ActorSpriteFrame(frame.Width, frame.Height, rgba)], SpriteAnimation.OursUnread,
                false, frame.AccessibleName)
            : null;
}
