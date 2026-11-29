using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     CS-TGA-TEXTURES (opt-in, RUN_BUCKET_B=1) on the staged corpus builds of the Elder Scrolls Construction Set, each
///     resolved through <see cref="RealAssetPaths.SampleDirectory" />, never an extracted tree. Each disc's <c>Data
///     Files\Textures</c> holds 3,910 loose files, 2,158 .tga and 1,752 .bmp, and no .dds (counted on 2026-11-29 with
///     find, independently of BMT). Every one now resolves, through the native viewer's resolver over the disc's Data
///     Files, to an RGBA payload decoded from the stored image. Near miss, the base: the resolver decoded only DDS, so
///     every one of them was null and the Construction Set's meshes drew untextured.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ConstructionSetAuthoredTexturesRetailTests
{
    /// <summary>
    ///     Every .tga and .bmp under the disc's <c>Data Files\Textures</c> resolves to a decoded image with a full mip
    ///     chain; the failures, if any, are named in the message.
    /// </summary>
    /// <param name="dataFiles">The disc's Data Files folder under Sample.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-4-18, PC - Final)\Data Files")]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-9-9, PC - Final)\Data Files")]
    public void EveryLooseTgaAndBmpTextureDecodes(string dataFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(dataFiles);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(dataFiles));
        var textures = Path.Combine(folder!, "Textures");
        Assert.SkipWhen(!Directory.Exists(textures), RealAssetPaths.SkipMessage(textures));

        var files = Directory.EnumerateFiles(textures, "*", SearchOption.AllDirectories)
            .Where(static f => Path.GetExtension(f).ToLowerInvariant() is ".tga" or ".bmp")
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Assert.Empty(Directory.EnumerateFiles(textures, "*.dds", SearchOption.AllDirectories));
        Assert.Equal(3_910, files.Count);

        using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder!]));
        var failures = new List<string>();
        var tga = 0;
        var bmp = 0;
        foreach (var file in files)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var request = @"textures\" + Path.GetRelativePath(textures, file);
            var texture = resolver.GetTexture(request);
            var expectedMips = texture is null
                ? 0
                : 1 + BitOperations.Log2((uint)Math.Max(texture.Width, texture.Height));
            if (texture is null || texture.Format != GpuTexturePayloadFormat.Rgba8 ||
                texture.MipCount != expectedMips)
            {
                failures.Add(request + (texture is null ? ": null" : $": {texture.Format}, {texture.MipCount} mips"));
            }
            else if (texture.Derivation == "authored-image:TGA")
            {
                tga++;
            }
            else if (texture.Derivation == "authored-image:BMP")
            {
                bmp++;
            }
            else
            {
                failures.Add(request + ": derivation " + texture.Derivation);
            }

            resolver.Release(request);
        }

        Assert.True(failures.Count == 0,
            $"{failures.Count} of {files.Count} did not decode: " + string.Join("; ", failures.Take(20)));
        Assert.Equal(2_158, tga);
        Assert.Equal(1_752, bmp);
    }
}
