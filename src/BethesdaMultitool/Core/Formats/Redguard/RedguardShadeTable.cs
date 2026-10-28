using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     A Redguard <c>3dart\SHADE.nnn</c> light table (B6, 2026-10-10, docs/formats/redguard-rg-exe-scape-shading-20261010.md):
///     64 rows of 256 palette indices, 16,384 bytes, row r giving for each palette index the index RG.EXE draws at light
///     row r. The scape rasterizer 0x36C440 remaps every texel of a span through the row its polygon selects (the row
///     pointer is patched once per span at 0x36C4C8, the remap is <c>mov cl,[eax]</c> at 0x36C533).
/// </summary>
/// <remarks>
///     <para>
///         Measured on retail (the B6 investigator and verifier, SHADE.000 through island.col): row r keeps about r / 63
///         of the palette's luma (rows 32, 48 and 62 keep 0.507, 0.752 and 0.996) and row 63 is the identity on 254 of 256
///         entries. RG.EXE never reads row 63 or beyond for a scape polygon: a polygon whose row reaches 63 is drawn by the
///         unshaded rasterizer 0x36C060 with its raw texels (<see cref="RedguardScapeShading.UnshadedRow" />), which
///         <see cref="Remap" /> follows.
///     </para>
///     <para>
///         The number is WORLD.INI's <c>world_shade</c> written as three decimal digits (0 names SHADE.000, 001 names
///         SHADE.001, 28 names SHADE.028), the files the B6 tables were measured from. RG.EXE's image holds the names
///         <c>shade.000</c> and <c>HAZE.000</c> beside a <c>%03d</c> format (0x383234, 0x3EE380..0x3EE389), so the number
///         replaces the extension; the formatting code itself was not traced (inferred from the strings).
///     </para>
///     <para>
///         One reader serves both 64 x 256 tables: <c>3dart\HAZE.nnn</c> (<see cref="HazeFileName" />, WORLD.INI's
///         <c>world_haze</c>) has the same layout, and RG.EXE's sky reads it directly, row 63 at the band's top and row 0,
///         the fog color, at its foot (0xADE6F formats <c>HAZE.%03d</c> at 0xADEA4 and reads the whole file below the row
///         pointer it keeps at the table + 0x3F00, read 2026-10-15). The sky takes <see cref="Row" /> for every row 0 to 63
///         and never <see cref="Remap" />, whose row-63 rule is the scape rasterizer's alone.
///     </para>
/// </remarks>
internal sealed class RedguardShadeTable
{
    /// <summary>Rows in a table.</summary>
    public const int RowCount = 64;

    /// <summary>Palette indices in a row.</summary>
    public const int RowLength = 256;

    /// <summary>The exact length of every table.</summary>
    public const int FileLength = RowCount * RowLength;

    private readonly byte[] _bytes;

    private RedguardShadeTable(string name, byte[] bytes)
    {
        Name = name;
        _bytes = bytes;
    }

    /// <summary>The file name the table was read from.</summary>
    public string Name { get; }

    /// <summary>
    ///     The table's 16,384 bytes as stored, row 0 first: what a palette light program's IndexRemap table holds (the
    ///     world view's SHADE row table and HAZE post, <c>RedguardScenePaletteLight</c>).
    /// </summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>The file name of SHADE table <paramref name="number" />: <c>SHADE.</c> and three decimal digits.</summary>
    /// <param name="number">The table's number, 0 to 999.</param>
    /// <returns>The file name, for example <c>SHADE.028</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is outside 0 to 999.</exception>
    public static string FileName(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, RedguardScapeLight.MaximumShadeNumber);
        return "SHADE." + number.ToString("D3", CultureInfo.InvariantCulture);
    }

    /// <summary>The file name of HAZE table <paramref name="number" />: <c>HAZE.</c> and three decimal digits.</summary>
    /// <param name="number">The table's number, 0 to 999 (WORLD.INI writes both <c>28</c> and <c>001</c>).</param>
    /// <returns>The file name, for example <c>HAZE.001</c> or <c>HAZE.028</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is outside 0 to 999.</exception>
    public static string HazeFileName(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, RedguardSkySettings.MaximumHazeNumber);
        return "HAZE." + number.ToString("D3", CultureInfo.InvariantCulture);
    }

    /// <summary>Parses a table, which must be exactly <see cref="FileLength" /> bytes.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <returns>The table, owning a copy of the bytes.</returns>
    /// <exception cref="InvalidDataException">The file is not 16,384 bytes.</exception>
    public static RedguardShadeTable Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (bytes.Length != FileLength)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name} holds {bytes.Length} bytes; a SHADE or HAZE table is {RowCount} rows of {RowLength} palette indices ({FileLength} bytes)."));
        }

        return new RedguardShadeTable(name, bytes.ToArray());
    }

    /// <summary>Row <paramref name="row" />: the index drawn for each palette index at that light row.</summary>
    /// <param name="row">The row, 0 to 63.</param>
    /// <returns>The row's 256 bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0 to 63.</exception>
    public ReadOnlySpan<byte> Row(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return _bytes.AsSpan(row * RowLength, RowLength);
    }

    /// <summary>
    ///     The indices a polygon at light row <paramref name="row" /> draws for the texels <paramref name="indices" />:
    ///     each remapped through the row while it is below <see cref="RedguardScapeShading.UnshadedRow" />, else the raw
    ///     texels unchanged (RG.EXE's unshaded rasterizer, never the table's row 63).
    /// </summary>
    /// <param name="indices">The texels' palette indices.</param>
    /// <param name="row">The polygon's row (nonnegative).</param>
    /// <returns>A new array of the drawn indices.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is negative.</exception>
    public byte[] Remap(ReadOnlySpan<byte> indices, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        var drawn = indices.ToArray();
        if (row >= RedguardScapeShading.UnshadedRow)
        {
            return drawn;
        }

        var map = Row(row);
        for (var k = 0; k < drawn.Length; k++)
        {
            drawn[k] = map[drawn[k]];
        }

        return drawn;
    }
}
