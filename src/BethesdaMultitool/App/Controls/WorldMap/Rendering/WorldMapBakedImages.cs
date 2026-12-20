using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.WorldData;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.Graphics.DirectX;

namespace BethesdaMultitool;

/// <summary>Owns only the baked overview bitmap and the current cell's tile bitmaps for the active device.</summary>
internal sealed class WorldMapBakedImages(MorrowindXboxBakedMap map) : IDisposable
{
    private readonly List<(CanvasBitmap Bitmap, Matrix3x2 ToMapPlane)> _tiles = [];
    private CanvasDevice? _device;
    private CanvasBitmap? _overview;
    private CellRecord? _cell;

    internal bool DrawOverview(CanvasDrawingSession drawing)
    {
        if (map.OverviewToMapPlane is not Matrix3x2 placement) return false;
        var device = drawing.Device;
        EnsureDevice(device);
        var world = map.World;
        _overview ??= CreateBitmap(device, world.DecodeRgba(), world.Side);
        DrawPicture(drawing, _overview, placement);
        return true;
    }

    internal bool DrawCell(CanvasDrawingSession drawing, CellRecord cell)
    {
        var device = drawing.Device;
        EnsureDevice(device);
        if (!ReferenceEquals(cell, _cell))
        {
            ReleaseTiles();
            try
            {
                foreach (var tile in map.GetCellTiles(cell))
                    _tiles.Add((CreateBitmap(device, tile.Picture.DecodeRgba(), MorrowindXboxMapFile.TileSide), tile.ToMapPlane));
                _cell = cell;
            }
            catch
            {
                ReleaseTiles();
                throw;
            }
        }

        foreach (var (bitmap, placement) in _tiles) DrawPicture(drawing, bitmap, placement);
        return _tiles.Count > 0;
    }

    private void EnsureDevice(CanvasDevice device)
    {
        if (ReferenceEquals(device, _device)) return;
        Dispose();
        _device = device;
    }

    private static CanvasBitmap CreateBitmap(CanvasDevice device, byte[] rgba, int side) =>
        CanvasBitmap.CreateFromBytes(device, rgba, side, side, DirectXPixelFormat.R8G8B8A8UIntNormalized);

    private static void DrawPicture(CanvasDrawingSession drawing, CanvasBitmap bitmap, Matrix3x2 placement)
    {
        var view = drawing.Transform;
        var size = bitmap.SizeInPixels;
        var pixels = new Rect(0, 0, size.Width, size.Height);
        drawing.Transform = placement * view;
        try { drawing.DrawImage(bitmap, pixels, pixels, 1f, CanvasImageInterpolation.NearestNeighbor); }
        finally { drawing.Transform = view; }
    }

    private void ReleaseTiles()
    {
        foreach (var (bitmap, _) in _tiles) bitmap.Dispose();
        _tiles.Clear();
        _cell = null;
    }

    public void Dispose()
    {
        _overview?.Dispose();
        _overview = null;
        ReleaseTiles();
        _device = null;
    }
}
