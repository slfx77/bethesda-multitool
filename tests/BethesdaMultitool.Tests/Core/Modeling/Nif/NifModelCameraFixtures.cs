using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Blender.Package;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelAnimationReaderTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Fixtures and independent arithmetic for the cut-2 camera tests: 20.2.0.7 files holding an NiCamera
///     (<see cref="NifTestCameraBlock" />, written from nif.xml), with a BSFrustumFOVController chain or an
///     NiTransformController on the camera; the engine's camera vectors computed from the stored floats alone (columns 0,
///     1 and 2 of the composed world rotation, TestOutput/cut2-nif-cameras-20261002/re/read-a.md and read-b.md); the
///     document camera's world axes composed from the document nodes; and the two writers' outputs (the GLB's JSON chunk
///     and the Blender package manifest), never through the reader's own helpers.
/// </summary>
internal static class NifModelCameraFixtures
{
    /// <summary>A quarter turn about Z, rows in file order (x to y): a root frame that is not the identity.</summary>
    public static readonly float[] QuarterTurnAboutZ = [0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     A proper rotation with no zero element (rows in file order): about (1, 2, 3)/sqrt(14) by 50 degrees, rounded once
    ///     to float. Orthonormal within the TRS tolerance, so the camera node stays a TRS node.
    /// </summary>
    public static readonly float[] GeneralRotation = General();

    /// <summary>The engine SceneGraph camera frame (+Y forward, +Z up): rows (0, 0, 1), (1, 0, 0), (0, 1, 0).</summary>
    public static readonly float[] YForwardBasis = [0f, 0f, 1f, 1f, 0f, 0f, 0f, 1f, 0f];

    /// <summary>
    ///     0 NiNode "Root" (rotation <paramref name="rootRotation" />, children [1]); 1 the NiCamera. With
    ///     <paramref name="cameraIsRoot" /> the footer lists both blocks as roots, as <c>vatscameras/stationary.nif</c> does.
    /// </summary>
    public static byte[] CameraFile(NifTestCameraBlock camera, float[]? rootRotation = null, string? name = null,
        bool cameraIsRoot = false, bool bigEndian = false, uint bs = Bs)
    {
        var builder = new NifTestFileBuilder(bigEndian, bs);
        var root = builder.AddString("Root");
        var cameraName = name is null ? -1 : builder.AddString(name);
        NifModelTestSupport.AddNode(builder, root, [1], rotation: rootRotation);
        builder.AddBlock("NiCamera", w => (camera with { Name = cameraName }).Write(w, bs));
        if (cameraIsRoot)
        {
            builder.WithRoot(0).WithRoot(1);
        }

        return builder.Build();
    }

    /// <summary>
    ///     0 NiNode "Root" [1]; 1 the NiCamera, controlled by 2; 2 an active CLAMP BSFrustumFOVController targeting
    ///     <paramref name="target" /> through 3; 3 NiFloatInterpolator (Value -FLT_MAX, the use-the-data sentinel) over 4;
    ///     4 NiFloatData with the LINEAR keys (0, Right) and (1, 2 Right). With <paramref name="sequence" /> also 5
    ///     NiControllerManager on the root listing 6, an NiControllerSequence whose one controlled block names interpolator
    ///     3 with the controller type "BSFrustumFOVController" (so 3 and 4 are no longer reached only from the controller).
    /// </summary>
    public static byte[] WithFieldOfView(NifTestCameraBlock camera, int target = 1, bool sequence = false)
    {
        var builder = new NifTestFileBuilder(false, Bs);
        var root = builder.AddString("Root");
        var cameraName = builder.AddString("Camera01");
        var right = camera.Frustum[1];
        Add(builder, 0, "NiNode", Node(root, [1], sequence ? 5 : -1));
        Add(builder, 1, "NiCamera", w => (camera with { Name = cameraName, Controller = 2 }).Write(w, Bs));
        Add(builder, 2, "BSFrustumFOVController", w =>
        {
            TimeController(w, -1, (ushort)(Active | ClampCycle), 1f, 0f, 0f, 1f, target);
            w.Ref(3);
        });
        Add(builder, 3, "NiFloatInterpolator", w => w.F32(float.MinValue).Ref(4));
        Add(builder, 4, "NiFloatData", w => w.U32(2).U32(1).F32s(0f, right).F32s(1f, 2 * right));
        if (sequence)
        {
            var idle = builder.AddString("Idle");
            var fov = builder.AddString("BSFrustumFOVController");
            Add(builder, 5, "NiControllerManager", Manager(0, [6], -1));
            Add(builder, 6, "NiControllerSequence",
                Sequence(idle, [Controlled(3, cameraName, fov)], manager: 5));
        }

        return builder.Build();
    }

    /// <summary>
    ///     0 NiNode "Root" [1]; 1 the NiCamera, controlled by 2; 2 an active CLAMP NiTransformController on the camera
    ///     through 3; 3 NiTransformInterpolator over 4. With <paramref name="rotationKeys" /> the interpolator stores the
    ///     identity rotation and the data two LINEAR rotation keys (the camera's rotation is driven); without, the static
    ///     rotation and scale are #INV_FLT# (not driven) and the data holds only two LINEAR translation keys.
    /// </summary>
    public static byte[] WithTransformController(NifTestCameraBlock camera, bool rotationKeys)
    {
        var builder = new NifTestFileBuilder(false, Bs);
        var root = builder.AddString("Root");
        Add(builder, 0, "NiNode", Node(root, [1]));
        Add(builder, 1, "NiCamera", w => (camera with { Controller = 2 }).Write(w, Bs));
        Add(builder, 2, "NiTransformController", TransformControllerBlock(1, 3, (ushort)(Active | ClampCycle)));
        Add(builder, 3, "NiTransformInterpolator", w =>
        {
            w.F32s(0f, 0f, 0f);
            if (rotationKeys)
            {
                w.F32s(1f, 0f, 0f, 0f).F32(1f);
            }
            else
            {
                w.F32s(float.MinValue, float.MinValue, float.MinValue, float.MinValue).F32(float.MinValue);
            }

            w.Ref(4);
        });
        Add(builder, 4, "NiTransformData", rotationKeys
            ? TransformData(LinearRotation((0f, 1f, 0f, 0f, 0f), (1f, 0.70710677f, 0f, 0f, 0.70710677f)))
            : TransformData(NoRotation, (0f, 0f, 0f, 0f), (1f, 10f, 0f, 0f)));
        return builder.Build();
    }

    /// <summary>The engine's world camera vectors (view direction, up, right): columns 0, 1, 2 of Rparent Rcamera, in double.</summary>
    public static (NifTestVector3D Direction, NifTestVector3D Up, NifTestVector3D Right) EngineVectors(float[]? parentRotation,
        float[] cameraRotation)
    {
        var parent = parentRotation ?? NifTestBlockLayouts.Identity;
        var world = new double[9];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                double sum = 0;
                for (var k = 0; k < 3; k++)
                {
                    sum += (double)parent[i * 3 + k] * cameraRotation[k * 3 + j];
                }

                world[i * 3 + j] = sum;
            }
        }

