namespace BethesdaMultitool.Core.Games;

/// <summary>
///     Whether a game's worlds are walkable 3D scenes or flat 2D maps only (<see cref="GameProfile.WorldDimensions" />;
///     design section 6 of <c>docs/design/one-world-viewer-design-20261007.md</c>).
/// </summary>
/// <remarks>
///     This is the game's capability, not an entry's: a three-dimensional game's world entry still offers a 3D view only
///     when its scene is decoded (an Oblivion PSP zone whose world does not read offers none), while a two-dimensional
///     game's entries never offer one, so the world viewer creates no 3D presenter for it.
/// </remarks>
public enum WorldDimensions
{
    /// <summary>
    ///     3D worlds: every plugin-era game, the XnGine games, Shadowkey, Stormhold, Dawnstar, Oblivion PSP and
    ///     Brotherhood of Steel. The default, so a profile states only the exception.
    /// </summary>
    ThreeDimensional = 0,

    /// <summary>2D worlds only: Fallout 1 and 2, Fallout Tactics, and Oblivion mobile (J2ME).</summary>
    TwoDimensional = 1
}
