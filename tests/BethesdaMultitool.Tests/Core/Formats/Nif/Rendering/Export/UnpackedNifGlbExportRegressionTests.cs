using BethesdaMultitool.CLI.Rendering.Gltf;
using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Media.Validation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Smoke test for the full NIF to GLB export pipeline against a real Fallout NIF read from the July 2010
///     Xbox 360 prototype build. Verifies the pipeline produces a loadable GLB with non-zero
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
///         The pipeline takes a loose input path, so the entry is read from the July 2010 prototype's
///         <c>Fallout - Meshes.bsa</c> through <see cref="BuildDataFixtures" /> and staged under a temporary
///         <c>Data/meshes</c> folder, with the build's textures archive passed explicitly because the staged folder
///         has none of its own. The class keeps its name; until 2026-10-14 it read the unpacked July extract first.
///     </para>
///     <para>
///         The pipeline validates its GLB through the Khronos validator when one is found, and throws on a failed
///         validation, so a pass with a found validator means the GLB validated. With no validator on this machine
///         (NotFound, UnsupportedPlatform) the test stays an unvalidated smoke test and its output says so; a validator
///         that is set up but unusable fails the test, as does a missing one under
///         <c>BMT_REQUIRE_GLTF_VALIDATOR=1</c>.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class UnpackedNifGlbExportRegressionTests
{
    private const string JulyWaterPurified =
        BuildDataFixtures.NewVegasX360July2010Data + @"\meshes\clutter\food\waterpurified01.nif";

    [Fact]
    public void ExportWaterPurified01_UnpackedJulyBuild_WritesReloadableGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();

        using var outputDir = new TemporaryDirectory();
        var outputPath = Path.Combine(outputDir.Path, "waterpurified01.glb");

        var fixture = BuildDataFixtures.Read(JulyWaterPurified);
        var inputPath = Path.Combine(outputDir.Path, "Data", "meshes", "clutter", "food", "waterpurified01.nif");
        Directory.CreateDirectory(Path.GetDirectoryName(inputPath)!);
        Directory.CreateDirectory(Path.Combine(outputDir.Path, "Data", "textures"));
        File.WriteAllBytes(inputPath, fixture.Data);
        var textureSources =
            BuildDataFixtures.TextureSources(BuildDataFixtures.NewVegasX360July2010, out var sources);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{JulyWaterPurified}: {fixture.Provenance}; staged at {inputPath}; textures: {sources}");

        // The pipeline locates the validator the same way; this lookup only states the outcome in the test output.
        var lookup = NifGlbKhronosValidator.Locate(TestContext.Current.CancellationToken);
        var found = lookup.Status == GltfValidatorLookupStatus.Found;
        if (!found && !NifGlbKhronosValidator.MayRunUnvalidated(lookup))
        {
            Assert.Fail("The Khronos glTF validator is set up but unusable: " + NifGlbKhronosValidator.Explain(lookup));
        }

        Assert.False(NifGlbKhronosValidator.IsRequired && !found,
            $"{NifGlbKhronosValidator.RequireVariable}=1 but no Khronos glTF validator was found: " +
            NifGlbKhronosValidator.Explain(lookup));
        TestContext.Current.TestOutputHelper?.WriteLine(lookup.Location is { } location && found
            ? GltfExportValidation.ValidatorLine(location)
            : "not validated by the pipeline: " + NifGlbKhronosValidator.Explain(lookup));

        NifExportPipeline.Run(new NifExportSettings
        {
            InputPath = inputPath,
            OutputPath = outputPath,
            TextureSourcePaths = textureSources.Length > 0 ? textureSources : null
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
