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

    /// <summary>The recipe every DDS tile was stored under before the 2026-10-21 thumbnail wave moved it to v2.</summary>
    private const string V1DdsRecipe =
        "bmt-dds-thumbnail/v1;DdsTextureDecoder;first-surface;base-mip;frame-0;rgba8;whole-nearest-up;alpha-weighted-box-down";

    /// <summary>
    ///     The encoding is byte-for-byte the one the DDS producer has always stored under: the v1 recipe's identity keeps
    ///     its stored digest. The live recipe (v3 since the shared BC2 decode of 2026-12-09) is pinned the same way, by
    ///     the digest an independent script computes from the documented layout
    ///     (<c>TestOutput/bethesda-builds-20261116/b91/thumb_key_digests.py</c>, which reproduces the v1 and v2 pins).
    /// </summary>
    [Fact]
    public void DdsIdentityKeepsItsStoredDigest()
    {
        var v1 = PersistentThumbnailKey.TryCreate(V1DdsRecipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        var live = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96,
            1.25);

        Assert.NotNull(v1);
        Assert.NotNull(live);
        Assert.Equal(OperatingSystem.IsWindows()
                ? "17c29861015f450bcd25e7e8fbc8ff1113294622a96c6c5b937d638a48bc0268"
                : "36b823050960ea553885011433cc5104128151eaa4a850fe31be0a85517fa641",
            v1.Digest);
        Assert.Equal(OperatingSystem.IsWindows()
                ? "1bf96ba754b6d66e82393d68574d94d3f78160a99f16994bbefa3db157af5296"
                : "ff2dd26b6615c7bbcff521a208ab80b4402851a25f50f54ce133de82d7bd7d6f",
            live.Digest);
    }

    [Fact]
    public void NativePictureRecipeHasItsOwnStoredDigest()
    {
        var fitted = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        var native = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.NativePictureRecipe, SourcePath, "textures/a.dds", Read(), 96, 1.25);
        Assert.NotNull(fitted);
        Assert.NotNull(native);
        // Independently encoded using the documented length-prefixed identity format, version four recipe.
        Assert.Equal(OperatingSystem.IsWindows()
                ? "b390c1abe02ea9329a9407985bf5d2fb6173711dfe371d3e1d6d6a4740b853c0"
                : "e3a73d01b0f95bd36c63eec6eece3a093cf88dd38c30f0e0a3ce73546288a120",
            native.Digest);
        Assert.NotEqual(fitted.Digest, native.Digest);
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
