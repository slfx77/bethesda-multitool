using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One candidate face drawn for the quest page: the face action, the candidate, and its pixels as premultiplied
///     BGRA, scaled by whole pixels (<see cref="DaggerfallQuestFacePictures.Scale" />). Candidates that draw the same
///     record of the same sheet share one pixel array.
/// </summary>
/// <param name="Face">The face action.</param>
/// <param name="Candidate">The sheet record drawn.</param>
/// <param name="Width">The scaled width in pixels.</param>
/// <param name="Height">The scaled height in pixels.</param>
/// <param name="PremultipliedBgra">The pixels, ready for a bitmap.</param>
internal sealed record DaggerfallQuestFacePicture(DaggerfallQuestFace Face, DaggerfallQuestFaceCandidate Candidate,
    int Width, int Height, byte[] PremultipliedBgra);

/// <summary>
///     What the quest page's faces show: every candidate face of every face action drawn, in action and candidate
///     order, and the sheets (or the palette) any candidate could not be drawn from. Copied pixels only: no reader,
///     source or lease.
/// </summary>
/// <param name="Pictures">The drawn candidates.</param>
/// <param name="NotDrawn">The files a candidate could not be drawn from, once each, in the order met.</param>
internal sealed record DaggerfallQuestFaceGallery(IReadOnlyList<DaggerfallQuestFacePicture> Pictures,
    IReadOnlyList<string> NotDrawn)
{
    /// <summary>A quest with no face action: nothing to show.</summary>
    public static DaggerfallQuestFaceGallery Empty { get; } = new([], []);

    /// <summary>Whether there is neither a picture nor a file to name.</summary>
    public bool IsEmpty => Pictures.Count == 0 && NotDrawn.Count == 0;
}

/// <summary>
///     Draws a quest's candidate faces (<see cref="DaggerfallQuestFaces" />) from the sheets beside the quest, through
///     ARENA2's <c>ART_PAL.COL</c> with index 0 transparent, the way the Assets preview draws a CIF
///     (<see cref="DaggerfallCifRciFile" />). Reads only through the delegate it is given, so the caller decides where
///     and under which bounds; parses a sheet only after its record headers pass <see cref="Admit" />.
/// </summary>
internal static class DaggerfallQuestFacePictures
{
    /// <summary>The whole-pixel scale the page draws a face at (a retail face is 19 to 35 pixels wide).</summary>
    public const int Scale = 3;

    /// <summary>The bytes one sheet may take (a retail FACE sheet is under 10 KiB).</summary>
    public const int SheetBytes = 64 * 1024;

    /// <summary>The pixels one sheet record may declare (a retail face is at most 35 x 49).</summary>
    public const int RecordPixels = 64 * 64;

    /// <summary>The records one sheet may hold (a retail FACE sheet holds 10, KIDS00I0 4).</summary>
    public const int SheetRecords = 64;

    private const int ImgHeaderLength = 12;

    /// <summary>
    ///     Draws every candidate of every face. <paramref name="read" /> returns a file of the quest's folder by name
    ///     within a byte bound, or null when the source gives no readable copy; a sheet it does not give, or that does
    ///     not read as a plain CIF within the bounds, leaves its candidates undrawn and is named in
    ///     <see cref="DaggerfallQuestFaceGallery.NotDrawn" />, and without a readable palette nothing is drawn and the
    ///     palette is named.
    /// </summary>
    /// <param name="faces">The quest's face actions.</param>
    /// <param name="read">Reads a file of the quest's folder: its name and the most bytes it may take.</param>
    /// <param name="token">Stops the drawing between sheets and records.</param>
    /// <returns>The gallery; <see cref="DaggerfallQuestFaceGallery.Empty" /> without a face action.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static DaggerfallQuestFaceGallery Draw(IReadOnlyList<DaggerfallQuestFace> faces,
        Func<string, int, byte[]?> read, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(faces);
        ArgumentNullException.ThrowIfNull(read);
        if (faces.Count == 0)
        {
            return DaggerfallQuestFaceGallery.Empty;
        }

        token.ThrowIfCancellationRequested();
        if (LoadPalette(read(DaggerfallCifRciFile.PaletteName, Palette.ColFileLength)) is not { } palette)
        {
            return new DaggerfallQuestFaceGallery([], [DaggerfallCifRciFile.PaletteName]);
        }

