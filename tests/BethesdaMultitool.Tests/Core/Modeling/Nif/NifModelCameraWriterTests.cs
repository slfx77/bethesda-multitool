using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Media.Blender.Package;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelCameraFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut 2, a NIF camera through both Shared writers, each judged by its own contract: the GLB (glTF 2.0: a camera
///     object with yfov, aspectRatio, znear and zfar, referenced by the node it is placed on, whose world -Z is the view
///     direction once the writer's +Z-up to +Y-up root, (x, y, z) to (x, z, -y), is applied) and the Blender package (a
///     camera declaration with a native lens, the node's camera index, and a package version at least the camera rung).
///     Neither writer is given anything but the reader's document.
/// </summary>
public sealed class NifModelCameraWriterTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-nif-camera-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A locked temporary file is left for the operating system to clean.
        }
    }

    /// <summary>
    ///     The GLB holds the camera: one perspective camera with the document's yfov and aspect ratio, distances scaled
    ///     once by the unit factor (their ratio kept), one node referencing it whose world -Z and +Y are the engine's view
    ///     direction and up in the +Y-up frame, the camera-only file written rather than skipped, and the writer's lens and
    ///     binding rows. Control: the engine's right vector, which the node's -Z would follow without the basis change, is
    ///     not the node's -Z.
    /// </summary>
    [Fact]
    public async Task Glb_WritesTheCameraOnItsNode()
    {
        var document = Read(CameraFile(new NifTestCameraBlock { Rotation = GeneralRotation }, QuarterTurnAboutZ),
            Fnv()).Document;
        var lens = document.Cameras[0].Perspective!;

        var (rows, json) = await WriteGlbAsync(document, _directory, "camera");

        var camera = Assert.Single(json["cameras"]!.AsArray())!.AsObject();
        Assert.Equal("perspective", camera["type"]!.GetValue<string>());
        var perspective = camera["perspective"]!.AsObject();
        Assert.Equal(lens.VerticalFieldOfViewRadians, perspective["yfov"]!.GetValue<double>());
        Assert.Equal(lens.AspectRatio, perspective["aspectRatio"]!.GetValue<double>());
        var znear = perspective["znear"]!.GetValue<double>();
        var zfar = perspective["zfar"]!.GetValue<double>();
        Assert.True(znear > 0 && znear < lens.NearPlane, $"znear {znear} is not scaled to meters");
        Assert.True(Math.Abs(zfar / znear - lens.FarPlane!.Value / lens.NearPlane) <= 1e-9 * (zfar / znear));

        var nodes = json["nodes"]!.AsArray();
        var placed = Enumerable.Range(0, nodes.Count).Where(i => nodes[i]!["camera"] is not null).ToList();
        var node = Assert.Single(placed);
        Assert.Equal(0, nodes[node]!["camera"]!.GetValue<int>());
        var world = GlbWorld(json, node);
        var forward = new NifTestVector3D(-world.M31, -world.M32, -world.M33).Unit();
        var up = new NifTestVector3D(world.M21, world.M22, world.M23).Unit();
        var engine = EngineVectors(QuarterTurnAboutZ, GeneralRotation);
        Assert.True(Deviation(YUp(engine.Direction), forward) <= 1e-5, $"-Z {forward} vs {YUp(engine.Direction)}");
        Assert.True(Deviation(YUp(engine.Up), up) <= 1e-5, $"+Y {up} vs {YUp(engine.Up)}");
        Assert.True(Deviation(YUp(engine.Right).Negate(), forward) > 0.5,
            "control: the camera's -Z also follows the engine's -right, so the pin cannot discriminate");

        Assert.Contains(rows, row => row.Target == new SceneElementRef(SceneElementKind.Camera, 0) &&
                                     row.FeatureId == "camera/lens" && row.Outcome == ModelFidelityOutcome.Converted);
        Assert.Contains(rows, row => row.Target == new SceneElementRef(SceneElementKind.Node, 1) &&
                                     row.FeatureId == "camera/binding" && row.Outcome == ModelFidelityOutcome.Exact);
    }

    /// <summary>
    ///     The Blender package holds the camera: a declaration with the document's lens doubles, a native perspective
    ///     recipe (lens 12 / tan(yfov / 2) on the 24 mm vertical sensor), the camera node's index, the declaration and
    ///     projection rows, and a package version at least <see cref="BlenderPackageManifest.CameraPackageVersion" />.
    ///     Control: the same document without its camera plans a package below the camera rung with no camera list, so the
    ///     camera is what raises the version.
    /// </summary>
    [Fact]
    public async Task BlenderPackage_CarriesTheCamera()
    {
        var document = Read(CameraFile(new NifTestCameraBlock(), name: "Camera01"), Fnv()).Document;
        var lens = document.Cameras[0].Perspective!;

        var (rows, manifest) = await WritePackageAsync(document, _directory, "camera");

        Assert.True(manifest.GetProperty("packageVersion").GetInt32() >= BlenderPackageManifest.CameraPackageVersion);
        var camera = Assert.Single(manifest.GetProperty("cameras").EnumerateArray().ToList());
        Assert.Equal("Camera01", camera.GetProperty("name").GetString());
        Assert.Equal(lens.VerticalFieldOfViewRadians,
            camera.GetProperty("perspective").GetProperty("verticalFieldOfViewRadians").GetDouble());
        var native = camera.GetProperty("native");
        Assert.Equal("PERSP", native.GetProperty("type").GetString());
        var expectedLens = 12 / Math.Tan(lens.VerticalFieldOfViewRadians / 2);
        Assert.True(Math.Abs(native.GetProperty("lensMillimeters").GetDouble() - expectedLens) <= 1e-9 * expectedLens);
        Assert.Equal(0, manifest.GetProperty("nodes")[1].GetProperty("camera").GetInt32());
        Assert.False(manifest.GetProperty("nodes")[0].TryGetProperty("camera", out var rootCamera) &&
                     rootCamera.ValueKind != JsonValueKind.Null);
        Assert.Contains(rows, row => row.Target == new SceneElementRef(SceneElementKind.Camera, 0) &&
                                     row.FeatureId == "declaration" && row.Outcome == ModelFidelityOutcome.Metadata);
        Assert.Contains(rows, row => row.Target == new SceneElementRef(SceneElementKind.Camera, 0) &&
                                     row.FeatureId == "projection" && row.Outcome == ModelFidelityOutcome.Converted);

        var (_, control) = await WritePackageAsync(WithoutCameras(document), _directory, "control");
        Assert.True(control.GetProperty("packageVersion").GetInt32() < BlenderPackageManifest.CameraPackageVersion);
        Assert.False(control.TryGetProperty("cameras", out var cameras) && cameras.ValueKind == JsonValueKind.Array);
    }

    /// <summary>The app options of an FNV read (the game's units, ReverseEngineered).</summary>
    private static Dictionary<string, string> Fnv()
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.GameOption] = "fnv"
        };
    }

    /// <summary>A source-frame (+Z up) direction in the GLB's +Y-up frame: (x, y, z) to (x, z, -y).</summary>
    private static NifTestVector3D YUp(NifTestVector3D v)
    {
        return new NifTestVector3D(v.X, v.Z, -v.Y);
    }

    /// <summary>The document with no camera table and no camera on any node (native rows dropped with it).</summary>
    private static ModelDocument WithoutCameras(ModelDocument document)
    {
        var nodes = document.Nodes.Select(static node => node.LocalTrs is { } trs
            ? new SceneNode(node.Name, trs, node.Children, node.MeshIndex, node.ExtrasJson, node.SkinIndex)
            {
                Role = node.Role
            }
            : new SceneNode(node.Name, node.LocalTransform, node.Children, node.MeshIndex, node.ExtrasJson,
                node.SkinIndex)
            {
                Role = node.Role
            }).ToList();
        return new ModelDocument(document.SourceFormat, document.Name, document.Scenes, nodes, document.Meshes,
            document.Materials, document.Images, document.Samplers, document.Animations, units: document.Units,
            sourceBasis: document.SourceBasis, layerSets: document.LayerSets);
    }
}
