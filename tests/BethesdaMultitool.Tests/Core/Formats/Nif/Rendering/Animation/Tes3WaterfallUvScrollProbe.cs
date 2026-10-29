using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Guards Morrowind UV-scroll animation ("waterfalls render static"): the Vivec waterfall's two
///     shapes are driven by NiUVController + NiUVData with a constant looping V ramp (t=0 v=0 →
///     t=1 v=−4), which the extractor must reduce to a per-submesh scroll velocity of (0,−4)/sec.
///     Lava (in_lava_1024.nif) rides the same mechanism. Empirically arbitrates the
///     NifKeyGroupReader stride table against real 4.0.0.2 data. Reads the real Morrowind.bsa;
///     skips when absent (CI).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public class Tes3WaterfallUvScrollProbe
{
    private static readonly string? Bsa = RealAssetPaths.SteamGameFile("Morrowind", @"Data Files\Morrowind.bsa");

    [Fact]
    public void Waterfall_BothShapes_ResolveConstantVScroll()
    {
        var model = ExtractModel(@"meshes\x\ex_vivec_waterfall_05.nif");

        // The two sheets scroll at different authored speeds (parallax layering): −4 and −3 V/sec.
        Assert.Equal(2, model.Submeshes.Count);
        var velocities = model.Submeshes
            .Select(s => s.UvScrollVelocity)
            .OrderBy(v => v.Y)
            .ToArray();
        Assert.All(velocities, v => Assert.Equal(0f, v.X, 3));
        Assert.Equal(-4f, velocities[0].Y, 3);
        Assert.Equal(-3f, velocities[1].Y, 3);
    }

    [Fact]
    public void Lava_ScrollingShapes_ResolveNonZeroVelocity()
    {
        var model = ExtractModel(@"meshes\i\in_lava_1024.nif");

        // The magma shapes scroll their molten texture via the same NiUVController mechanism.
        // Exact velocity is authored data — assert the mechanism fires, not a magic constant.
        Assert.Contains(model.Submeshes, s => s.UvScrollVelocity != Vector2.Zero);
    }

    /// <summary>
    ///     The original lava and hot-oil shapes retain the existing resolver's three UV velocities through the
    ///     standalone builder and native adapter. This qualifies carrier parity, not original-game quadratic
    ///     curve fidelity: the resolver uses endpoint slopes and does not evaluate the stored tangent handles.
    /// </summary>
    /// <param name="archiveName">The original BSA selected by the existing Morrowind retail-fixture resolver.</param>
    /// <param name="meshPath">The exact archive entry, read in place.</param>
    /// <param name="sha256">The independently measured original entry hash.</param>
    /// <param name="firstShape">The first moving shape's original block index.</param>
    /// <param name="secondShape">The second moving shape's original block index.</param>
    /// <param name="thirdShape">The third moving shape's original block index.</param>
    [Theory]
    [InlineData("Morrowind.bsa", @"meshes\i\in_lava_1024.nif",
        "9678BDBC4C99841F0836FD69B958F7664EC3A11271D2E910060FBFF545CA274F", 2, 10, 17)]
    [InlineData("Tribunal.bsa", @"meshes\i\act_hot_oil_512.nif",
        "37A900CF49BE18B1ECB7C27EE04BB73E3CAFD5C15F2E3EBFB157A53A136963BA", 3, 11, 16)]
    public void StandalonePreview_PreservesOriginalLavaAndOilUvRamps(
        string archiveName, string meshPath, string sha256, int firstShape, int secondShape, int thirdShape)
    {
        var (data, nif) = ReadNif(archiveName, meshPath);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(data)));
        var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, meshPath, collectBillboards: true));
        var viewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(scene, meshPath, BethesdaViewerScenePurpose.RawNif);
        Assert.Equal(3, viewer.MeshParts.Count);
        var expected = new[]
        {
            (firstShape, new Vector2(0, 1f / 24f)),
            (secondShape, new Vector2(-1f / 24f, -1f / 24f)),
            (thirdShape, new Vector2(0, 1f / 48f))
        };
        // Independent entry-byte check: lava controller bodies 0x1D2/0x50E/0x7D4, oil
        // 0x1FC/0x530/0x778. Each points to the following NiUVData: quadratic keys at 0 and 48
        // with V endpoints 2/-2/1, U endpoint -2 only on the middle sheet, and no scale keys.
        // For endpoint value k, stored (Forward, Backward) handles are (-0, k) at t=0 and
        // (k, 0) at t=48. The existing resolver ignores these handles; exact curve fidelity remains open.
        foreach (var (block, velocity) in expected)
        {
            Assert.Equal("NiUVController", nif.Blocks[block + 1].TypeName);
            Assert.True(NifTimeControllerReader.TryRead(data, nif.Blocks[block + 1], false, out var header));
            Assert.Equal(new NifTimeControllerHeader(-1, 8, 1f, 0f, 0f, 48f, block), header);
            Assert.Equal("NiUVData", nif.Blocks[block + 2].TypeName);
            var keys = Assert.IsType<NifUvData>(NifUvDataReader.TryRead(data, nif.Blocks[block + 2], false));
            Assert.Equal(new[] { 0f, 48f }, keys.VTranslationKeys.Select(static key => key.Time));
            Assert.Equal(new[] { 0f, block == firstShape ? 2f : block == secondShape ? -2f : 1f },
                keys.VTranslationKeys.Select(static key => key.Value));
            Assert.Empty(keys.UScaleKeys);
            Assert.Empty(keys.VScaleKeys);
            if (block == secondShape)
            {
                Assert.Equal(new[] { 0f, 48f }, keys.UTranslationKeys.Select(static key => key.Time));
                Assert.Equal(new[] { 0f, -2f }, keys.UTranslationKeys.Select(static key => key.Value));
            }
            else
            {
                Assert.Empty(keys.UTranslationKeys);
            }
            var part = Assert.Single(viewer.MeshParts, p => p.Submesh.SourceBlockIndex == block);
            Assert.Equal(velocity, part.Submesh.UvScrollVelocity);
            Assert.Same(Assert.Single(scene.MeshParts, p => p.Submesh.SourceBlockIndex == block).Submesh, part.Submesh);
            Assert.Equal(velocity, RenderableSubmeshCloner.DeepClone(part.Submesh).UvScrollVelocity);
        }
        Assert.Equal(1f / 96f, viewer.MeshParts.Single(p => p.Submesh.SourceBlockIndex == firstShape)
            .Submesh.UvScrollVelocity.Y * 0.25f);
        Assert.Equal(1f / 192f, viewer.MeshParts.Single(p => p.Submesh.SourceBlockIndex == thirdShape)
            .Submesh.UvScrollVelocity.Y * 0.25f);
    }

    private static NifRenderableModel ExtractModel(string meshPath)
    {
        var (data, nif) = ReadNif("Morrowind.bsa", meshPath);
        var model = NifGeometryExtractor.Extract(data, nif);
        Assert.NotNull(model);
        return model;
    }

    /// <summary>Reads one named original entry through the production archive reader without extracting payload copies.</summary>
    /// <param name="archiveName">The BSA file name resolved through the existing original-game fixture policy.</param>
    /// <param name="meshPath">The exact case-insensitive virtual entry path.</param>
    /// <returns>The owned bytes and parsed metadata for that one entry.</returns>
    private static (byte[] Data, NifInfo Nif) ReadNif(string archiveName, string meshPath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bsa = archiveName == "Morrowind.bsa"
            ? Bsa
            : RealAssetPaths.SteamGameFile("Morrowind", @"Data Files\" + archiveName);
        Assert.SkipUnless(File.Exists(bsa), $"{archiveName} not present (dev-machine-only asset).");

        using var extractor = new BsaExtractor(bsa);
        var archive = BsaParser.Parse(bsa);
        var file = archive.AllFiles.First(f => string.Equals(f.FullPath, meshPath, StringComparison.OrdinalIgnoreCase));
        var data = extractor.ExtractFile(file);

        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        return (data, nif);
    }
}