using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestFileBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Regression for the FO3 terrain bug: exterior-cell grid coordinates must be read from XCLC
///     whether it is 8 bytes (Fallout 3: X, Y) or 12 bytes (Fallout NV: X, Y, forceHideLand). Gating
///     on a 12-byte XCLC silently dropped the grid on every FO3 exterior cell, which then filtered all
///     of its terrain out of the world viewer (and stranded persistent refs into synthetic tiles).
/// </summary>
public class CellXclcGridParsingTests
{
    [Theory]
    [InlineData(8)] // Fallout 3
    [InlineData(12)] // Fallout NV
    public void ExteriorCell_ReadsGridFromXclc_RegardlessOfTrailingFlagsField(int xclcByteCount)
    {
        var result = new EsmTestFileBuilder()
            .AddWorldspace(new WorldspaceData
            {
                FormId = 0x100,
                EditorId = "TestWorld",
                ExteriorCells =
                {
                    new CellData { FormId = 0x200, GridX = 5, GridY = -7, XclcByteCount = xclcByteCount }
                }
            })
            .BuildAndAnalyze();

        var ws = Assert.Single(result.Collection.Worldspaces);
        var cell = ws.Cells.Single(c => c.FormId == 0x200);
        Assert.Equal(5, cell.GridX);
        Assert.Equal(-7, cell.GridY);
    }

    [Theory]
    [InlineData(12, (byte)0x0D, (byte)0x0D)]
    [InlineData(8, (byte)0x0D, null)] // no byte 8: the engine's exterior data keeps 0
    public void ExteriorCell_ReadsXclcByte8AsTheLandHideFlags(int xclcByteCount, byte written, byte? expected)
    {
        // Byte 8 of XCLC hides LAND quadrant q by bit q (TESObjectCELL::GetHideLand); a Fallout 3 8-byte XCLC
        // has none.
        var result = new EsmTestFileBuilder()
            .AddWorldspace(new WorldspaceData
            {
                FormId = 0x100,
                EditorId = "TestWorld",
                ExteriorCells =
                {
                    new CellData
                    {
                        FormId = 0x200, GridX = 5, GridY = -7, XclcByteCount = xclcByteCount,
                        XclcLandFlags = written
                    }
                }
            })
            .BuildAndAnalyze();

        var ws = Assert.Single(result.Collection.Worldspaces);
        Assert.Equal(expected, ws.Cells.Single(c => c.FormId == 0x200).LandHideFlags);
    }
}