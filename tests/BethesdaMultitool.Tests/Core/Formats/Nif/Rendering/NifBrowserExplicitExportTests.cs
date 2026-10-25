using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Exercises explicit browser export independently of compatibility preview and production admission.</summary>
public sealed class NifBrowserExplicitExportTests
{
    /// <summary>The fixture's source path and scene label.</summary>
    private const string Label = "triangle.nif";

    /// <summary>Admission sees the original source order, and only explicit export uses the shared encoder.</summary>
    /// <param name="bigEndian">Whether the original fixture requires Xbox-style endian conversion.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitExportUsesOriginalHeaderAndSharedBytesOnlyWhenAdmitted(bool bigEndian)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var bytes = Triangle(bigEndian);
        var original = bytes.ToArray();
        var token = TestContext.Current.CancellationToken;
        byte[] exported;
        using (var service = NifBrowserService.CreateFromDirectory(IsolatedRoot(directory.Path), []))
        {
            var viewer = Assert.IsType<BethesdaViewerScene>(
                service.BuildViewerSceneWithDiagnostics(bytes, Label).Scene);
            using var resolver = new NifTextureResolver(_ => null);
            Assert.True(NifNeutralSceneAdapter.TryAdapt(
                BethesdaViewerSceneGlbAdapter.ToGlbScene(viewer), resolver, "triangle",
                out var neutral, out var reason, token), reason);
            var expected = GltfExporter.Encode(SceneGltfBuilder.Build(neutral!, GltfExportIntent.Interchange, token), token);
            var native = service.ExportViewerSceneToGlb(viewer);
            var admissionCalls = 0;

            var result = service.BuildExportGlbWithDiagnostics(bytes, Label, (family, converted) =>
            {
                admissionCalls++;
                Assert.Equal(NifExportFamily.Fo3Fnv, family);
                Assert.Equal(bigEndian, converted);
                return true;
            }, token);

            Assert.Equal(1, admissionCalls);
            exported = Assert.IsType<byte[]>(result.GlbBytes);
            Assert.Equal(expected, exported);
            Assert.NotEqual(native, exported);
            Assert.True(result.ExternalGeometry.IsComplete);
            Assert.Equal(native, service.BuildGlbWithDiagnostics(bytes, Label).GlbBytes);
            Assert.Equal(original, bytes);
        }

        // The result owns its bytes; it must remain readable after all service resources retire.
        using var stream = new MemoryStream(exported, false);
        var model = ModelRoot.ReadGLB(stream);
        var positions = Assert.Single(Assert.Single(model.LogicalMeshes).Primitives)
            .GetVertexAccessor("POSITION").AsVector3Array();
        Assert.Equal(3, positions.Count);
        Assert.Contains(Vector3.Zero, positions);
        Assert.Contains(Vector3.UnitX, positions);
    }

    /// <summary>A refused family retains byte-identical native output through both explicit and compatibility routes.</summary>
    [Fact]
    public void UnadmittedExplicitExportRetainsNativeCompatibilityBytes()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(IsolatedRoot(directory.Path), []);
        var bytes = Triangle(false);
        var native = service.BuildGlbWithDiagnostics(bytes, Label);
        Assert.NotNull(native.GlbBytes);

        var result = service.BuildExportGlbWithDiagnostics(
            bytes, Label, static (_, _) => false, TestContext.Current.CancellationToken);

        Assert.Equal(native.GlbBytes, result.GlbBytes);
        Assert.Equal(native.GlbBytes, service.BuildExportGlbWithDiagnostics(
            bytes, Label, TestContext.Current.CancellationToken).GlbBytes);
        Assert.Equal(native.ExternalGeometry.IsComplete, result.ExternalGeometry.IsComplete);
    }

    /// <summary>Cancellation reported during family admission cannot publish a native fallback.</summary>
    [Fact]
    public void CancellationDuringAdmissionPropagatesWithoutNativeFallback()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(IsolatedRoot(directory.Path), []);
        using var cancellation = new CancellationTokenSource();
        var exception = Assert.Throws<OperationCanceledException>(() => service.BuildExportGlbWithDiagnostics(
            Triangle(false), Label, (_, _) =>
            {
                cancellation.Cancel();
                return false;
            }, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    /// <summary>An already-canceled export does not try to open an unavailable texture archive.</summary>
    [Fact]
    public void PreCancellationIsObservedBeforeOpeningTheTextureSource()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            IsolatedRoot(directory.Path), [Path.Combine(directory.Path, "missing-textures.ba2")]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = Assert.Throws<OperationCanceledException>(() =>
            service.BuildExportGlbWithDiagnostics(Triangle(false), Label, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    /// <summary>Source I/O failures remain errors and never mutate the caller's original NIF payload.</summary>
    [Fact]
    public void SourceOpenFailurePropagatesAndTheOriginalNifIsUnchanged()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            IsolatedRoot(directory.Path), [Path.Combine(directory.Path, "missing-textures.ba2")]);
        var bytes = Triangle(false);
        var original = bytes.ToArray();

        Assert.Throws<FileNotFoundException>(() =>
            service.BuildExportGlbWithDiagnostics(bytes, Label, TestContext.Current.CancellationToken));

        Assert.Equal(original, bytes);
    }

    /// <summary>Creates a source directory whose parent discovery cannot escape this fixture.</summary>
    /// <param name="directory">The disposable test directory.</param>
    /// <returns>The nested source directory.</returns>
    private static string IsolatedRoot(string directory)
    {
        // Both the selected directory and its discovered parent belong to this fixture.
        return Directory.CreateDirectory(Path.Combine(directory, "meshes")).FullName;
    }

    /// <summary>Builds one untextured FNV-era triangle using independently hand-laid NIF block layouts.</summary>
    /// <param name="bigEndian">Whether to store the block bodies in Xbox byte order.</param>
    /// <returns>The complete source NIF bytes.</returns>
    private static byte[] Triangle(bool bigEndian)
    {
        var builder = new NifTestFileBuilder(bigEndian, 34);
        var rootName = builder.AddString("Root");
        var shapeName = builder.AddString("Triangle");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, rootName, [1]));
        builder.AddBlock("NiTriShape", writer =>
            NifTestBlockLayouts.GeometryShape(writer, 34, shapeName, 2, properties: [3]));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
            {
                Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1]
            });
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        // BS34 shapes without any shader/texturing property are intentionally nonvisual helpers.
        // A complete no-map property makes this an untextured drawable, without changing that filter.
        builder.AddBlock("NiTexturingProperty", writer =>
            NifTestBlockLayouts.TexturingProperty(writer, applyMode: 2, baseMap: null));
        return builder.Build();
    }
}
