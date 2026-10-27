// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/SkyFile.cs. License
//   texts are collected centrally in THIRD_PARTY_LICENSES.

using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A Daggerfall <c>SKYnn.DAT</c> sky set (32 of them, SKY00-SKY31, one per climate group, weather and day variant).
///     Entirely fixed-layout with no header: 32 palettes of 776 bytes each from offset 0 (the same COL layout as
///     ART_PAL.COL, full-range 8-bit), then 32 haze tables of 16,384 bytes from offset 24,832
///     (<see cref="HazeTableOffset" />), then 64 raw 512x220 indexed frames from offset 549,120: frames 0-31 are image A
///     and frames 32-63 image B (<see cref="SecondImageOffset" />). FALL.EXE's loader reads one time step f (0 to 31) of a
///     set at a time, four regions of it (<see cref="ReadFrame" />): palette f, haze table f, image A's frame f and image
///     B's frame f.
///     <para>
///         ⛔ Corrections (FALL.EXE 1.07 read and emulated by an investigator and a binding verifier, 2026-10-26;
///         docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md). The 524,288 bytes after the palettes are not
///         padding: they are 32 haze tables, a 64 x 256 fog ramp each, which the loader reads for time step f into the
///         haze buffer [0x195CF4] (byte 0 of the table is the steep view's fill). "West half" and "east half" for frames
///         0-31 and 32-63 is Daggerfall Unity's naming: FALL.EXE draws image B in the sun's quarter of its panorama and
///         image A in the other three. And frame <c>f</c> is not lit by palette <c>f</c> as a whole: FALL.EXE takes only
///         entries 1 to 31 of palette f, each byte shifted right 2 into its 6-bit DAC, takes entry 255 from a time
///         table and shows every other index through PAL.RAW. <see cref="Parse" />, <see cref="GetFrame" /> and
///         <see cref="PaletteFor" /> keep the whole-file reading the sprite route draws (through each frame's whole
///         palette) unchanged.
///     </para>
///     <para>
///         Every retail set is exactly 7,758,080 bytes (verified across all 32, 2026-09-02).
///         <c>SKYPAL.DAT</c> beside them is a 1,536-byte pair of raw palettes, not a sky set,
///         and is not this format.
///     </para>
/// </summary>
internal sealed class DaggerfallSkyFile
{
    /// <summary>Frame width in pixels.</summary>
    public const int FrameWidth = 512;

    /// <summary>Frame height in pixels.</summary>
    public const int FrameHeight = 220;

    /// <summary>Palettes in a set, one per time-of-day step.</summary>
    public const int PaletteCount = 32;

    /// <summary>Frames per image: one per time step (image A is frames 0-31, image B frames 32-63).</summary>
    public const int FramesPerHalf = 32;

    /// <summary>Total frames: image A's 32 then image B's 32.</summary>
    public const int FrameCount = FramesPerHalf * 2;

    /// <summary>Byte offset of the first haze table (0x6100), after the 32 palette records.</summary>
    public const int HazeTableOffset = 24_832;

    /// <summary>Byte length of one haze table: 64 rows of 256 indices.</summary>
    public const int HazeTableLength = 16_384;

    /// <summary>Byte offset of the first frame (image A's frame 0, 0x86100).</summary>
    public const int ImageDataOffset = 549_120;

    /// <summary>Byte offset of image B's frame 0 (frame 32, 0x3F6100).</summary>
    public const int SecondImageOffset = 4_153_600;

    /// <summary>Exact byte length of a sky set.</summary>
    public const int FileLength = ImageDataOffset + FrameCount * FrameWidth * FrameHeight;

    /// <summary>Byte length of one frame: 512 x 220 indices.</summary>
    public const int FrameLength = FrameWidth * FrameHeight;

    private DaggerfallSkyFile(string name, IReadOnlyList<Palette> palettes, IReadOnlyList<IndexedBitmap> frames)
    {
        Name = name;
        Palettes = palettes;
        Frames = frames;
    }

    /// <summary>Logical file name (e.g. <c>SKY04.DAT</c>).</summary>
    public string Name { get; }

    /// <summary>The 32 time-of-day palettes.</summary>
    public IReadOnlyList<Palette> Palettes { get; }

    /// <summary>All 64 frames: 0-31 image A ("west" in Daggerfall Unity's naming), 32-63 image B ("east").</summary>
    public IReadOnlyList<IndexedBitmap> Frames { get; }

    /// <summary>
    ///     The palette record of a frame's time step (record f for frames f and f + 32), whole, as the sprite route draws
    ///     it; FALL.EXE takes only its entries 1 to 31, each byte shifted right 2 (see the type summary).
    /// </summary>
    public Palette PaletteFor(int frameIndex)
    {
        if ((uint)frameIndex >= FrameCount)
        {
            throw new ArgumentOutOfRangeException(nameof(frameIndex), frameIndex,
                $"A sky set has {FrameCount} frames.");
        }

        return Palettes[frameIndex % FramesPerHalf];
    }

