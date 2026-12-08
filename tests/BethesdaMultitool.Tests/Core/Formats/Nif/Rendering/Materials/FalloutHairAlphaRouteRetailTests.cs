using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     HAIRLINE retail pin: the shipped FO3 and FNV hair shapes the hairline defect was found on (HairFemaleB.nif NoHat
///     and Hat, HairFemaleBOld.nif NoHat; NiAlphaProperty 0x12ED) take the engine's depth-writing blend with their test
///     and EyebrowF.nif (0x10ED) the sorted blend, through the classifier, the shared decoder and the per-draw state
///     ReferenceMeshCache12.BuildAlphaState caches for the world, the viewer and the capture, and the exporters keep
///     their BLEND. A census of both games'
///     hair and head folders pins the two retail facts the route relies on.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutHairAlphaRouteRetailTests
{
    private static readonly string[] CensusFolders = [@"meshes\characters\hair", @"meshes\characters\head"];

    // The state BuildAlphaState computes for a plain blend: no test, the shape's material alpha, blended.
    private static Vector4 PlainBlend(float materialAlpha) => new(0f, -1f, materialAlpha, 1f);

    /// <summary>Blend 6/7 with GREATER 0, a depth-writing blend, and the per-draw state (0, 4, 1, 1).</summary>
    /// <param name="game">The Steam game folder.</param>
    /// <param name="meshPath">The archive path of the hair NIF.</param>
    /// <param name="shape">The shape filter (NoHat or Hat).</param>
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\hairfemaleb.nif", "NoHat")]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\hairfemaleb.nif", "Hat")]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\hairfemalebold.nif", "NoHat")]
    [InlineData("Fallout 3 goty", @"meshes\characters\hair\hairfemaleb.nif", "NoHat")]
    [InlineData("Fallout 3 goty", @"meshes\characters\hair\hairfemaleb.nif", "Hat")]
    [InlineData("Fallout 3 goty", @"meshes\characters\hair\hairfemalebold.nif", "NoHat")]
    public void RetailHair_TakesTheDepthWritingBlendWithItsTest(string game, string meshPath, string shape)
    {
        var hair = Extract(game, meshPath, shape);
        Assert.Contains(shape, hair.ShapeName, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(hair.FalloutHair);

        var state = NifAlphaClassifier.Classify(hair, null);
        Assert.Equal(NifAlphaRenderMode.Blend, state.RenderMode);
        Assert.True(state.HasAlphaBlend);
        Assert.True(state.HasAlphaTest);
        Assert.Equal((byte)4, state.AlphaTestFunction);
        Assert.Equal((byte)0, state.AlphaTestThreshold);
        Assert.Equal((byte)6, state.SrcBlendMode);
        Assert.Equal((byte)7, state.DstBlendMode);
        Assert.False(state.EngineZWriteOff);
        Assert.True(state.DepthWritingBlend);

        var decoded = Decode(hair);
        Assert.Equal(NifAlphaRenderMode.Blend, decoded.AlphaRenderMode);
        Assert.True(decoded.AlphaTest);
        Assert.Equal(0f, decoded.AlphaTestThreshold);
        Assert.Equal((byte)4, decoded.AlphaTestFunction);
        Assert.False(decoded.EngineZWriteOff);
        Assert.True(decoded.DepthWritingBlend);
        Assert.Equal(new Vector4(0f, 4f, decoded.MaterialAlpha, 1f), FalloutHairTestData.CachedAlphaState(decoded));
        Assert.Equal(1f, decoded.MaterialAlpha);

        Assert.Equal(NifAlphaRenderMode.Blend, NpcGlbAlphaTexturePacker.Prepare(hair, BinaryTexture()).RenderMode);

        // Near miss: the same shape without its hair program, which is what every path saw before, took coverage.
        var withoutProgram = RenderableSubmeshCloner.DeepClone(hair);
        withoutProgram.FalloutHair = null;
        Assert.Equal(NifAlphaRenderMode.AlphaToCoverage, NifAlphaClassifier.Classify(withoutProgram, null).RenderMode);
    }

    /// <summary>EyebrowF: blend 6/7 without a test, z-write off, so the per-draw state keeps the -1 sentinel.</summary>
    /// <param name="game">The Steam game folder.</param>
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData("Fallout New Vegas")]
    [InlineData("Fallout 3 goty")]
    public void RetailEyebrow_TakesTheEngineBlendWithoutATest(string game)
    {
        var eyebrow = Extract(game, @"meshes\characters\hair\eyebrowf.nif", null);
        Assert.NotNull(eyebrow.FalloutHair);

        var state = NifAlphaClassifier.Classify(eyebrow, null);
        Assert.Equal(NifAlphaRenderMode.Blend, state.RenderMode);
        Assert.True(state.HasAlphaBlend);
        Assert.False(state.HasAlphaTest);
        Assert.Equal((byte)6, state.SrcBlendMode);
        Assert.Equal((byte)7, state.DstBlendMode);
        Assert.True(state.EngineZWriteOff);
        Assert.False(state.DepthWritingBlend);

        var decoded = Decode(eyebrow);
        Assert.Equal(NifAlphaRenderMode.Blend, decoded.AlphaRenderMode);
        Assert.False(decoded.AlphaTest);
        Assert.Equal(PlainBlend(decoded.MaterialAlpha), FalloutHairTestData.CachedAlphaState(decoded));

        Assert.Equal(NifAlphaRenderMode.Blend, NpcGlbAlphaTexturePacker.Prepare(eyebrow, BinaryTexture()).RenderMode);
    }

    /// <summary>
    ///     Census: every FO3/FNV hair-program blend under meshes\characters\hair and meshes\characters\head takes the
    ///     blend route with SRC_ALPHA / INV_SRC_ALPHA, the only factors the straight-alpha capture admits for a blend,
    ///     and a tested one compares GREATER 0 and writes depth, the test the engine and BuildAlphaState keep. Both a tested and
    ///     an untested hair-program blend must be met, so an empty walk cannot pass.
    /// </summary>
    /// <param name="game">The Steam game folder.</param>
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData("Fallout New Vegas")]
    [InlineData("Fallout 3 goty")]
    public void RetailHairPrograms_AllBlendSrcAlphaWithAGreaterZeroTest(string game)
    {
        using var extractor = OpenMeshes(game);
        var tested = 0;
        var untested = 0;
        var files = extractor.Archive.Folders
            .Where(static folder => InCensusFolder(folder.Name))
            .SelectMany(static folder => folder.Files)
            .Where(static entry => entry.Name?.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) == true);
        foreach (var file in files)
        {
            var data = extractor.ExtractFile(file);
            var nif = NifParser.Parse(data);
            Assert.True(nif is not null, $"{file.FullPath} does not parse.");
            var model = NifGeometryExtractor.Extract(data, nif, skipSkinning: true);
            if (model is null)
            {
                continue;
            }

            foreach (var sub in model.Submeshes.Where(static shape => shape.FalloutHair is not null))
            {
                var state = NifAlphaClassifier.Classify(sub, null);
                if (!state.HasAlphaBlend)
                {
                    continue;
                }

                var where = $"{file.FullPath} {sub.ShapeName}";
                Assert.True(state.RenderMode == NifAlphaRenderMode.Blend, $"{where}: {state.RenderMode}");
                Assert.True(state.SrcBlendMode == 6 && state.DstBlendMode == 7,
                    $"{where}: blend {state.SrcBlendMode}/{state.DstBlendMode}");
                if (!state.HasAlphaTest)
                {
                    untested++;
                    continue;
                }

                Assert.True(state.AlphaTestFunction == 4 && state.AlphaTestThreshold == 0,
                    $"{where}: test function {state.AlphaTestFunction}, threshold {state.AlphaTestThreshold}");
                Assert.True(state.DepthWritingBlend && !state.EngineZWriteOff, $"{where}: no depth-writing blend");
                tested++;
            }
        }

        Assert.True(tested > 0, $"{game}: no tested hair-program blend met.");
        Assert.True(untested > 0, $"{game}: no untested hair-program blend met.");
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh shape) =>
        ReferenceSubmeshDecoder12.Decode(shape,
            new ReferenceSubmeshDecodeOptions12(shape.DiffuseTexturePath, shape.NormalMapTexturePath));

    /// <summary>A mostly binary base, the case in which the packer's blend-and-test rule would choose a MASK.</summary>
    private static DecodedTexture BinaryTexture() =>
        DecodedTexture.FromBaseLevel([90, 60, 30, 0, 90, 60, 30, 255], 2, 1, false);

    /// <summary>Extracts the one BSShaderPPLightingProperty shape the filter selects from the game's meshes archive.</summary>
    private static RenderableSubmesh Extract(string game, string meshPath, string? shape)
    {
        using var extractor = OpenMeshes(game);
        var file = extractor.Archive.FindFile(meshPath);
        Assert.NotNull(file);
        var data = extractor.ExtractFile(file);
        var nif = NifParser.Parse(data);
        Assert.NotNull(nif);
        var model = NifGeometryExtractor.Extract(data, nif, skipSkinning: true, filterShapeName: shape);
        Assert.NotNull(model);
        return Assert.Single(model.Submeshes,
            static sub => sub.ShaderMetadata?.PropertyType == "BSShaderPPLightingProperty");
    }

    private static bool InCensusFolder(string? folder) =>
        folder is not null && CensusFolders.Any(root => folder.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                                                        folder.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Opens the game's Fallout - Meshes.bsa, or skips when Bucket B is off or the game is not installed.</summary>
    private static BsaExtractor OpenMeshes(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bsaPath = RealAssetPaths.SteamGameFile(game, @"Data\Fallout - Meshes.bsa");
        Assert.SkipWhen(bsaPath is null, RealAssetPaths.SkipMessage(game + " Fallout - Meshes.bsa"));
        return new BsaExtractor(bsaPath);
    }
}
