using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One time step of a SKYnn.DAT sky set as FALL.EXE's sky loader reads it (sub_35476;
///     <see cref="DaggerfallSkyFile.ReadFrame" />): the step's palette record, its haze table and its two 512 x 220 images,
///     A (frame step), which the drawer shows in the three quarters of the panorama away from the sun, and B (frame step +
///     32), which it shows in the sun's quarter (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md).
/// </summary>
/// <param name="Name">The set's file name (for example <c>SKY16.DAT</c>).</param>
/// <param name="Step">The time step, 0 to 31.</param>
/// <param name="Palette">
///     The step's palette record as stored (full-range 8-bit); FALL.EXE sends only its entries 1 to 31 to the DAC, each
///     byte shifted right 2.
/// </param>
/// <param name="HazeTable">The step's haze table: 64 rows of 256 indices, a fog ramp (row 0 full haze).</param>
/// <param name="ImageA">Image A, 512 x 220 indices, row major from the top row.</param>
/// <param name="ImageB">Image B, 512 x 220 indices, row major from the top row.</param>
internal sealed record DaggerfallSkyFrame(
    string Name,
    int Step,
    Palette Palette,
    ReadOnlyMemory<byte> HazeTable,
    ReadOnlyMemory<byte> ImageA,
    ReadOnlyMemory<byte> ImageB)
{
    /// <summary>The image row of the fill below the band: 213.</summary>
    public const int FillRow = 213;

    /// <summary>The image column of the fill below the band: 2 (offset 0x1AA02 with <see cref="FillRow" />).</summary>
    public const int FillColumn = 2;

    /// <summary>
    ///     The index FALL.EXE fills below the band: image A's byte at row 213, column 2 (0x3593E..0x35988), one of 5, 6, 7
    ///     and 12 in retail.
    /// </summary>
    public byte FillIndex => ImageA.Span[FillRow * DaggerfallSkyFile.FrameWidth + FillColumn];

    /// <summary>
    ///     The index of a steep view (an anchor of -75 or less): the haze table's byte 0 (0x34BCB..0x34C49), the full-haze
    ///     value of index 0.
    /// </summary>
    public byte SteepIndex => HazeTable.Span[0];
}
