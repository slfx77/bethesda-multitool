using System.Numerics;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>
///     The fixed framing of a speech-frame render: a front orthographic view (screen right is -X, screen up is +Z, nearer
///     is +Y) sized once from the bound parts' rest poses, so every frame of a run is drawn at the same scale and offset.
/// </summary>
/// <param name="Width">The image width in pixels.</param>
/// <param name="Height">The image height in pixels.</param>
/// <param name="CenterRight">The screen-right coordinate (-X) drawn at the image's horizontal center.</param>
/// <param name="CenterUp">The screen-up coordinate (+Z) drawn at the image's vertical center.</param>
/// <param name="PixelsPerUnit">The uniform scale from model units to pixels.</param>
/// <param name="BoundsMin">The rest poses' minimum corner, in the parts' geometry-local frame.</param>
/// <param name="BoundsMax">The rest poses' maximum corner, in the parts' geometry-local frame.</param>
internal sealed record ActorSpeechRenderView(int Width, int Height, float CenterRight, float CenterUp,
    float PixelsPerUnit, Vector3 BoundsMin, Vector3 BoundsMax);
