using System.Buffers.Binary;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The palette ACD.EXE's automap screen draws with: AUTOMAP.IMG's own embedded palette, which the screen fades in when
///     it opens (0000:2CFE loads <c>automap.img</c>, DGROUP:6646, then fades to black and to the palette at the image + 12 +
///     the header's data length, 0000:2D9D..2DB4). Every color <see cref="ArenaAutomapColors" /> returns indexes it.
/// </summary>
/// <remarks>
///     <para>
///         ⛔ Never PAL.COL, the game-world palette: it differs at every index the automap draws (0x94, the lava band and the
///         wilderness doors, is red (63, 0, 0) here and (78, 61, 48) through PAL.COL; the verifier's control P).
///     </para>
///     <para>
///         The file is read as the game opens it, loose first and then GLOBAL.BSA (<see cref="ArenaLevelLibrary.ReadFile" />);
///         the Steam install holds it only in GLOBAL.BSA (64,780 bytes: a 320 x 200 uncompressed image, flags 0x0100, then
///         the palette). The 768 bytes are 6-bit VGA values, promoted as every BMT palette is,
///         <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c> (<see cref="Palette.FromVga6Bit" />); a component above 63 is refused, as no
///         6-bit palette holds one. Index <see cref="ParchmentIndex" /> is the parchment the map window sits on.
///     </para>
/// </remarks>
internal sealed class ArenaAutomapPalette
{
    /// <summary>The automap screen's image.</summary>
    public const string FileName = "AUTOMAP.IMG";

    /// <summary>The parchment under the map window (13,318 of its 22,680 pixels).</summary>
    public const byte ParchmentIndex = 5;

    private const int HeaderSize = 12;
    private const int DataLengthOffset = 10;
    private const byte MaximumComponent = 0x3F;

    private readonly byte[] _vga;

    private ArenaAutomapPalette(byte[] vga, bool fromArchive)
    {
        _vga = vga;
        Palette = Palette.FromVga6Bit(vga);
        FromArchive = fromArchive;
    }

    /// <summary>The palette, promoted to 8 bits, every entry opaque.</summary>
    public Palette Palette { get; }

    /// <summary>The 768 stored 6-bit components.</summary>
    public ReadOnlySpan<byte> Vga6Bit => _vga;

    /// <summary>Whether the image was read from GLOBAL.BSA (else loose).</summary>
    public bool FromArchive { get; }

    /// <summary>Reads the palette out of an AUTOMAP.IMG (see the type remarks).</summary>
    /// <param name="file">The image file.</param>
    /// <param name="fromArchive">Whether it was read from GLOBAL.BSA.</param>
    /// <returns>The palette.</returns>
    /// <exception cref="InvalidDataException">
    ///     The file is shorter than its header, its palette runs past its end, or a component exceeds 63.
    /// </exception>
    public static ArenaAutomapPalette FromImage(ReadOnlySpan<byte> file, bool fromArchive = false)
    {
        if (file.Length < HeaderSize)
        {
            throw new InvalidDataException(
                $"{FileName} is {file.Length} bytes, shorter than its {HeaderSize}-byte header.");
        }

        var offset = HeaderSize + BinaryPrimitives.ReadUInt16LittleEndian(file[DataLengthOffset..]);
        if (offset + Palette.RgbByteCount > file.Length)
        {
            throw new InvalidDataException(
                $"{FileName}'s palette at offset {offset} runs past its end ({file.Length} bytes).");
        }

        var vga = file.Slice(offset, Palette.RgbByteCount).ToArray();
        var index = Array.FindIndex(vga, static component => component > MaximumComponent);
        if (index >= 0)
        {
            throw new InvalidDataException(
                $"{FileName}'s palette holds {vga[index]} at component {index}: not a 6-bit VGA palette.");
        }

        return new ArenaAutomapPalette(vga, fromArchive);
    }

    /// <summary>
    ///     Reads the palette from an install, loose first and then GLOBAL.BSA, or says why it cannot: the file is absent, or
    ///     it does not read (an I/O error, access denied, or not a 6-bit palette). Each is a reason, never an exception, as
    ///     <c>ArenaRandomDungeonChunks.TryRead</c> treats RANDOM1.MIF, so an unreadable AUTOMAP.IMG costs the automap layer
    ///     and nothing else.
    /// </summary>
    /// <param name="library">The install's library.</param>
    /// <param name="reason">Why there is no palette, or null.</param>
    /// <returns>The palette, or null.</returns>
    public static ArenaAutomapPalette? TryRead(ArenaLevelLibrary library, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(library);
        try
        {
            if (library.ReadFile(FileName, out var fromArchive) is not { } bytes)
            {
                reason = "the install holds no " + FileName + ", loose or in " + ArenaLevelLibrary.GlobalArchiveName;
                return null;
            }

            reason = null;
            return FromImage(bytes, fromArchive);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            reason = FileName + " does not read: " + error.Message;
            return null;
        }
    }

    /// <summary>The 8-bit color of a palette index.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The color.</returns>
    public (byte R, byte G, byte B) ColorOf(byte index)
    {
        var (red, green, blue, _) = Palette.GetEntry(index);
        return (red, green, blue);
    }
}
