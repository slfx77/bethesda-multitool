using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>The symbol hash h = (h &lt;&lt; 1) + byte, 32-bit, to the NUL; every expected value is worked by hand.</summary>
public class DaggerfallQbnSymbolHashTests
{
    [Fact]
    public void Compute_ShiftsAndAdds_ByHand()
    {
        // "ab": 97, then 97 * 2 + 98 = 292. "zap": 122; 244 + 97 = 341; 682 + 112 = 794 = 0x31A.
        Assert.Equal(292u, DaggerfallQbnSymbolHash.Compute("ab"));
        Assert.Equal(0x31Au, DaggerfallQbnSymbolHash.Compute("zap"));
        Assert.Equal(0u, DaggerfallQbnSymbolHash.Compute(string.Empty));
        Assert.Equal(0x20u, DaggerfallQbnSymbolHash.Compute(" "));
        Assert.Equal(0x7Eu, DaggerfallQbnSymbolHash.Compute("~"));

        // The near misses the RE refuted: h * 31 + c gives 97 * 31 + 98 = 3,105, a byte sum 195, (h << 1) ^ c 160.
        Assert.NotEqual(3105u, DaggerfallQbnSymbolHash.Compute("ab"));
        Assert.NotEqual(195u, DaggerfallQbnSymbolHash.Compute("ab"));
        Assert.NotEqual(160u, DaggerfallQbnSymbolHash.Compute("ab"));
    }

    [Fact]
    public void Compute_StopsAtTheNul_AndWrapsAt32Bits()
    {
        Assert.Equal(292u, DaggerfallQbnSymbolHash.Compute([(byte)'a', (byte)'b', 0, (byte)'z']));

        // Thirty-three 0x01 bytes sum 2^0 + ... + 2^32 = 2^33 - 1, which is 0xFFFFFFFF in 32 bits.
        Assert.Equal(0xFFFFFFFFu, DaggerfallQbnSymbolHash.Compute(Enumerable.Repeat((byte)1, 33).ToArray()));

        // Bytes are unsigned: 0xE9 adds 233, not -23.
        Assert.Equal(233u, DaggerfallQbnSymbolHash.Compute([0xE9]));
        Assert.Equal(233u, DaggerfallQbnSymbolHash.Compute("é"));
    }
}
