using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The quest page's place among a quest's candidate faces (<see cref="DaggerfallQuestFaceGallery" />), which its
///     previous and next buttons step through, and what the page says about the face shown: whose face, which action
///     adds it, which sheet and image (a FACE sheet's random image) or record (KIDS00I0's, chosen by sex and race
///     byte), the sex and race byte that select it, and where it stands among the candidates.
///     The game picks one of them at run time; the page never claims which. Every text is a resource
///     (<c>DaggerfallQuestFaces_*</c>, listed in <see cref="ResourceKeys" />); names and file names are raw.
/// </summary>
internal sealed class DaggerfallQuestFaceCursor
{
    /// <summary>The automation name of the page's faces.</summary>
    internal const string StripNameKey = Prefix + "StripName";

    /// <summary>The previous button's automation name and tooltip.</summary>
    internal const string PreviousKey = Prefix + "Previous";

    /// <summary>The next button's automation name and tooltip.</summary>
    internal const string NextKey = Prefix + "Next";

    private const string Prefix = "DaggerfallQuestFaces_";

    private readonly DaggerfallQuestFaceGallery _gallery;

    /// <summary>Starts at the first picture.</summary>
    /// <param name="gallery">The quest's drawn faces.</param>
    /// <exception cref="ArgumentNullException">The gallery is null.</exception>
    internal DaggerfallQuestFaceCursor(DaggerfallQuestFaceGallery gallery)
    {
        ArgumentNullException.ThrowIfNull(gallery);
        _gallery = gallery;
    }

    /// <summary>Every resource key the faces use, each with the arguments its use passes.</summary>
    internal static IReadOnlyList<string> ResourceKeys { get; } =
        [Prefix + "Caption", Prefix + "CaptionRecord", Prefix + "NotDrawn", StripNameKey, PreviousKey, NextKey];

    /// <summary>How many pictures there are.</summary>
    internal int Count => _gallery.Pictures.Count;

    /// <summary>The zero-based place of the picture shown.</summary>
    internal int Index { get; private set; }

    /// <summary>The picture shown, or null when nothing was drawn.</summary>
    internal DaggerfallQuestFacePicture? Current => Count == 0 ? null : _gallery.Pictures[Index];

    /// <summary>Whether the buttons have anywhere to go: two or more pictures.</summary>
    internal bool CanStep => Count > 1;

    /// <summary>
    ///     Moves by <paramref name="delta" /> pictures, wrapping past either end; nothing without a picture.
    /// </summary>
    /// <param name="delta">-1 for previous, 1 for next.</param>
    internal void Step(int delta)
    {
        if (Count == 0)
        {
            return;
        }

        Index = (int)(((Index + (long)delta) % Count + Count) % Count);
    }

    /// <summary>
    ///     The shown picture's caption, e.g. <c>Face of P0:qgiver (action #6): FACE10I0.CIF image 3, female, race byte
    ///     0. 24 of 44.</c>, or for KIDS00I0, whose record the sex and race byte choose, <c>... KIDS00I0.CIF record 1,
    ///     female, race byte 0. 1 of 2.</c>; null when nothing was drawn.
    /// </summary>
    /// <returns>The caption, or null.</returns>
    internal DocumentText? Caption()
    {
        if (Current is not { } picture)
        {
            return null;
        }

        var candidate = picture.Candidate;
        var key = string.Equals(candidate.Sheet, DaggerfallQuestMediaUse.KidsSheet, StringComparison.OrdinalIgnoreCase)
            ? Prefix + "CaptionRecord"
            : Prefix + "Caption";
        return DocumentText.Resource(key, picture.Face.TargetLabel, picture.Face.ActionIndex, candidate.Sheet,
            candidate.Record, DaggerfallQuestDocument.SexText(candidate.Sex), candidate.RaceByte, Index + 1, Count);
    }

    /// <summary>The files a candidate could not be drawn from, or null when every candidate was drawn.</summary>
    /// <returns>The line, or null.</returns>
    internal DocumentText? NotDrawn()
    {
        return _gallery.NotDrawn.Count == 0
            ? null
            : DocumentText.Resource(Prefix + "NotDrawn", string.Join(", ", _gallery.NotDrawn));
    }
}
