using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Morrowind's texture-name swap (MW-K8 rule R4, Morrowind.exe ResolveFile 0x47a960): only a name whose last four
///     characters are '.' and "tga" or "bmp", ASCII case folded, takes the .dds spelling, which keeps the name's own
///     characters and writes "dds".
/// </summary>
public sealed class NifTexturePathUtilityTes3Tests
{
    /// <summary>tga and bmp swap in any case; the rest of the path is kept.</summary>
    [Theory]
    [InlineData("a.tga", "a.dds")]
    [InlineData("A.BMP", "A.dds")]
    [InlineData(@"dir\a.Tga", @"dir\a.dds")]
    [InlineData("Tx_k8_base.tga", "Tx_k8_base.dds")]
    public void TgaAndBmpSwapToDds(string path, string expected)
    {
        Assert.True(NifTexturePathUtility.TrySwapTes3TextureExtension(path, out var swapped));
        Assert.Equal(expected, swapped);
    }

    /// <summary>
    ///     Every other name keeps its spelling: another extension, a .dds name, a two-letter extension, no extension, and
    ///     a '.tga' that is not at the end. Near miss: the other games' any-extension rule swaps "a.nif" and "a.psd"
    ///     (BMT's former Morrowind rule, which resolved 8 retail names the engine leaves unresolved).
    /// </summary>
    [Theory]
    [InlineData("a.nif")]
    [InlineData("a.psd")]
    [InlineData("a.dds")]
    [InlineData("a.tg")]
    [InlineData("a")]
    [InlineData(@"x.tga\b")]
    [InlineData("tga")]
    public void OtherNamesDoNotSwap(string path)
    {
        Assert.False(NifTexturePathUtility.TrySwapTes3TextureExtension(path, out var unchanged));
        Assert.Equal(path, unchanged);
    }

    /// <summary>The near miss itself: the game-agnostic rule still swaps a .nif and a .psd name.</summary>
    [Theory]
    [InlineData("a.nif")]
    [InlineData("a.psd")]
    public void AnyExtensionRuleStillSwapsTheOthers(string path)
    {
        Assert.True(NifTexturePathUtility.TrySwapToDdsExtension(path, out var swapped));
        Assert.Equal("a.dds", swapped);
    }

    /// <summary>The fold is ASCII only, as _stricmp in the C locale: a non-ASCII look-alike does not match.</summary>
    [Fact]
    public void FoldIsAsciiOnly()
    {
        Assert.False(NifTexturePathUtility.TrySwapTes3TextureExtension("a.tgÅ", out _));
        Assert.True(NifTexturePathUtility.TrySwapTes3TextureExtension("a.TgA", out var swapped));
        Assert.Equal("a.dds", swapped);
    }
}
