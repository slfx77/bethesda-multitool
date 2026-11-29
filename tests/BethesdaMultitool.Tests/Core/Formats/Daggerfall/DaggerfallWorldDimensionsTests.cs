using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     DF-DEMO-DETECT S4: an install's world size is the size its WOODS.WLD declares when that file tiles exactly
///     (<see cref="DaggerfallDeclaredWorldFixture.Woods" />), else retail's 1,000 x 500, as every install was read
///     before.
/// </summary>
public sealed class DaggerfallWorldDimensionsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-df-world-size-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     A WOODS.WLD that tiles exactly at 3 x 2 gives a 3 x 2 world: 6 pixels, overlays 4 wide, no retail world.
    ///     Near miss: a rule that ignored the header (every install retail).
    /// </summary>
    [Fact]
    public void ForDataRoot_ATilingWoods_IsItsDeclaredSize()
    {
        var path = Path.Combine(_root, "WOODS.WLD");
        File.WriteAllBytes(path, DaggerfallDeclaredWorldFixture.Woods(3, 2, static (_, _) => 1));

        var dimensions = DaggerfallWorldDimensions.ForDataRoot(_root);

        Assert.Equal(new DaggerfallWorldDimensions(3, 2), dimensions);
        Assert.Equal((6, 4), (dimensions.PixelCount, dimensions.PakWidth));
        Assert.False(dimensions.IsRetail);
        Assert.Equal("3 x 2", dimensions.ToString());
        var declared = DaggerfallWorldDimensions.ReadDeclared(path, out var reason);
        Assert.Equal<DaggerfallWorldDimensions?>(dimensions, declared);
        Assert.Null(reason);
    }

    /// <summary>
    ///     A WOODS.WLD one byte too long still declares 3 x 2 in its header, but it does not tile, so the world is
    ///     retail's and the reason names the size and the length equation. Near miss: trusting the header alone.
    /// </summary>
    [Fact]
    public void ForDataRoot_AWoodsThatDoesNotTile_IsRetail_WithItsReason()
    {
        var path = Path.Combine(_root, "WOODS.WLD");
        var file = DaggerfallDeclaredWorldFixture.Woods(3, 2, static (_, _) => 1);
        Array.Resize(ref file, file.Length + 1);
        File.WriteAllBytes(path, file);

        Assert.Equal(DaggerfallWorldDimensions.Retail, DaggerfallWorldDimensions.ForDataRoot(_root));
        Assert.Null(DaggerfallWorldDimensions.ReadDeclared(path, out var reason));
        Assert.NotNull(reason);
        Assert.Contains("3 x 2", reason, StringComparison.Ordinal);
        Assert.Contains("144 + 4wh + 0x400 + 48wh", reason, StringComparison.Ordinal);
        Assert.Equal<(uint, uint)?>((3u, 2u), DaggerfallWorldDimensions.ReadHeaderSize(path, out _));
    }

    /// <summary>
    ///     No WOODS.WLD, or one shorter than its header, is retail's world; retail is 1,000 x 500 with overlays 1,001
    ///     wide.
    /// </summary>
    [Fact]
    public void ForDataRoot_WithoutAReadableWoods_IsRetail()
    {
        Assert.Equal(DaggerfallWorldDimensions.Retail, DaggerfallWorldDimensions.ForDataRoot(_root));
        Assert.True(DaggerfallWorldDimensions.Retail.IsRetail);
        Assert.Equal((1000, 500, 1001),
            (DaggerfallWorldDimensions.Retail.Width, DaggerfallWorldDimensions.Retail.Height,
                DaggerfallWorldDimensions.Retail.PakWidth));

        var path = Path.Combine(_root, "WOODS.WLD");
        File.WriteAllBytes(path, new byte[10]);
        Assert.Equal(DaggerfallWorldDimensions.Retail, DaggerfallWorldDimensions.ForDataRoot(_root));
        Assert.Null(DaggerfallWorldDimensions.ReadDeclared(path, out var reason));
        Assert.Contains("shorter than its 144-byte header", reason, StringComparison.Ordinal);
    }
}
