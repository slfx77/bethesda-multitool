using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Tests.Core.Modeling.Nif;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Tiny NetImmerse 4.0.0.2 files (Morrowind) for the scene builder tests, laid out through the existing K8 stream
///     writer (<see cref="NifK8Stream" />, <see cref="NifK8MorrowindFixtures" />: header, inline type names, the
///     4.0.0.2 geometry and skin bodies) with an object writer of its own that stores a rotation and a scale. A stored
///     rotation is the column-vector matrix, row by row, as Morrowind's files store it.
/// </summary>
internal sealed class MorrowindNif4002Fixture
{
    /// <summary>The identity rotation.</summary>
    internal static readonly float[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    /// <summary>
    ///     A quarter turn about Z, as stored: column-vector rows (0, -1, 0), (1, 0, 0), (0, 0, 1); X goes to Y.
    /// </summary>
    internal static readonly float[] QuarterTurnZ = [0, -1, 0, 1, 0, 0, 0, 0, 1];

    /// <summary>
    ///     A quarter turn about Y, as stored: column-vector rows (0, 0, 1), (0, 1, 0), (-1, 0, 0); X goes to -Z and Z
    ///     to X. It does not commute with <see cref="QuarterTurnZ" />.
    /// </summary>
    internal static readonly float[] QuarterTurnY = [0, 0, 1, 0, 1, 0, -1, 0, 0];

    /// <summary>
    ///     The turned shape's own translation: with <see cref="QuarterTurnY" /> corner 0 lies at (3, 2, -1) in the
    ///     part, off the mirror plane, so an X mirror on either side of the shape's own transform is seen.
    /// </summary>
    internal static readonly Vector3 TurnedShapeTranslation = new(3, 2, 0);

    /// <summary>Every fixture triangle's corners; corner 0 is (1, 0, 0).</summary>
    internal static readonly Vector3[] Positions = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];

    /// <summary>The fixture triangle as stored.</summary>
    internal static readonly ushort[] Triangle = [0, 1, 2];

