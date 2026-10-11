namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>Where GAME.EXE's start drop stands the player's feet (<see cref="BattlespireStartDrop" />).</summary>
/// <param name="Feet">
///     The feet's y in GAME.EXE's frame (world units, y DOWN, as POSI stores it): the topmost surface's height truncated
///     toward zero, or the marker's own y when no surface lies in the window.
/// </param>
/// <param name="Surface">The topmost surface's y before truncation, or null when no surface lies in the window.</param>
/// <param name="Hits">How many triangles the vertical segment crossed inside the window.</param>
internal readonly record struct BattlespireStartDropResult(int Feet, double? Surface, int Hits)
{
    /// <summary>Whether a surface lay in the window (else the feet stay at the marker).</summary>
    public bool Hit => Surface is not null;
}