    /// <summary>
    ///     One frame of one image: <paramref name="half" /> 0 = image A (frames 0-31, "west" in Daggerfall Unity's naming),
    ///     1 = image B (frames 32-63, "east"); FALL.EXE draws B in the sun's quarter and A in the other three.
    /// </summary>
    public IndexedBitmap GetFrame(int half, int step)
    {
        if ((uint)half >= 2 || (uint)step >= FramesPerHalf)
        {
            throw new ArgumentOutOfRangeException(nameof(step),
                $"Half {half}, step {step} is outside 2x{FramesPerHalf}.");
        }

        return Frames[half * FramesPerHalf + step];
    }

    /// <summary>Whether a name follows the SKYnn.DAT convention (two digits — SKYPAL.DAT is not a set).</summary>
    public static bool IsSkyFileName(string fileName)
    {
        return fileName.Length == 9
               && fileName.StartsWith("SKY", StringComparison.OrdinalIgnoreCase)
               && char.IsAsciiDigit(fileName[3])
               && char.IsAsciiDigit(fileName[4])
               && fileName.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses a sky set.</summary>
    public static DaggerfallSkyFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length != FileLength)
        {
            throw new InvalidDataException(LengthMessage(name, bytes.Length));
        }

        var palettes = new List<Palette>(PaletteCount);
        for (var i = 0; i < PaletteCount; i++)
        {
            palettes.Add(Palette.LoadArenaCol(bytes.Slice(i * Palette.ColFileLength, Palette.ColFileLength)));
        }

        var frames = new List<IndexedBitmap>(FrameCount);
        for (var i = 0; i < FrameCount; i++)
        {
            var pixels = bytes.Slice(ImageDataOffset + i * FrameLength, FrameLength).ToArray();
            frames.Add(new IndexedBitmap(FrameWidth, FrameHeight, pixels));
        }

        return new DaggerfallSkyFile(name, palettes, frames);
    }

    /// <summary>
    ///     Reads the four regions FALL.EXE's sky loader reads for one time step (sub_35476, 0x355F3..0x356D8; its seeks
    ///     0xB + 0x308 f, 0x6100 + 0x4000 f, 0x86100 + 0x1B800 f and 0x3F6100 + 0x1B800 f, emulated on 2,880 of 2,880
    ///     minutes): palette record f, haze table f, image A's frame f and image B's frame f. About 242 KB, where
    ///     <see cref="Parse" /> reads all 7.7 MB.
    /// </summary>
    /// <param name="stream">The set: readable, seekable and exactly <see cref="FileLength" /> bytes long.</param>
    /// <param name="step">The time step, 0 to 31.</param>
    /// <param name="name">The set's file name, for messages and the frame.</param>
    /// <returns>The step's frame.</returns>
    /// <exception cref="ArgumentException">The stream cannot read or seek.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The step is outside 0 to 31.</exception>
    /// <exception cref="InvalidDataException">
    ///     The stream is not <see cref="FileLength" /> bytes long, or the step's palette record is not a COL record.
    /// </exception>
    /// <exception cref="IOException">The stream fails or ends early.</exception>
    public static DaggerfallSkyFrame ReadFrame(Stream stream, int step, string name)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(step);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(step, PaletteCount);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("A sky set is read from a readable, seekable stream.", nameof(stream));
        }

        if (stream.Length != FileLength)
        {
            throw new InvalidDataException(LengthMessage(name, stream.Length));
        }

        var palette = Palette.LoadDaggerfallCol(Read(stream, (long)step * Palette.ColFileLength, Palette.ColFileLength));
        var hazeTable = Read(stream, HazeTableOffset + (long)step * HazeTableLength, HazeTableLength);
        var imageA = Read(stream, ImageDataOffset + (long)step * FrameLength, FrameLength);
        var imageB = Read(stream, SecondImageOffset + (long)step * FrameLength, FrameLength);
        return new DaggerfallSkyFrame(name, step, palette, hazeTable, imageA, imageB);
    }

    /// <summary>The refusal of a set whose length is not <see cref="FileLength" />.</summary>
    private static string LengthMessage(string name, long length)
    {
        return $"'{name}' must be exactly {FileLength} bytes ({PaletteCount} palettes + {PaletteCount} haze tables + " +
               $"{FrameCount} frames of {FrameWidth}x{FrameHeight}); got {length}.";
    }

    /// <summary>Reads exactly <paramref name="length" /> bytes at an offset.</summary>
    private static byte[] Read(Stream stream, long offset, int length)
    {
        var buffer = new byte[length];
        stream.Seek(offset, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        return buffer;
    }
}
