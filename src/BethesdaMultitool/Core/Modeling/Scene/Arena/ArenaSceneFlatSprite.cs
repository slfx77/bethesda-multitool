namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>One flat image a scene asked for (<see cref="ArenaSceneFlatSprites" />), drawable or with the reason it is not.</summary>
/// <param name="Name">The @FLATS name asked for (upper case, any leading '-' stripped).</param>
/// <param name="Animated">True for a <c>.DFA</c> (the game's kind letter 'D'), whose size path never reads F bit 6.</param>
/// <param name="Width">The image width in texels (header +4 of an .IMG, +6 of a .DFA), 0 when unresolved.</param>
/// <param name="Height">The image height in texels (header +6 of an .IMG, +8 of a .DFA), 0 when unresolved.</param>
/// <param name="Frames">The frame count the game animates by (a .DFA's first byte), 1 for an .IMG, 0 when unresolved.</param>
/// <param name="ImageIndex">The document image of frame 0, or null when the sprite has none.</param>
/// <param name="Reason">Why the flat draws nothing (no file, not a flat image), or null for a drawable sprite.</param>
/// <param name="ImageReason">Why a drawable sprite has no image and draws untextured (white), or null.</param>
internal sealed record ArenaSceneFlatSprite(
    string Name,
    bool Animated,
    int Width,
    int Height,
    int Frames,
    int? ImageIndex,
    string? Reason,
    string? ImageReason)
{
    /// <summary>True when the game draws the flat: the size is known.</summary>
    public bool IsDrawable => Reason is null;
}
