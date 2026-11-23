using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>One picture of an actor for a view.</summary>
/// <param name="Key">A stable name for files and tests: <c>near</c>, <c>mid</c>, <c>far</c>, <c>facing1</c> to <c>facing4</c>.</param>
/// <param name="AccessibleName">"Near: the cell straight ahead", "Middle slots", "Far slots", "Facing 2, up-right".</param>
/// <param name="Rgba">Width x Height x 4 bytes, row-major, or null when <paramref name="Missing" /> says why not.</param>
/// <param name="Width">The width in pixels (0 when <paramref name="Rgba" /> is null).</param>
/// <param name="Height">The height in pixels (0 when <paramref name="Rgba" /> is null).</param>
/// <param name="TopOffset">Pixels below the row's top at which this picture starts.</param>
/// <param name="Missing">Why there is no picture, or null.</param>
internal sealed record ClassicActorFrame(
    string Key,
    string AccessibleName,
    byte[]? Rgba,
    int Width,
    int Height,
    int TopOffset,
    string? Missing);

/// <summary>An actor's pictures (at most four), the caption and the status line of the export index.</summary>
/// <param name="Frames">The frames, in view order.</param>
/// <param name="Caption">What is drawn, from which pictures, and every reason that applies.</param>
/// <param name="Status">
///     "drawn", "drawn; " and a caveat, "partly drawn: " and the reasons, or "not drawn: " and the reasons
///     (<see cref="ClassicActorPictureSource.StatusOf" />).
/// </param>
internal sealed record ClassicActorPictureSet(IReadOnlyList<ClassicActorFrame> Frames, string Caption, string Status)
{
    /// <summary>The most frames a set holds (the Actors tab shows four images).</summary>
    public const int MaxFrames = 4;
}

/// <summary>
///     The one dispatch from a classic actor's <see cref="ClassicActorPicture" /> to its drawing, for the Actors tab and
///     <c>classic actors export</c>: Oblivion mobile's four standing facings
///     (<see cref="OblivionMobileActorListBuilder.DrawSet" />), Stormhold's and Dawnstar's near, middle and far pictures
///     (<see cref="TravelsActorPictures.DrawFromInstall" />).
/// </summary>
internal static class ClassicActorPictureSource
{
    /// <summary>Draws an actor's pictures from the install it was read from.</summary>
    /// <param name="installRoot">The install: the JAR, or the folder it was unpacked into.</param>
    /// <param name="picture">The actor's picture description.</param>
    /// <param name="cancellationToken">Checked before the drawing and handed to the Travels drawing.</param>
    /// <param name="fallout">Optional reader for this Fallout install, shared across consecutive selections or a batch.</param>
    /// <returns>The pictures; never throws for a missing or unreadable install, archive member or picture (the caption says what failed).</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentException">The install root is blank, or a Travels key is malformed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The picture names another game.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static ClassicActorPictureSet Draw(string installRoot, ClassicActorPicture picture,
        CancellationToken cancellationToken, FalloutCritterPictures? fallout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentNullException.ThrowIfNull(picture);
        cancellationToken.ThrowIfCancellationRequested();
        if (picture.Game is nameof(BethesdaGame.Fallout1) or nameof(BethesdaGame.Fallout2))
        {
            if (fallout is not null) return fallout.Draw(picture.Key, cancellationToken);
            var game = picture.Game == nameof(BethesdaGame.Fallout1) ? BethesdaGame.Fallout1 : BethesdaGame.Fallout2;
            using var reader = new FalloutCritterPictures(game, installRoot);
            return reader.Draw(picture.Key, cancellationToken);
        }
        return picture.Game switch
        {
            nameof(BethesdaGame.Daggerfall) => DaggerfallCreatureActors.Draw(installRoot, picture.Key, cancellationToken),
            OblivionMobileActorListBuilder.PictureGame => OblivionMobileActorListBuilder.DrawSet(installRoot, picture.Key),
            nameof(BethesdaGame.Stormhold) => TravelsActorPictures.DrawFromInstall(BethesdaGame.Stormhold, installRoot,
                picture.Key, cancellationToken),
            nameof(BethesdaGame.Dawnstar) => TravelsActorPictures.DrawFromInstall(BethesdaGame.Dawnstar, installRoot,
                picture.Key, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(picture), picture.Game,
                "No classic actor drawing for this game.")
        };
    }

    /// <summary>
    ///     The status line of a set: no frame with pixels, "not drawn: " and every reason; every frame with pixels and
    ///     no reason, "drawn", or "drawn; " and the caveats; otherwise "partly drawn: " and every reason and caveat. The
    ///     reasons are the missing frames' <see cref="ClassicActorFrame.Missing" /> texts and
    ///     <paramref name="reasons" />, each once, joined with "; ".
    /// </summary>
    /// <param name="frames">The frames.</param>
    /// <param name="reasons">Why part of a drawn frame is missing (a figure that stops after its body).</param>
    /// <param name="caveats">What is drawn but not settled (a picture loader that may not load it).</param>
    /// <returns>The status line.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static string StatusOf(IReadOnlyList<ClassicActorFrame> frames, IReadOnlyCollection<string> reasons,
        IReadOnlyCollection<string> caveats)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(reasons);
        ArgumentNullException.ThrowIfNull(caveats);
        var because = frames.Where(static frame => frame.Rgba is null)
            .Select(static frame => frame.Missing)
            .OfType<string>()
            .Concat(reasons)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var notes = caveats.Distinct(StringComparer.Ordinal).ToList();
        var all = string.Join("; ", because.Concat(notes).Distinct(StringComparer.Ordinal));
        if (frames.All(static frame => frame.Rgba is null))
        {
            return "not drawn: " + all;
        }

        if (because.Count > 0)
        {
            return "partly drawn: " + all;
        }

        return notes.Count == 0 ? "drawn" : "drawn; " + string.Join("; ", notes);
    }
}
