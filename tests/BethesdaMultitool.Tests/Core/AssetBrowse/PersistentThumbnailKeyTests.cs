using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the shared persistent thumbnail identity. The DDS digest is computed independently of this code (an
///     out-of-repo script hashing the documented field layout: length-prefixed UTF-8 fields, then cell size,
///     scale, listed size, payload length and the payload's SHA-256), so moving the encoder out of
///     <see cref="DdsThumbnailProducer" /> provably kept every thumbnail users have already stored.
/// </summary>
public sealed class PersistentThumbnailKeyTests
{
    private static readonly byte[] Payload = [1, 2, 3, 4, 5];

    private static string SourcePath => OperatingSystem.IsWindows() ? @"C:\fixture\source" : "/fixture/source";

    private static GameFileReadResult Read(byte[]? payload = null) =>
        new(new GameFileEntry(@"textures\a.dds", 5, SourcePath), payload ?? Payload);

    /// <summary>The DDS recipe's identity is byte-for-byte the encoding the DDS producer has always stored under.</summary>
    [Fact]
    public void DdsIdentityKeepsItsStoredDigest()
    {
        var key = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);

        Assert.NotNull(key);
        Assert.Equal(OperatingSystem.IsWindows()
                ? "17c29861015f450bcd25e7e8fbc8ff1113294622a96c6c5b937d638a48bc0268"
                : "36b823050960ea553885011433cc5104128151eaa4a850fe31be0a85517fa641",
            key.Digest);
    }

    /// <summary>Equal inputs agree; a different recipe, payload, cell size or scale each change the identity.</summary>
    [Fact]
    public void EveryIdentityInputDiscriminates()
    {
        var dds = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        var again = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, @"textures\a.dds", Read(), 96, 1.25);
        var poster = PersistentThumbnailKey.TryCreate(VideoPosterProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        var bytes = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read([1, 2, 3, 4, 6]), 96, 1.25);
        var cell = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 64, 1.25);
        var scale = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.5);

        Assert.NotNull(dds);
        Assert.Equal(dds, again);
        Assert.Equal(4, new[] { poster, bytes, cell, scale }.Distinct().Count());
        Assert.DoesNotContain(dds, new[] { poster, bytes, cell, scale });
    }

    /// <summary>A source root that is not fully qualified cannot be a stable identity, so nothing is persisted.</summary>
    [Fact]
    public void RelativeSourceRootIsNotPersisted()
    {
        Assert.Null(PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, "relative", "textures/a.dds", Read(), 96, 1.25));
    }

    /// <summary>A caller ceiling is inclusive and does not alter the existing serialized identity.</summary>
    [Fact]
    public void CallerCeilingIsInclusiveAndDoesNotChangeIdentity()
    {
        var original = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        var atLimit = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25, 5);
        var overLimit = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25, 4);

        Assert.NotNull(original);
        Assert.Equal(original, atLimit);
        Assert.Null(overLimit);
        Assert.Equal(67_108_864, PersistentThumbnailKey.MaximumSourceBytes);
        Assert.Equal(268_435_456, VideoPosterProducer.MaximumSourceBytes);
    }

    /// <summary>Invalid caller limits are rejected before hashing rather than silently disabling persistence.</summary>
    /// <param name="limit">A nonpositive caller ceiling.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void NonpositiveCallerCeilingIsRejected(long limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PersistentThumbnailKey.TryCreate(
            DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25, limit));
    }
}
