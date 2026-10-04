using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Smoke test for the full NIF → GLB export pipeline against a real unpacked
///     Fallout NIF. Verifies the pipeline produces a loadable GLB with non-zero
///     nodes/meshes/materials.
///     <para>
///         Gated as Bucket B because a synthetic-NIF migration would require
///         ~200-400 LOC of NIF-format builder infrastructure (header + block
///         table + typed blocks + string table + footer) to exercise a
///         smoke-test contract. The individual NIF parser / scene builder /
///         GLB writer components have synthetic unit tests already; this
///         exists to validate the full pipeline glues together against real
///         Fallout content.
///     </para>
///     <para>
///         The pipeline takes a loose input path, so when the unpacked July tree no longer holds the NIF the same
///         entry is read from the July 2010 prototype's <c>Fallout - Meshes.bsa</c> through
///         <see cref="UnpackedBuildFixtures" /> and staged under a temporary <c>Data/meshes</c> folder, with the
///         July texture sources (the loose converted textures when present, then the July textures archive) passed
///         explicitly because the staged folder has none of its own.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class UnpackedNifGlbExportRegressionTests
{
    private const string JulyWaterPurified =
        @"Sample\Unpacked_Builds\360_July_Unpacked\FalloutNV\Data\meshes\clutter\food\waterpurified01.nif";

    [Fact]
    public void ExportWaterPurified01_UnpackedJulyBuild_WritesReloadableGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();

        using var outputDir = new TemporaryDirectory();
        var outputPath = Path.Combine(outputDir.Path, "waterpurified01.glb");

        var loosePath = UnpackedBuildFixtures.LooseFile(JulyWaterPurified);
        string[]? textureSources = null;
        string inputPath;
        if (loosePath is not null)
        {
            inputPath = loosePath;
        }
        else
        {
            var fixture = UnpackedBuildFixtures.Read(JulyWaterPurified);
            inputPath = Path.Combine(outputDir.Path, "Data", "meshes", "clutter", "food", "waterpurified01.nif");
            Directory.CreateDirectory(Path.GetDirectoryName(inputPath)!);
            Directory.CreateDirectory(Path.Combine(outputDir.Path, "Data", "textures"));
            File.WriteAllBytes(inputPath, fixture.Data);
            textureSources = UnpackedBuildFixtures.TextureSources(UnpackedBuildFixtures.July2010, out var sources);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{JulyWaterPurified}: {fixture.Provenance}; staged at {inputPath}; textures: {sources}");
        }

        NifExportPipeline.Run(new NifExportSettings
        {
            InputPath = inputPath,
            OutputPath = outputPath,
            TextureSourcePaths = textureSources is { Length: > 0 } ? textureSources : null
        });

        Assert.True(File.Exists(outputPath));

        var model = ModelRoot.Load(outputPath);

        Assert.True(model.LogicalNodes.Count > 0);
        Assert.True(model.LogicalMeshes.Count > 0);
        Assert.True(model.LogicalMaterials.Count > 0);
        Assert.True(new FileInfo(outputPath).Length > 1_000);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"UnpackedNifGlbExportTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