    private static readonly Vector3[] Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ];

    private readonly NifK8Stream _stream = new();
    private readonly Dictionary<int, NodeSpec> _nodes = [];
    private readonly Dictionary<int, ShapeSpec> _shapes = [];

    /// <summary>
    ///     The test skeleton: "base_anim.NIF" (identity) > "Bip01" (0, 0, <paramref name="bip01Height" />) > "Chest" at
    ///     the origin, "Head" (0, 0, 5), "Bip01 L Forearm" (5, 0, 0) > "Left Forearm" (1, 0, 0; a quarter turn about Z;
    ///     scale 2) holding the placeholder shape "Tri Left Forearm", and "Shield Bone" (0, 3, 0; a quarter turn; scale
    ///     2); "Bip01 R Forearm" (-5, 0, 0) > "Right Forearm" (-1, 0, 0; a quarter turn; scale 2). No "Tail" node.
    /// </summary>
    internal static byte[] Skeleton(float bip01Height = 10f)
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("base_anim.NIF");
        var bip01 = nif.Node("Bip01", new Vector3(0, 0, bip01Height));
        var chest = nif.Node("Chest");
        var head = nif.Node("Head", new Vector3(0, 0, 5));
        var leftArm = nif.Node("Bip01 L Forearm", new Vector3(5, 0, 0));
        var left = nif.Node("Left Forearm", new Vector3(1, 0, 0), QuarterTurnZ, 2f);
        var placeholder = nif.Shape("Tri Left Forearm");
        var shield = nif.Node("Shield Bone", new Vector3(0, 3, 0), QuarterTurnZ, 2f);
        var rightArm = nif.Node("Bip01 R Forearm", new Vector3(-5, 0, 0));
        var right = nif.Node("Right Forearm", new Vector3(-1, 0, 0), QuarterTurnZ, 2f);
        nif.Attach(root, bip01);
        nif.Attach(bip01, chest, head, leftArm, rightArm);
        nif.Attach(leftArm, left, shield);
        nif.Attach(left, placeholder);
        nif.Attach(rightArm, right);
        return nif.Build(root);
    }

    /// <summary>A rigid part: a root node "Root" at (0, 0, 3) holding the unskinned triangle "B_X_Part".</summary>
    internal static byte[] RigidPart()
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root", new Vector3(0, 0, 3));
        nif.Attach(root, nif.Shape("B_X_Part"));
        return nif.Build(root);
    }

    /// <summary>A rigid part whose root is the triangle itself, "B_X_Root", stored at (0, 2, 0).</summary>
    internal static byte[] RootShapePart()
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Shape("B_X_Root", new Vector3(0, 2, 0));
        return nif.Build(root);
    }

    /// <summary>
    ///     A rigid part whose root is a node "Root" at (0, 0, 3), turned a quarter about Z, with the stored scale
    ///     <paramref name="rootScale" />, holding the triangle "B_X_Turned" with a transform of its own: a quarter
    ///     turn about Y and <see cref="TurnedShapeTranslation" />.
    /// </summary>
    internal static byte[] TurnedShapeUnderRootPart(float rootScale)
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root", new Vector3(0, 0, 3), QuarterTurnZ, rootScale);
        nif.Attach(root, nif.Shape("B_X_Turned", TurnedShapeTranslation, rotation: QuarterTurnY));
        return nif.Build(root);
    }

    /// <summary>
    ///     A rigid part whose root is the triangle itself, "B_X_TurnedRoot", with a transform of its own: a quarter
    ///     turn about Y and <see cref="TurnedShapeTranslation" />.
    /// </summary>
    internal static byte[] TurnedRootShapePart()
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Shape("B_X_TurnedRoot", TurnedShapeTranslation, rotation: QuarterTurnY);
        return nif.Build(root);
    }

    /// <summary>
    ///     A skinned part: "Root" > "Bip01" at (0, 0, 99) (the part's own bone, unlike the skeleton's) > the given
    ///     shapes, each skinned on that bone when its flag says so.
    /// </summary>
    internal static byte[] SkinnedPart(params (string Name, bool Skinned)[] shapes)
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root");
        var bip01 = nif.Node("Bip01", new Vector3(0, 0, 99));
        nif.Attach(root, bip01);
        foreach (var (name, skinned) in shapes)
        {
            nif.Attach(bip01, nif.Shape(name, skinBone: skinned ? bip01 : null));
        }

        return nif.Build(root);
    }

    /// <summary>
    ///     A skinned part WITHOUT a "Bip01" object: "Root" (identity) > the bone <paramref name="boneName" /> at
    ///     <paramref name="boneTranslation" /> > the skinned triangle "Tri Chest" on that bone (identity bind).
    /// </summary>
    internal static byte[] SkinnedPartOnBone(string boneName, Vector3 boneTranslation)
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root");
        var bone = nif.Node(boneName, boneTranslation);
        nif.Attach(root, bone);
        nif.Attach(bone, nif.Shape("Tri Chest", skinBone: bone));
        return nif.Build(root);
    }

    /// <summary>A creature model: "Root" holding the unskinned shapes named, at the origin.</summary>
    internal static byte[] Creature(params string[] shapeNames)
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root");
        foreach (var name in shapeNames)
        {
            nif.Attach(root, nif.Shape(name));
        }

        return nif.Build(root);
    }

    /// <summary>Reserves a node; its children are attached later.</summary>
    internal int Node(string name, Vector3 translation = default, float[]? rotation = null, float scale = 1f)
    {
        var index = _stream.Reserve();
        _nodes.Add(index, new NodeSpec(name, translation, rotation ?? Identity, scale, []));
        return index;
    }

    /// <summary>
    ///     Reserves a triangle shape and its data (and, skinned, its skin instance and data on one bone), with its own
    ///     stored rotation (<paramref name="rotation" />, the identity when null).
    /// </summary>
    internal int Shape(string name, Vector3 translation = default, int? skinBone = null, float[]? rotation = null)
    {
        var index = _stream.Reserve();
        var data = _stream.Add("NiTriShapeData", writer => NifK8MorrowindFixtures.TriShapeData(writer, Positions,
            Normals, null, [NifK8MorrowindFixtures.Uv0], Triangle));
        var instance = -1;
        if (skinBone is { } bone)
        {
            instance = _stream.Reserve();
            var skinData = _stream.Add("NiSkinData", writer => NifK8MorrowindFixtures.SkinData(writer,
                [(Vector3.Zero, new (ushort, float)[] { (0, 1f), (1, 1f), (2, 1f) })]));
            _shapes.Add(index, new ShapeSpec(name, translation, rotation ?? Identity, data, instance, skinData, bone));
        }
        else
        {
            _shapes.Add(index, new ShapeSpec(name, translation, rotation ?? Identity, data, instance, -1, -1));
        }

        return index;
    }

    /// <summary>Appends children to a node, in stored order.</summary>
    internal void Attach(int parent, params int[] children)
    {
        _nodes[parent].Children.AddRange(children);
    }

    /// <summary>The whole file with <paramref name="root" /> as its one root.</summary>
    internal byte[] Build(int root)
    {
        foreach (var (index, node) in _nodes)
        {
            _stream.Set(index, "NiNode", writer =>
            {
                AvObject(writer, node.Name, node.Translation, node.Rotation, node.Scale, 12);
                writer.Write((uint)node.Children.Count);
                foreach (var child in node.Children)
                {
                    writer.Write(child);
                }

                writer.Write(0u); // Num Effects
            });
        }

        foreach (var (index, shape) in _shapes)
        {
            _stream.Set(index, "NiTriShape", writer =>
            {
                AvObject(writer, shape.Name, shape.Translation, shape.Rotation, 1f, 4);
                writer.Write(shape.Data);
                writer.Write(shape.Instance);
            });
            if (shape.Instance >= 0)
            {
                _stream.Set(shape.Instance, "NiSkinInstance",
                    writer => NifK8MorrowindFixtures.SkinInstance(writer, shape.SkinData, root, [shape.Bone]));
            }
        }

        return _stream.Build(root);
    }

    /// <summary>
    ///     NiAVObject at 4.0.0.2 with a stored rotation and scale: NiObjectNET, Flags, Translation, Rotation (nine
    ///     floats), Scale, Velocity, no properties and no bounding volume.
    /// </summary>
    private static void AvObject(BinaryWriter writer, string name, Vector3 translation, float[] rotation, float scale,
        ushort flags)
    {
        NifK8MorrowindFixtures.ObjectNet(writer, name);
        writer.Write(flags);
        writer.Write(translation.X);
        writer.Write(translation.Y);
        writer.Write(translation.Z);
        foreach (var value in rotation)
        {
            writer.Write(value);
        }

        writer.Write(scale);
        writer.Write(0f); // Velocity
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0u); // Num Properties
        writer.Write(0u); // Has Bounding Volume
    }

    private sealed record NodeSpec(string Name, Vector3 Translation, float[] Rotation, float Scale, List<int> Children);

    private sealed record ShapeSpec(
        string Name,
        Vector3 Translation,
        float[] Rotation,
        int Data,
        int Instance,
        int SkinData,
        int Bone);
}

/// <summary>A temporary folder of loose files under "meshes", opened as the mesh archives of a test.</summary>
internal sealed class MorrowindMeshFolder : IDisposable
{
    /// <summary>The folder's root (it holds "meshes").</summary>
    internal string Directory { get; } =
        Path.Combine(Path.GetTempPath(), "bmt-mw-actors-view-" + Guid.NewGuid().ToString("N"));

    /// <summary>Writes a file at its data-relative path ("meshes\b\x.nif").</summary>
    internal void Write(string dataPath, byte[] bytes)
    {
        var path = Path.Combine(Directory, dataPath.Replace('\\', Path.DirectorySeparatorChar));
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The folder as a loose mount; the caller disposes the set.</summary>
    internal MeshArchiveSet Open()
    {
        System.IO.Directory.CreateDirectory(Path.Combine(Directory, "meshes"));
        return MeshArchiveSet.Open(AssetSourcePlan.FromPaths([Directory]));
    }

    /// <summary>Deletes the folder.</summary>
    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory))
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }
}
