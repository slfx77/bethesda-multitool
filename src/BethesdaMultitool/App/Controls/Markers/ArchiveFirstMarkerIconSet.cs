using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.DirectX;

namespace BethesdaMultitool;

/// <summary>
///     Renders installed marker art and the square vector substitutes for New Vegas.
/// </summary>
internal sealed class ArchiveFirstMarkerIconSet : IMapMarkerIconSet
{
    private readonly Dictionary<int, CanvasBitmap> _icons;

    internal ArchiveFirstMarkerIconSet(
        BethesdaGame game,
        ICanvasResourceCreator resourceCreator,
        IEnumerable<string?> dataSourcePaths)
    {
        Game = game;
        RequiresTinting = GameProfiles.For(game).MarkersAreTinted;

        using var provider = new ArchiveFirstMapMarkerIconProvider(game, dataSourcePaths);
        _icons = provider.LoadMapIcons(payload => TryCreateBitmap(game, resourceCreator, payload), out var fromArchive);
        Logger.Instance.Info("Map marker icons {0}: {1} from {2}, {3} using fallback symbols.",
            game, fromArchive, provider.ArchivePath ?? "no installed archive", MapMarkerCatalog.For(game).Count - fromArchive);
    }

    public BethesdaGame Game { get; }
    public bool RequiresTinting { get; }
    public IReadOnlyDictionary<int, CanvasBitmap> Icons => _icons;

    public void Dispose()
    {
        foreach (var bmp in _icons.Values)
        {
            bmp.Dispose();
        }

        _icons.Clear();
    }

    /// <summary>
    ///     True for games whose marker art can carry transparent padding the draw path would
    ///     otherwise normalize over, shrinking the visible glyph and moving it off its marker
    ///     (<see cref="MapMarkerIconPixels.TrimsPadding" />). A tile that fills its texture, as
    ///     Oblivion's PC parchment tiles do, keeps its size and aspect ratio.
    /// </summary>
    private static bool TrimsArchiveIconPadding(BethesdaGame game) => MapMarkerIconPixels.TrimsPadding(game);

    private static CanvasBitmap? TryCreateBitmap(
        BethesdaGame game,
        ICanvasResourceCreator resourceCreator,
        MapMarkerIconPayload payload)
    {
        try
        {
            if (payload.Format == MapMarkerIconPayloadFormat.Dds)
            {
                var decoded = NifTextureLoader.DecodeTextureData(payload.Bytes);
                if (decoded is null)
                {
                    return null;
                }

                // Cropping padded Fallout DDS icons here gives drawing, export, hit testing and
                // accessibility the same bitmap dimensions.
                var pixels = decoded.Pixels;
                var width = decoded.Width;
                var height = decoded.Height;
                if (TrimsArchiveIconPadding(game))
                {
                    (pixels, width, height) = MapMarkerIconPixels.CropToOpaqueBounds(pixels, width, height);
                }

                var premultiplied = MapMarkerIconPixels.PremultiplyRgba(pixels);
                return CanvasBitmap.CreateFromBytes(
                    resourceCreator,
                    premultiplied,
                    width,
                    height,
                    DirectXPixelFormat.R8G8B8A8UIntNormalized);
            }

            using var stream = new MemoryStream(payload.Bytes);
            var loadTask = CanvasBitmap.LoadAsync(resourceCreator, stream.AsRandomAccessStream()).AsTask();
            Core.Orchestration.NonPumpingWait.Wait(loadTask);
            return loadTask.GetAwaiter().GetResult();
        }
        catch
        {
            return null;
        }
    }

}
