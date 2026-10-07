using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Stored-terrain ownership and strict layout boundaries; these checks do not qualify terrain mesh projection.</summary>
public sealed class RedguardSceneTerrainSourceTests
{
    /// <summary>Retains the original WLD and differentiates tile texture identity from its neighboring native fields.</summary>
    [Fact]
    public void RetainsExactSourceAndStoredTileFields()
    {
        var bytes = RedguardSceneTestData.Wld();
        using var stream = new MemoryStream(bytes);
        var source = RedguardSceneTerrainSource.Read(stream, "MAP.WLD", CancellationToken.None);
        Assert.Equal(bytes, source.Bytes.ToArray());
        Assert.Equal(302, source.World.TextureSet);
        Assert.Equal(new[] { 1184, 66742, 132300, 197858 }, source.World.Tiles.Select(static tile => tile.Offset));
        Assert.Equal(3, source.World.SurfaceTextureAt(0, 0));
        Assert.Equal(19, source.World.SurfaceTextureAt(128, 0));
        Assert.Equal(35, source.World.SurfaceTextureAt(0, 128));
        Assert.Equal(51, source.World.SurfaceTextureAt(128, 128));
        Assert.True(stream.CanRead);
    }

    /// <summary>Procedural, truncated and extended inputs are not promoted to stored terrain.</summary>
    [Fact]
    public void RefusesProceduralTruncatedAndOversizedTerrain()
    {
        var valid = RedguardSceneTestData.Wld();
        var procedural = valid.ToArray();
        procedural[1184 + 9] = 0;
        using var seed = new MemoryStream(procedural);
        Assert.Throws<NotSupportedException>(() => RedguardSceneTerrainSource.Read(seed, "MAP.WLD", CancellationToken.None));
        Assert.True(seed.CanRead);
        foreach (var bytes in new[] { valid[..^1], valid.Concat(new byte[] { 0 }).ToArray() })
        {
            using var stream = new MemoryStream(bytes);
            Assert.Throws<InvalidDataException>(() => RedguardSceneTerrainSource.Read(stream, "MAP.WLD", CancellationToken.None));
            Assert.True(stream.CanRead);
        }
    }

    /// <summary>A canceled terrain read consumes nothing and leaves the input usable by its owner.</summary>
    [Fact]
    public void CanceledReadPreservesCallerOwnership()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Wld());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => RedguardSceneTerrainSource.Read(stream, "MAP.WLD", cancellation.Token));
        Assert.Equal(0, stream.Position);
        Assert.True(stream.CanRead);
    }
}
