using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One talk-screen clip of FLC.BSA (<c>SKTALK00.FLC</c>), cut to the talker for the speaker box
///     (BS-DIALOGUE-SPRITE). GAME.EXE blits each 640 x 480 frame whole (sub_117d1, 0x4B000 bytes), the talker standing
///     full length in the left half; the owner chose to show only the talker: x 0..319, y 96..383 (320 x 288), which
///     holds every changed pixel of 18 of the 33 retail sets (of the others, 14 change also in the parchment below it
///     and SN's whole backdrop changes; CV, DS, GV and WR also have stray pixels outside it; read 4, verify 59 and
///     60). The frames are BMT's one FLIC decoder's (<see cref="FlicFile.ParseBounded" />, the format's playback,
///     which Battlespire's player draws), its loop-back block proven to restore frame 1 and dropped; a clip of another
///     size is refused, never guessed. The colors are the game's: sub_5c9fd shifts each 8-bit palette channel right 3
///     into x555 (0x5CA12..0x5CA8B), widened here by <see cref="BsiDisplayPalette.Widen5" /> as every Battlespire
///     x555 color in BMT is (the widening is ours). The blit writes every byte, so the frames are opaque:
///     premultiplied equals straight. Only the cut indices and each frame's 256 colors are kept (92,160 bytes a
///     frame).
/// </summary>
internal sealed class BattlespireTalkClip
{
    /// <summary>The talk screen's width: every retail clip's.</summary>
    public const int ScreenWidth = 640;

    /// <summary>The talk screen's height: every retail clip's.</summary>
    public const int ScreenHeight = 480;

    /// <summary>The cut's left edge on the screen.</summary>
    public const int CropX = 0;

    /// <summary>The cut's top edge on the screen (the title is drawn above it).</summary>
    public const int CropY = 96;

    /// <summary>The cut's width: the screen's left half (the replies are drawn in the right half).</summary>
    public const int CropWidth = 320;

    /// <summary>The cut's height (the parchment log starts at y 384).</summary>
    public const int CropHeight = 288;

    private static readonly FlicDecodeLimits Limits = new();

    private readonly byte[][] _colors;
    private readonly byte[][] _indices;

    private BattlespireTalkClip(string name, uint delayMilliseconds, byte[][] indices, byte[][] colors)
    {
        Name = name;
        DelayMilliseconds = delayMilliseconds;
        _indices = indices;
        _colors = colors;
    }

    /// <summary>The FLC.BSA entry name, as asked for ("SKTALK00.FLC").</summary>
    public string Name { get; }

    /// <summary>
    ///     The header's frame count N: the clip shows frames 1..N, then the loop-back block (frame 1 again).
    /// </summary>
    public int FrameCount => _indices.Length;

    /// <summary>The header's delay: how long the game shows each image, in milliseconds.</summary>
    public uint DelayMilliseconds { get; }

    /// <summary>The delay in <see cref="TimeSpan" /> ticks, so a schedule adds whole numbers only.</summary>
    public long DelayTicks => DelayMilliseconds * TimeSpan.TicksPerMillisecond;

    /// <summary>Decodes a clip and cuts its frames to the talker.</summary>
    /// <param name="bytes">The FLC file.</param>
    /// <param name="name">Its entry name.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The clip.</returns>
    /// <exception cref="InvalidDataException">The file is no FLC BMT reads, or is not 640 x 480.</exception>
    /// <exception cref="NotSupportedException">The file is outside the strict FLC profile.</exception>
    public static BattlespireTalkClip Decode(ReadOnlySpan<byte> bytes, string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        var flic = FlicFile.ParseBounded(bytes, name, Limits,
            FlicPlaybackRouting.Select(BethesdaGame.Battlespire, name), cancellationToken);
        if (flic.Width != ScreenWidth || flic.Height != ScreenHeight)
        {
            throw new InvalidDataException($"'{name}' is {flic.Width} x {flic.Height}; " +
                                           $"a Battlespire talk clip is {ScreenWidth} x {ScreenHeight}.");
        }

        var colors = new Dictionary<Palette, byte[]>(ReferenceEqualityComparer.Instance);
        var indices = new byte[flic.FrameCount][];
        var lookups = new byte[flic.FrameCount][];
        for (var frame = 0; frame < flic.FrameCount; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = flic.Frames[frame];
            var cut = new byte[CropWidth * CropHeight];
            for (var y = 0; y < CropHeight; y++)
            {
                source.Image.Indices.AsSpan((CropY + y) * ScreenWidth + CropX, CropWidth)
                    .CopyTo(cut.AsSpan(y * CropWidth));
            }

            if (!colors.TryGetValue(source.Palette, out var lookup))
            {
                lookup = DisplayColors(source.Palette);
                colors[source.Palette] = lookup;
            }

            indices[frame] = cut;
            lookups[frame] = lookup;
        }

        return new BattlespireTalkClip(name, flic.MillisecondsPerFrame, indices, lookups);
    }

    /// <summary>
    ///     The 256 colors a palette is shown in, B, G, R, A per entry: each 8-bit channel shifted right 3 (the game's
    ///     x555), widened by <see cref="BsiDisplayPalette.Widen5" />; alpha 255.
    /// </summary>
    /// <param name="palette">The frame's palette as stored (COLOR_256 components).</param>
    /// <returns>1,024 bytes.</returns>
    public static byte[] DisplayColors(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var bgra = new byte[Palette.EntryCount * 4];
        for (var entry = 0; entry < Palette.EntryCount; entry++)
        {
            var (red, green, blue, _) = palette.GetEntry(entry);
            bgra[entry * 4] = BsiDisplayPalette.Widen5(blue >> 3);
            bgra[entry * 4 + 1] = BsiDisplayPalette.Widen5(green >> 3);
            bgra[entry * 4 + 2] = BsiDisplayPalette.Widen5(red >> 3);
            bgra[entry * 4 + 3] = byte.MaxValue;
        }

        return bgra;
    }

    /// <summary>The palette index a frame holds at a point of the cut.</summary>
    /// <param name="frame">The frame, 0 for the clip's frame 1.</param>
    /// <param name="x">The column, 0..319.</param>
    /// <param name="y">The row, 0..287.</param>
    /// <returns>The index.</returns>
    public byte IndexAt(int frame, int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, CropWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, CropHeight);
        return _indices[frame][y * CropWidth + x];
    }

    /// <summary>A frame of the cut as top-down B, G, R, A bytes (320 x 288 x 4), made anew on each call.</summary>
    /// <param name="frame">The frame, 0 for the clip's frame 1.</param>
    /// <returns>368,640 bytes.</returns>
    public byte[] ToBgra(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var indices = _indices[frame];
        var colors = _colors[frame];
        var bgra = new byte[indices.Length * 4];
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            colors.AsSpan(indices[pixel] * 4, 4).CopyTo(bgra.AsSpan(pixel * 4));
        }

        return bgra;
    }
}
