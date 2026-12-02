// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>Original version-five framing and both consumer routes through the same declared mip chain.</summary>
public sealed class SkyrimXboxDdxTests
{
    /// <summary>Other versions and 3XDR retain the existing parser.</summary>
    [Theory]
    [InlineData("3358444F04000005", true)]
    [InlineData("3358444F04000004", false)]
    [InlineData("3358445204000005", false)]
    [InlineData("3358444F0400", false)]
    public void RecognizesOnlyVersionFiveThreeXdo(string hex, bool expected)
    {
        ArgumentNullException.ThrowIfNull(hex);
        Assert.Equal(expected, SkyrimXboxDdx.IsVersionFive(Convert.FromHexString(hex)));
    }

    /// <summary>Guards both exact compressed lengths, the reserved word, and the final XMem stream boundary.</summary>
    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData(0x43)]
    [InlineData(0x47)]
    [InlineData(0x4B)]
    [InlineData(0x4C)]
    public void CorruptFramingCannotReturnAPartialTexture(int changed)
    {
        var bytes = Read("bear.ddx");
        bytes[changed] ^= 1;
        Assert.Throws<InvalidDataException>(() => SkyrimXboxDdx.Rebuild(bytes, null));
    }

    /// <summary>The native GPU loader, model/gallery codec and Assets export produce the full original Xbox surface.</summary>
    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData("bear.ddx", "a52852421e1b6173a47440f69e98a3a1c5c5ce2ada2d2e995466c8c0cbcb5c55",
        "445b648155b291a804efd1bc0052890a1886b3f6267a8400b2eb1fefd93281d7", 1024, 11)]
    [InlineData("bear_n.ddx", "19777e8f8ae517176a801a729efb42dc2e7157209acb973753176656b65de5ec",
        "efd4161fdcc574cd7525ddbab737e6d1b317ee76733f3b379507f5762c9d59d7", 512, 10)]
    public void OriginalBearTexturesReachNativeAndModelReaders(string name, string inputSha, string outputSha,
        int edge, int levels)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bytes = Read(name);
        Assert.Equal(inputSha, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var native = NifTextureLoader.ConvertDdxIfNeeded(bytes);
        Assert.Equal(outputSha, Convert.ToHexStringLower(SHA256.HashData(native)));
        Assert.Equal(edge, BinaryPrimitives.ReadInt32LittleEndian(native.AsSpan(16)));
        Assert.Equal(levels, BinaryPrimitives.ReadInt32LittleEndian(native.AsSpan(28)));
        var diagnostics = new DecodeDiagnostics();
        Assert.Equal(native, NifTextureCodec.Instance.RelayoutDdx(bytes, diagnostics));
        Assert.True(diagnostics.IsLossless);
        Assert.True(diagnostics.SurfaceBlockTotal > 0);
        Assert.Equal(native, new DdxConverter().ConvertFromMemoryWithResult(bytes).OutputData);
    }

    private static byte[] Read(string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string source = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var root = RealAssetPaths.SampleDirectory(source);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(source));
        using var files = GameFileSystem.OpenDataFolder(root!);
        return Assert.IsType<byte[]>(files.TryReadAllBytes("textures/actors/bear/" + name));
    }
}
