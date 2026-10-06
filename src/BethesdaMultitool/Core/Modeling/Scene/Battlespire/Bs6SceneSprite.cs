using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One flat sprite as the scene resolved it (<see cref="Bs6SceneSprites" />): the billboard quad document of its BSI
///     image and the placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="Name">The sprite name as FILN gives it (for example <c>monster1</c>).</param>
/// <param name="Document">The quad document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, or null.</param>
/// <param name="Width">The image's width in pixels, or 0.</param>
/// <param name="Height">The image's height in pixels, or 0.</param>
/// <param name="IsFrame0">Whether the image holds more than frame 0, so the quad carries a frame-0 derivation.</param>
/// <param name="Reason">Why the sprite is unresolved, or null.</param>
internal sealed record Bs6SceneSprite(
    string Name,
    ModelDocument? Document,
    ModelDocument? Placement,
    int Width,
    int Height,
    bool IsFrame0,
    string? Reason)
{
    /// <summary>Whether the sprite resolved to a placeable document.</summary>
    public bool IsResolved => Placement is not null;
}
