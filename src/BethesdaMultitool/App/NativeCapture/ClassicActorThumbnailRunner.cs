using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Images;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>
///     The native half of <see cref="ClassicActorThumbnailSource" />'s Redguard rest-mesh tile (CORE-SPLIT): the
///     text that was its <c>#if WINDOWS_GUI</c> CaptureRestMesh capture and retirement retry, moved into the Windows
///     executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class ClassicActorThumbnailRunner
{
    /// <summary>
    ///     Captures the prepared rest mesh; a failed capture retries retirement on this same thread. A scene that states a
    ///     portrait region (<see cref="BethesdaViewerScene.ActorPortraitRegion" />, a Redguard person) is captured by the
    ///     actor portrait camera framed on that region; any other keeps the orthographic model tile.
    /// </summary>
    /// <param name="scene">The prepared rest-mesh scene, with drawable geometry.</param>
    /// <param name="cellPixels">The square tile extent.</param>
    /// <param name="retirementFailed">Called before the throw when the retry fails too: the source stops.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The drawn tile.</returns>
    internal static ActorTileResult CaptureRestMesh(BethesdaViewerScene scene, int cellPixels, Action retirementFailed,
        CancellationToken token)
    {
        try
        {
            var sprite = scene.ActorPortraitRegion is not null
                ? NpcNativeCapture12.CapturePrepared(scene, cellPixels, portrait: true, token)
                : NpcNativeCapture12.CapturePreparedModel(scene, cellPixels, token).Sprite;
            return ActorTileResult.Drawn(new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels));
        }
        catch (Exception captureFailure)
        {
            // A retry must occur here, on the same thread as the native capture.
            try { NpcNativeCapture12.RetryRetirementOnCurrentThread(); }
            catch (Exception retirementFailure)
            {
                retirementFailed();
                throw new AggregateException("Redguard actor capture could not retire its native resources.",
                    captureFailure, retirementFailure);
            }

            throw;
        }
    }
}
