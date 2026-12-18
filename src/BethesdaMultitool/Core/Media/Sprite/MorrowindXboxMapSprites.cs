using System.Collections;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     The Xbox Morrowind's <c>Morrowind.esm.map</c> as <c>sprite</c> frames (<see cref="MorrowindXboxMapFile" />): the
///     world map first, then one picture per exterior cell and per interior tile, in the file's order. Labels are
///     <c>world</c>, <c>ext_X_Y</c> (the cell's grid) and <c>int_NNNN</c> (the interior's ordinal from 1, with
///     <c>_tK</c> for tile K of a cell of several, its place east and north of tile 1 in the detail); the names stay in
///     the detail, never in a file name. A frame is decoded only when it is read, so writing the 2,630 frames of the
///     2002 disc holds one picture at a time.
/// </summary>
internal static class MorrowindXboxMapSprites
{
    private const string Colors = "stored colors (DXT1 cell pictures, RGB world map)";

    /// <summary>Tests the source's bytes (<see cref="MorrowindXboxMapFile.IsMapFile" />).</summary>
    internal static bool IsMapFile(byte[] bytes) => MorrowindXboxMapFile.IsMapFile(bytes);

    /// <summary>Reads the records; the pictures decode as the frames are read.</summary>
    internal static SpriteRenderPipeline.DecodedFrames Decode(byte[] bytes, string logicalName)
    {
        var frames = Frames(MorrowindXboxMapFile.Parse(bytes, logicalName));
        return new SpriteRenderPipeline.DecodedFrames(new LazyFrames(frames), Colors, ClassicSpriteGame.MorrowindXbox,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>The frames' labels, sizes and names, without decoding a picture.</summary>
    internal static IReadOnlyList<SpriteRenderPipeline.FrameInfo> Describe(byte[] bytes, string logicalName,
        out string summary)
    {
        var map = MorrowindXboxMapFile.Parse(bytes, logicalName);
        var interiors = map.Cells.Count(cell => cell.IsInterior);
        summary = string.Format(CultureInfo.InvariantCulture,
            "The world map, then the local maps of {0} exterior cells and {1} interiors as the file stores them, " +
            "in {2}.",
            map.Cells.Count - interiors, interiors, Colors);
        return Frames(map).Select(frame => new SpriteRenderPipeline.FrameInfo(frame.Label, frame.Side, frame.Side, 0, 0,
            frame.Detail)).ToList();
    }

    private static List<Frame> Frames(MorrowindXboxMapFile map)
    {
        var world = map.World;
        var frames = new List<Frame> { new("world", "World map", world.Side, world.DecodeRgba) };
        var interior = 0;
        foreach (var cell in map.Cells)
        {
            if (!cell.IsInterior)
            {
                frames.Add(new Frame(string.Create(CultureInfo.InvariantCulture, $"ext_{cell.First}_{cell.Second}"),
                    string.Create(CultureInfo.InvariantCulture, $"{cell.Name}, cell {cell.First}, {cell.Second}"),
                    MorrowindXboxMapFile.TileSide, cell.Tiles[0].DecodeRgba));
                continue;
            }

            interior++;
            for (var index = 0; index < cell.Tiles.Count; index++)
            {
                var tile = cell.Tiles[index];
                var label = string.Create(CultureInfo.InvariantCulture, $"int_{interior:D4}");
                var detail = cell.Name;
                if (cell.Tiles.Count > 1)
                {
                    label += string.Create(CultureInfo.InvariantCulture, $"_t{index + 1}");
                    var (east, north) = (index / cell.First, index % cell.First);
                    detail += string.Create(CultureInfo.InvariantCulture,
                        $", tile {index + 1} of {cell.Tiles.Count}, east {east}, north {north}");
                }

                frames.Add(new Frame(label, detail, MorrowindXboxMapFile.TileSide, tile.DecodeRgba));
            }
        }

        return frames;
    }

    private sealed record Frame(string Label, string Detail, int Side, Func<byte[]> Pixels);

    /// <summary>Decodes a frame each time it is read and keeps none.</summary>
    private sealed class LazyFrames(List<Frame> frames) : IReadOnlyList<SpriteRenderPipeline.DecodedFrame>
    {
        public int Count => frames.Count;

        public SpriteRenderPipeline.DecodedFrame this[int index]
        {
            get
            {
                var frame = frames[index];
                var texture = DecodedTexture.FromBaseLevel(frame.Pixels(), frame.Side, frame.Side,
                    generateMipChain: false);
                return new SpriteRenderPipeline.DecodedFrame(frame.Label, texture, 0, 0);
            }
        }

        public IEnumerator<SpriteRenderPipeline.DecodedFrame> GetEnumerator()
        {
            for (var index = 0; index < frames.Count; index++)
            {
                yield return this[index];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
