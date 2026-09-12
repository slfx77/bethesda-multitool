using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Runs the neutral NIF snapshot against real corpus files and compares it with the native writer's own GLB.
/// </summary>
/// <remarks>
///     <para>
///         Unit cases pin the adapter against its contracts. They cannot tell whether it agrees with the writer it
///         is meant to replace across real authored data, which is what this gate is for. It parses both the
///         neutral and the native GLB and compares the geometry that survived.
///     </para>
///     <para>
///         <c>ModelRoot.ParseGLB</c> appears here deliberately. The no-GLB-round-trip constraint applies to
///         production source, not to a test oracle — AweMultitool's equivalent corpus gate parses GLB for exactly
///         the same reason.
///     </para>
/// </remarks>
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NifNeutralSceneCorpusTests
{
    /// <summary>How many corpus files one run inspects. The corpus holds tens of thousands; this keeps the gate quick.</summary>
    private const int SampleSize = 120;

    private static string[] CorpusFiles()
    {
        var root = Path.Combine(SourceContract.RepoRoot, "Sample", "Builds");
        if (!Directory.Exists(root)) return [];

        // Ordered so the selection is the same on every run: a gate that inspects a different set each
        // time cannot be compared with its own previous result.
        return Directory
            .EnumerateFiles(root, "*.nif", SearchOption.AllDirectories)
            .Where(static path => !path.Contains("Reference_Code", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static path => path, StringComparer.OrdinalIgnoreCase)
            .Take(SampleSize)
            .ToArray();
    }

    [Fact]
    public void EveryAdaptedFileAgreesWithTheNativeWriterOnGeometry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var files = CorpusFiles();
        Assert.SkipWhen(files.Length == 0, "No NIF corpus present.");

        using var resolver = new NifTextureResolver(static _ => null);
        var adapted = 0;
        var declined = 0;
        var compared = 0;
        var declineReasons = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var path in files)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();

            byte[] data;
            NifInfo? nif;
            try
            {
                data = File.ReadAllBytes(path);
                nif = NifParser.Parse(data);
            }
            catch (Exception)
            {
                // A file this reader cannot parse at all is not this gate's subject.
                continue;
            }

            if (nif is null) continue;

            var scene = NifExportSceneBuilder.Build(data, nif, Path.GetFileName(path));
            if (scene is null) continue;

            if (!NifNeutralSceneAdapter.TryAdapt(scene, resolver, Path.GetFileNameWithoutExtension(path),
                    out var neutral, out var reason, TestContext.Current.CancellationToken))
            {
                declined++;
                declineReasons[reason!] = declineReasons.GetValueOrDefault(reason!) + 1;
                continue;
            }

            adapted++;

            // The native writer is the thing being agreed with. Parsing its output is the only way to
            // compare what actually survived rather than what the builders intended.
            var nativeBytes = GlbWriter.WriteToBytes(scene, resolver);
            var native = ModelRoot.ParseGLB(nativeBytes);

            var neutralTriangles = neutral.Meshes
                .SelectMany(static mesh => mesh.Primitives)
                .Sum(static primitive => primitive.Indices.Count / 3);
            var nativeTriangles = native.LogicalMeshes
                .SelectMany(static mesh => mesh.Primitives)
                .Sum(static primitive => primitive.GetIndices().Count / 3);

            Assert.True(neutralTriangles == nativeTriangles,
                $"{path}: neutral kept {neutralTriangles} triangles, native kept {nativeTriangles}.");

            // Node identity is what lets a caller correlate the two documents. The neutral path mirrors
            // the source hierarchy exactly, including the synthetic root.
            Assert.True(neutral.Nodes.Count == scene.Nodes.Count,
                $"{path}: neutral has {neutral.Nodes.Count} nodes against the source's {scene.Nodes.Count}.");

            foreach (var mesh in neutral.Meshes)
            {
                foreach (var primitive in mesh.Primitives)
                {
                    Assert.True(primitive.Vertices.Count > 0, $"{path}: an adapted primitive has no vertices.");
                    foreach (var vertex in primitive.Vertices)
                    {
                        Assert.True(vertex.Normal.LengthSquared() > 0.9f,
                            $"{path}: a normal is not unit length, which the shared validator rejects.");
                    }
                }
            }

            compared++;
        }

        // A gate that silently inspects nothing is worse than no gate. Both halves must be non-trivial.
        Assert.True(adapted + declined > 0, "No corpus file reached the adapter at all.");
        Assert.True(compared > 0, "No corpus file was compared against the native writer.");

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"inspected {files.Length}, adapted {adapted}, compared {compared}, declined {declined}");
        foreach (var entry in declineReasons)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"  declined {entry.Value}x: {entry.Key}");
        }
    }

    [Fact]
    public void DeclinesCarryAReasonAndNeverProduceAPartialDocument()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var files = CorpusFiles();
        Assert.SkipWhen(files.Length == 0, "No NIF corpus present.");

        using var resolver = new NifTextureResolver(static _ => null);
        var seen = 0;

        foreach (var path in files)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            byte[] data;
            NifInfo? nif;
            try
            {
                data = File.ReadAllBytes(path);
                nif = NifParser.Parse(data);
            }
            catch (Exception)
            {
                continue;
            }

            if (nif is null) continue;

            var scene = NifExportSceneBuilder.Build(data, nif, Path.GetFileName(path));
            if (scene is null) continue;

            var carried = NifNeutralSceneAdapter.TryAdapt(scene, resolver, "fixture", out var neutral,
                out var reason, TestContext.Current.CancellationToken);
            seen++;

            if (carried)
            {
                Assert.NotNull(neutral);
                Assert.Null(reason);
            }
            else
            {
                // The whole point of the decline taxonomy is that nothing is dropped silently.
                Assert.Null(neutral);
                Assert.False(string.IsNullOrWhiteSpace(reason), $"{path}: declined without a reason.");
            }
        }

        Assert.True(seen > 0, "No corpus file reached the adapter at all.");
    }
}