        var sheets = new Dictionary<string, DaggerfallCifRciFile?>(StringComparer.OrdinalIgnoreCase);
        var drawn = new Dictionary<(string Sheet, int Record), (int Width, int Height, byte[] Pixels)>();
        var pictures = new List<DaggerfallQuestFacePicture>();
        var notDrawn = new List<string>();
        foreach (var face in faces)
        {
            foreach (var candidate in face.Candidates)
            {
                token.ThrowIfCancellationRequested();
                if (!sheets.TryGetValue(candidate.Sheet, out var sheet))
                {
                    sheet = Parse(candidate.Sheet, read(candidate.Sheet, SheetBytes));
                    sheets.Add(candidate.Sheet, sheet);
                }

                if (sheet is null || candidate.Record >= sheet.Records.Count ||
                    sheet.Records[candidate.Record].Frames.Count == 0)
                {
                    if (!notDrawn.Contains(candidate.Sheet, StringComparer.OrdinalIgnoreCase))
                    {
                        notDrawn.Add(candidate.Sheet);
                    }

                    continue;
                }

                var key = (candidate.Sheet, candidate.Record);
                if (!drawn.TryGetValue(key, out var image))
                {
                    image = DrawFrame(sheet.Records[candidate.Record].Frames[0], palette);
                    drawn.Add(key, image);
                }

                pictures.Add(new DaggerfallQuestFacePicture(face, candidate, image.Width, image.Height, image.Pixels));
            }
        }

        return new DaggerfallQuestFaceGallery(pictures, notDrawn);
    }

    /// <summary>
    ///     Whether a sheet's bytes are a plain CIF the page may parse: IMG record headers walked to the end of the file
    ///     (12 bytes: x, y, width, height, compression, data length), each record's data inside the file, its width and
    ///     height not negative and at most <see cref="RecordPixels" /> pixels, and at most <see cref="SheetRecords" />
    ///     records.
    /// </summary>
    /// <param name="bytes">The sheet's bytes.</param>
    /// <returns>Whether the bytes pass.</returns>
    public static bool Admit(ReadOnlySpan<byte> bytes)
    {
        var position = 0;
        var records = 0;
        while (position < bytes.Length)
        {
            if (bytes.Length - position < ImgHeaderLength || ++records > SheetRecords)
            {
                return false;
            }

            var header = bytes[position..];
            var width = BinaryPrimitives.ReadInt16LittleEndian(header[4..]);
            var height = BinaryPrimitives.ReadInt16LittleEndian(header[6..]);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
            if (width < 0 || height < 0 || width * height > RecordPixels ||
                length > bytes.Length - position - ImgHeaderLength)
            {
                return false;
            }

            position += ImgHeaderLength + length;
        }

        return records > 0;
    }

    /// <summary>
    ///     Nearest-neighbor whole-pixel scaling of RGBA: each source pixel becomes a <paramref name="scale" /> by
    ///     <paramref name="scale" /> block, so a face keeps its hard pixel edges.
    /// </summary>
    /// <param name="rgba">The pixels, four bytes each, row by row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="scale">The whole-pixel scale, 1 or more.</param>
    /// <returns>The scaled pixels.</returns>
    /// <exception cref="ArgumentException">The pixels do not match the size.</exception>
    public static byte[] ScaleUp(byte[] rgba, int width, int height, int scale)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        if (rgba.Length != checked(width * height * 4))
        {
            throw new ArgumentException("The pixels do not match the size.", nameof(rgba));
        }

        var scaledWidth = width * scale;
        var result = new byte[checked(rgba.Length * scale * scale)];
        for (var y = 0; y < height * scale; y++)
        {
            var source = y / scale * width;
            for (var x = 0; x < scaledWidth; x++)
            {
                Buffer.BlockCopy(rgba, (source + x / scale) * 4, result, (y * scaledWidth + x) * 4, 4);
            }
        }

        return result;
    }

    private static Palette? LoadPalette(byte[]? bytes)
    {
        if (bytes is null)
        {
            return null;
        }

        try
        {
            return Palette.LoadDaggerfallCol(bytes).WithTransparentIndex(0);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static DaggerfallCifRciFile? Parse(string name, byte[]? bytes)
    {
        if (bytes is null || !Admit(bytes))
        {
            return null;
        }

        try
        {
            return DaggerfallCifRciFile.Parse(bytes, name);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or NotSupportedException
                                          or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static (int Width, int Height, byte[] Pixels) DrawFrame(IndexedBitmap frame, Palette palette)
    {
        var texture = frame.ToDecodedTexture(palette);
        var scaled = ScaleUp(texture.Pixels, texture.Width, texture.Height, Scale);
        return (texture.Width * Scale, texture.Height * Scale, PremultipliedBgra.FromRgba(scaled));
    }
}
