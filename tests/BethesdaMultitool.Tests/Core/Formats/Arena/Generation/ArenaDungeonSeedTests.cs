using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The dungeon seed and .MIF name of 1194:3B0C.</summary>
public sealed class ArenaDungeonSeedTests
{
    [Fact]
    public void Seed_IsTheInvertedRotationOfTheCoordinates()
    {
        // (y << 16) | x = 1; rol 5 = 0x20; not = 0xFFFFFFDF.
        Assert.Equal(0xFFFFFFDFu, ArenaDungeonSeed.Seed(1, 0, 0));
        Assert.Equal(0xF9BFF31Fu, ArenaDungeonSeed.Seed(100, 50, 3));
    }

    [Fact]
    public void Seed_AddsTheProvinceToTheLowByteWithoutCarry()
    {
        // 0xFF + 1 wraps to 0x00 in AL and the carry is lost: eax = 0, rol = 0, not = 0xFFFFFFFF.
        // A full 32-bit add would give 0x100, rol 5 = 0x2000, not = 0xFFFFDFFF.
        Assert.Equal(0xFFFFFFFFu, ArenaDungeonSeed.Seed(0xFF, 0, 1));
    }

    [Fact]
    public void MifName_KeepsTheFirstEightDigitsAndTheStoredExtension()
    {
        Assert.Equal("41901063.mif", ArenaDungeonSeed.MifName(0xF9BFF31F, ".mif"));
        Assert.Equal("12345.dun", ArenaDungeonSeed.MifName(12345, ".dun"));
    }
}
