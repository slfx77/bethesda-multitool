using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The engine floor 0x1001BD50 (read and emulated 2026-10-27; <see cref="ShadowkeyFloorQuery" />): under cell flag
///     0x04 an integer bilinear over the .zcp floor corners with every product arithmetic-shifted right 8, else the flat
///     reference at prototype +2. The cases are re-height's emulation of the shipped move routine
///     (TestOutput/shadowkey-entity-composite-20261027/re-height/scripts/emu_move.py and out/emu_move.out.txt: floor 1000,
///     the sloped corners 1200, 1300, 1100, 1000 and the non-planar 1200, 1000, 1100, 1000), each with the rival the
///     emulation rejected.
/// </summary>
public class ShadowkeyFloorQueryTests
{
    private static ShadowkeyCellPrototype Prototype(short reference, params short[] corners)
    {
        var record = new ShadowkeyTestBuilder.Prototype(corners, [2024, 2024, 2024, 2024]).Build();
        // The builder writes corner 0 as the reference floor; set the flat reference the emulation used.
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(2), reference);
        var table = new byte[4 + record.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table, 1);
        record.CopyTo(table, 4);
        return ShadowkeyCellPrototypes.Parse(table, "test.zcp").Records[0];
    }

    private static ShadowkeyMapCell Cell(byte flags)
    {
        return new ShadowkeyMapCell(flags, 0, 0, 0);
    }

    [Theory]
    [InlineData(0x00, 0x00, 1000)]
    [InlineData(0x80, 0x80, 1150)]
    [InlineData(0xC0, 0x40, 1125)]
    public void ASlopedCell_UnderFlag4_IsTheIntegerBilinear(int fx, int fy, int expected)
    {
        var prototype = Prototype(1000, 1200, 1300, 1100, 1000);

        Assert.Equal(expected, ShadowkeyFloorQuery.Floor(Cell(ShadowkeyMapCell.FloorFromBelowFlag), prototype, 0x100 + fx,
            0x100 + fy));
        // Without the flag the floor is the flat reference whatever the corners (the emulation's S' rows).
        Assert.Equal(1000, ShadowkeyFloorQuery.Floor(Cell(0), prototype, 0x100 + fx, 0x100 + fy));
    }

    /// <summary>
    ///     The non-planar cell at (0x40, 0xC0) is 1118 (the emulated 1246 less the clamp's 128). Near misses: the drawer's
    ///     triangle plane 1175, the highest corner 1200 and the float bilinear rounded 1119.
    /// </summary>
    [Fact]
    public void ANonPlanarCell_IsTheArithmeticShiftBilinear_NotItsRivals()
    {
        var prototype = Prototype(1000, 1200, 1000, 1100, 1000);

        var floor = ShadowkeyFloorQuery.Floor(Cell(ShadowkeyMapCell.FloorFromBelowFlag), prototype, 0x140, 0x1C0);

        Assert.Equal(1118, floor);
        Assert.NotEqual(1175, floor);
        Assert.NotEqual(1200, floor);
        const double u = 0x40 / 256.0;
        const double v = 0xC0 / 256.0;
        var rounded = (int)Math.Round((1 - v) * ((1 - u) * 1000 + u * 1100) + v * ((1 - u) * 1200 + u * 1000));
        Assert.Equal(1119, rounded);
        Assert.NotEqual(rounded, floor);
    }

    /// <summary>
    ///     The products shift arithmetically (rounding toward minus infinity): a falling edge of -100 at fx 0x41 gives
    ///     -6,500 &gt;&gt; 8 = -26, where a truncating division gives -25.
    /// </summary>
    [Fact]
    public void TheShift_IsArithmetic_NotATruncatingDivision()
    {
        var prototype = Prototype(0, 100, 0, 0, 0);

        var floor = ShadowkeyFloorQuery.Floor(Cell(ShadowkeyMapCell.FloorFromBelowFlag), prototype, 0x41, 0xFF);

        // a = 100 + (-6500 >> 8) = 74; b = 0; h = 0 + (74 * 255 >> 8) = 73.
        Assert.Equal(73, floor);
        var truncated = 0 + (100 + -6500 / 256) * 255 / 256;
        Assert.NotEqual(truncated, floor);
    }
}