        return (Column(world, 0), Column(world, 1), Column(world, 2));
    }

    /// <summary>
    ///     A document camera node's world axes in the source frame: the node's local matrices composed up its parent chain
    ///     (row vectors, world = local times parent world), then the camera's forward (-Z), up (+Y) and right (+X) as the
    ///     normalized rows 2 (negated), 1 and 0.
    /// </summary>
    public static (NifTestVector3D Forward, NifTestVector3D Up, NifTestVector3D Right) DocumentAxes(ModelDocument document, int node,
        Func<int, Matrix4x4>? local = null)
    {
        var parents = new int[document.Nodes.Count];
        Array.Fill(parents, -1);
        for (var index = 0; index < document.Nodes.Count; index++)
        {
            foreach (var child in document.Nodes[index].Children)
            {
                parents[child] = index;
            }
        }

        local ??= index => document.Nodes[index].LocalTransform;
        var world = local(node);
        for (var parent = parents[node]; parent >= 0; parent = parents[parent])
        {
            world *= local(parent);
        }

        return (Row(world, 2).Negate().Unit(), Row(world, 1).Unit(), Row(world, 0).Unit());
    }

    /// <summary>The largest component difference between two unit vectors.</summary>
    public static double Deviation(NifTestVector3D expected, NifTestVector3D actual)
    {
        return Math.Max(Math.Abs(expected.X - actual.X), Math.Max(Math.Abs(expected.Y - actual.Y),
            Math.Abs(expected.Z - actual.Z)));
    }

    /// <summary>The <c>bmt.nif.camera</c> row payload of one camera.</summary>
    public static JsonObject CameraRow(ModelDocument document, int camera)
    {
        var row = NifModelTestSupport.Rows(document, NifModelCameraReader.Kind)
            .Single(r => r.Target == new SceneElementRef(SceneElementKind.Camera, camera));
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }

    /// <summary>
    ///     Plans the document with Shared's GLB writer, writes it into <paramref name="directory" /> and returns the plan's
    ///     fidelity rows with the written file's JSON chunk (GLB 2.0: a 12-byte header, then the JSON chunk's u32 length, its
    ///     'JSON' type and its text).
    /// </summary>
    public static async Task<(IReadOnlyList<ModelFidelityRow> Rows, JsonObject Json)> WriteGlbAsync(
        ModelDocument document, string directory, string name)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(), cancellationToken);
        var plan = writer.Plan(document, environment, new ModelConvertOptions("glb"), cancellationToken);
        var path = Path.Combine(directory, name + ".glb");
        await writer.WriteAsync(new ModelWriteRequest(plan, path), cancellationToken);
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        Assert.Equal(0x46546C67u, BitConverter.ToUInt32(bytes, 0));
        var length = BitConverter.ToInt32(bytes, 12);
        Assert.Equal(0x4E4F534Au, BitConverter.ToUInt32(bytes, 16));
        return (plan.Fidelity.Rows, JsonNode.Parse(Encoding.UTF8.GetString(bytes, 20, length))!.AsObject());
    }

    /// <summary>
    ///     Plans the document with Shared's Blender writer through its package-only preflight (no Blender is located or
    ///     run), writes the package into <paramref name="directory" /> and returns the plan's fidelity rows with a copy of
    ///     the package manifest.
    /// </summary>
    public static async Task<(IReadOnlyList<ModelFidelityRow> Rows, JsonElement Manifest)> WritePackageAsync(
        ModelDocument document, string directory, string name)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var writer = new ModelBlendWriter(new ExternalToolSettings(Path.Combine(directory, "blender-settings-unused.json")));
        var environment = ModelBlendWriter.PreflightPackage(new Dictionary<string, string>(StringComparer.Ordinal),
            cancellationToken);
        var plan = writer.Plan(document, environment, new ModelConvertOptions(writer.Format), cancellationToken);
        var path = Path.Combine(directory, name + ".zip");
        await ModelBlendWriter.WritePackageAsync(plan, path, cancellationToken);
        using var archive = ZipFile.OpenRead(path);
        await using var manifest = archive.GetEntry(BlenderPackageWriter.ManifestEntryName)!.Open();
        using var json = await JsonDocument.ParseAsync(manifest, cancellationToken: cancellationToken);
        return (plan.Fidelity.Rows, json.RootElement.Clone());
    }

    /// <summary>
    ///     The world rotation of a GLB node (its own TRS composed up the node hierarchy of the JSON chunk), as a row-vector
    ///     matrix: the node and every ancestor contribute their translation, rotation and scale or their matrix.
    /// </summary>
    public static Matrix4x4 GlbWorld(JsonObject json, int node)
    {
        var nodes = json["nodes"]!.AsArray();
        var parents = new int[nodes.Count];
        Array.Fill(parents, -1);
        for (var index = 0; index < nodes.Count; index++)
        {
            if (nodes[index]!["children"] is JsonArray children)
            {
                foreach (var child in children)
                {
                    parents[child!.GetValue<int>()] = index;
                }
            }
        }

        var world = GlbLocal(nodes[node]!.AsObject());
        for (var parent = parents[node]; parent >= 0; parent = parents[parent])
        {
            world *= GlbLocal(nodes[parent]!.AsObject());
        }

        return world;
    }

    private static Matrix4x4 GlbLocal(JsonObject node)
    {
        if (node["matrix"] is JsonArray m)
        {
            // glTF matrices are column-major for column vectors; read in order they are the row-vector matrix.
            return new Matrix4x4(
                F(m[0]), F(m[1]), F(m[2]), F(m[3]), F(m[4]), F(m[5]), F(m[6]), F(m[7]),
                F(m[8]), F(m[9]), F(m[10]), F(m[11]), F(m[12]), F(m[13]), F(m[14]), F(m[15]));
        }

        var t = node["translation"] is JsonArray translation
            ? new Vector3(F(translation[0]), F(translation[1]), F(translation[2]))
            : Vector3.Zero;
        var r = node["rotation"] is JsonArray rotation
            ? new Quaternion(F(rotation[0]), F(rotation[1]), F(rotation[2]), F(rotation[3]))
            : Quaternion.Identity;
        var s = node["scale"] is JsonArray scale ? new Vector3(F(scale[0]), F(scale[1]), F(scale[2])) : Vector3.One;
        return Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(r) * Matrix4x4.CreateTranslation(t);
    }

    private static float F(JsonNode? value)
    {
        return (float)value!.GetValue<double>();
    }

    private static NifTestVector3D Column(double[] m, int column)
    {
        return new NifTestVector3D(m[column], m[3 + column], m[6 + column]).Unit();
    }

    private static NifTestVector3D Row(Matrix4x4 m, int row)
    {
        return row switch
        {
            0 => new NifTestVector3D(m.M11, m.M12, m.M13),
            1 => new NifTestVector3D(m.M21, m.M22, m.M23),
            _ => new NifTestVector3D(m.M31, m.M32, m.M33)
        };
    }

    private static float[] General()
    {
        var axis = Vector3.Normalize(new Vector3(1f, 2f, 3f));
        var rotation = Matrix4x4.CreateFromAxisAngle(axis, 50f * MathF.PI / 180f);

        // Row-vector to column-vector: the stored rows are the transpose of the System.Numerics matrix.
        return
        [
            rotation.M11, rotation.M21, rotation.M31,
            rotation.M12, rotation.M22, rotation.M32,
            rotation.M13, rotation.M23, rotation.M33
        ];
    }
}
