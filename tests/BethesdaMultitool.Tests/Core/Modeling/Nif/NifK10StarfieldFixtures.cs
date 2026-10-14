using System.Text;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Starfield (20.2.0.7, user 12, BS 172, 173 or 175, little-endian) scenes for the cut-2 package K10
///     reader tests, with the external <c>.mesh</c> files they name. Every body is transcribed from nif.xml at the
///     Starfield BS versions without NifSchema, so the reader is never compared with its own decoder: the
///     BSStreamHeader (Author, the uint Unknown Int, Export Script, the ExportDataSF Unknown Data:
///     <see cref="NifTestFileBuilder" />); NiNode and BSFaceGenNiNode without Num Effects (BSFaceGenNiNode adds a
///     ushort); NiAVObject without the Properties list; BSGeometry (NiObjectNET, NiAVObject, Bounding Sphere, Bounding
///     Box, Skin, Shader Property and Alpha Property links, then four BSMeshArray slots: a Has Mesh byte and, when it
///     is 1, Indices Size, Num Verts, Flags and a SizedString Mesh Path, the NiAVObject Flags bit 512 being clear);
///     NiIntegerExtraData (Name, Integer Data); BSLightingShaderProperty (NiObjectNET, then the Fallout 76-layout
///     Shader Property Data with the BS 170+ fields only when the Name holds no string); NiAlphaProperty;
///     BSSkin::Instance and BSSkin::BoneData; and BSWeakReferenceNode (its Form ID only from BS 173, its unknown
///     structs only from BS 175). Each fixture is mirrored byte for byte by
///     <c>TestOutput/cut2-k10-starfield-nif-reader-20261013/scratch/k10_fixture_mirror.py</c>, which walks it with the
///     independent nif.xml interpreter (receipts/k10-fixture-mirror.txt).
/// </summary>
internal static class NifK10StarfieldFixtures
{
    /// <summary>The Starfield BS version the fixtures default to (the Starfield - Meshes01 key).</summary>
    public const uint BsVersion = 173;

    /// <summary>The block index of the shape in <see cref="Scene" />.</summary>
    public const int ShapeBlock = 1;

    /// <summary>The block index of the MaterialID extra data in <see cref="Scene" />.</summary>
    public const int MaterialIdBlock = 2;

    /// <summary>The block index of the shader in <see cref="Scene" />.</summary>
    public const int ShaderBlock = 3;

    /// <summary>The block index of the NiAlphaProperty in <see cref="Scene" /> when it stores one.</summary>
    public const int AlphaBlock = 4;

    /// <summary>The block index of the BSSkin::Instance in <see cref="SkinnedScene" />.</summary>
    public const int SkinInstanceBlock = 2;

    /// <summary>The block index of the BSSkin::BoneData in <see cref="SkinnedScene" />.</summary>
    public const int BoneDataBlock = 3;

    /// <summary>The slot-0 Mesh Path of <see cref="Scene" /> (the bare hash\hash form of most retail slots).</summary>
    public const string MeshPath = @"0123456789abcdef0123\fedcba9876543210fedc";

    /// <summary>The virtual path <see cref="MeshPath" /> names (geometries\ prefixed, .mesh appended).</summary>
    public const string MeshVirtualPath = "geometries/0123456789abcdef0123/fedcba9876543210fedc.mesh";

    /// <summary>A slot-1 Mesh Path (another hash pair).</summary>
    public const string LodPath = @"1111111111aaaaaaaaaa\2222222222bbbbbbbbbb";

    /// <summary>The rooted form the FaceGen slots store (the 16,591 retail FaceGen slots).</summary>
    public const string RootedMeshPath = @"Geometries\0123456789abcdef0123\fedcba9876543210fedc.mesh";

    /// <summary>The shader Name <see cref="Scene" /> stores by default (a .mat path).</summary>
    public const string MaterialName = @"Materials\K10\Quad.mat";

    /// <summary>The MaterialID value the fixtures store (retail: the CRC-32 of the Name; any value here).</summary>
    public const uint MaterialIdValue = 0x12345678;

    /// <summary>The Bounding Box every fixture shape stores: center (0.5, 0.5, 0), half-extents (2, 2, 0).</summary>
    public static readonly float[] BoundingBox = [0.5f, 0.5f, 0f, 2f, 2f, 0f];

    /// <summary>The identity rotation, row-major.</summary>
    public static readonly float[] Identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     The quad every fixture names (<see cref="StarfieldMeshTestBuilder.Quad" />: four vertices, six indices,
    ///     scale 4, the meshlet tail), optionally with UV1, colors and two weight slots.
    /// </summary>
    public static byte[] Quad(bool extras = false)
    {
        var mesh = StarfieldMeshTestBuilder.Quad();
        if (extras)
        {
            mesh.Uv1 = [(0x3800, 0x3800), (0x3800, 0x3800), (0x3800, 0x3800), (0x3800, 0x3800)];
            mesh.Colors = [(1, 2, 3, 255), (4, 5, 6, 255), (7, 8, 9, 128), (10, 11, 12, 0)];
            mesh.WeightsPerVertex = 2;
            mesh.Weights = [(0, 65535), (1, 0), (1, 40000), (0, 25535), (0, 65535), (1, 0), (1, 65535), (0, 0)];
        }

        return mesh.Build();
    }

    /// <summary>
    ///     A static scene: 0 <paramref name="rootType" /> "Root" [1] translated by (1, 2, 3); 1 BSGeometry "Shape"
    ///     (NiAVObject Flags <paramref name="flags" />, extra data [2], shader 3, alpha 4 when
    ///     <paramref name="alpha" />) whose slots name <paramref name="slotPaths" /> (default: slot 0
    ///     <see cref="MeshPath" /> alone) with Indices Size and Num Verts <paramref name="declared" /> (default 6 and
    ///     4, the quad's); 2 NiIntegerExtraData "MaterialID"; 3 BSLightingShaderProperty named
    ///     <paramref name="shaderName" /> (null: no string, "": an empty string; either stores the Shader Property
    ///     Data); 4 NiAlphaProperty (blend, threshold 128).
    /// </summary>
    public static byte[] Scene(uint bsVersion = BsVersion, string? shaderName = MaterialName, string?[]? slotPaths = null,
        (uint Indices, uint Vertices)? declared = null, bool alpha = false, uint flags = 0x0E,
        string rootType = "NiNode")
    {
        slotPaths ??= [MeshPath, null, null, null];
        var counts = declared ?? (6u, 4u);
        var builder = new NifTestFileBuilder(false, bsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var materialId = builder.AddString("MaterialID");
        var shader = shaderName is null ? -1 : builder.AddString(shaderName);
        builder.AddBlock(rootType, w => Node(w, root, [ShapeBlock], (1f, 2f, 3f), rootType == "BSFaceGenNiNode"));
        builder.AddBlock("BSGeometry",
            w => Geometry(w, name, [MaterialIdBlock], flags, -1, ShaderBlock, alpha ? AlphaBlock : -1, slotPaths,
                counts));
        builder.AddBlock("NiIntegerExtraData", w => w.StringIndex(materialId).U32(MaterialIdValue));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, shader, shaderName));
        if (alpha)
        {
            builder.AddBlock("NiAlphaProperty", w => NifTestBlockLayouts.AlphaProperty(w, 0x00ED, 128));
        }

        return builder.Build();
    }

    /// <summary>
    ///     <see cref="Scene" /> with the NiAVObject Flags bit 512 set (0x20E) and slot 0 storing the quad inline as
    ///     BSMeshData (nif.xml: the BSMeshArray arg selects Mesh Data over Mesh Path; its fields are the <c>.mesh</c>
    ///     layout), as only the four BS 170 editor primitives store it in retail.
    /// </summary>
    public static byte[] InlineScene()
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var materialId = builder.AddString("MaterialID");
        var shader = builder.AddString(MaterialName);
        var mesh = Quad();
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (1f, 2f, 3f), false));
        builder.AddBlock("BSGeometry", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, name, [MaterialIdBlock]);
            AvObject(w, 0x20E, (0f, 0f, 0f));
            w.F32s(0.5f, 0.5f, 0f, 3f);
            w.F32s(BoundingBox);
            w.Ref(-1).Ref(ShaderBlock).Ref(-1);
            w.U8(1).U32(6).U32(4).U32(64).Bytes(mesh);
            w.U8(0).U8(0).U8(0);
        });
        builder.AddBlock("NiIntegerExtraData", w => w.StringIndex(materialId).U32(MaterialIdValue));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, shader, MaterialName));
        return builder.Build();
    }

    /// <summary>
    ///     Three shapes for the placeholder-key rule: 0 NiNode "Root" [1, 3, 5]; 1 BSGeometry "A" (shader 2); 2
    ///     BSLightingShaderProperty named <see cref="MaterialName" />; 3 BSGeometry "B" (shader 4); 4 a second
    ///     BSLightingShaderProperty block with the same Name; 5 BSGeometry "C" (shader 6); 6 BSLightingShaderProperty
    ///     with an empty Name (it stores its data). Every shape names <see cref="MeshPath" />.
    /// </summary>
    public static byte[] SharedMaterialScene()
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var a = builder.AddString("A");
        var b = builder.AddString("B");
        var c = builder.AddString("C");
        var material = builder.AddString(MaterialName);
        var empty = builder.AddString("");
        string?[] slots = [MeshPath, null, null, null];
        builder.AddBlock("NiNode", w => Node(w, root, [1, 3, 5], (0f, 0f, 0f), false));
        builder.AddBlock("BSGeometry", w => Geometry(w, a, [], 0x0E, -1, 2, -1, slots, (6u, 4u)));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, material, MaterialName));
        builder.AddBlock("BSGeometry", w => Geometry(w, b, [], 0x0E, -1, 4, -1, slots, (6u, 4u)));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, material, MaterialName));
        builder.AddBlock("BSGeometry", w => Geometry(w, c, [], 0x0E, -1, 6, -1, slots, (6u, 4u)));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, empty, ""));
        return builder.Build();
    }

    /// <summary>
    ///     A skinned scene: 0 NiNode "Root" [1]; 1 BSGeometry "Body" (skin 2, shader 4) naming <see cref="MeshPath" />;
    ///     2 BSSkin::Instance (Skeleton Root 0, Data 3, Bones <paramref name="bones" />, no Scales); 3 BSSkin::BoneData
    ///     (one identity transform per bone, Bounding Sphere (0, 0, 0, 4)); 4 BSLightingShaderProperty named
    ///     <see cref="MaterialName" />. Read it with <see cref="Quad" />(true), whose two weight slots per vertex index
    ///     bones 0 and 1.
    /// </summary>
    public static byte[] SkinnedScene(int[] bones)
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var body = builder.AddString("Body");
        var material = builder.AddString(MaterialName);
        builder.AddBlock("NiNode", w => Node(w, root, [1], (0f, 0f, 0f), false));
        builder.AddBlock("BSGeometry",
            w => Geometry(w, body, [], 0x0E, SkinInstanceBlock, 4, -1, [MeshPath, null, null, null], (6u, 4u)));
        builder.AddBlock("BSSkin::Instance", w =>
        {
            w.Ref(0).Ref(BoneDataBlock);
            w.U32((uint)bones.Length);
            foreach (var bone in bones)
            {
                w.Ref(bone);
            }

            w.U32(0);
        });
        builder.AddBlock("BSSkin::BoneData", w =>
        {
            w.U32((uint)bones.Length);
            foreach (var _ in bones)
            {
                w.F32s(0f, 0f, 0f, 4f).F32s(Identity).F32s(0f, 0f, 0f).F32(1f);
            }
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, material, MaterialName));
        return builder.Build();
    }

    /// <summary>
    ///     A weak-reference scene with no geometry (the shape of every retail BS 172 file): 0 BSWeakReferenceNode
    ///     "Refs" with no children and one reference (Form ID 0x0100F00D from BS 173, Resource ID file hash 0x11111111,
    ///     extension "mesh", directory hash 0x22222222, two identity Matrix44 transforms, no material overrides), no
    ///     unknown structs (BS 175: Num Unknown Structs 0), Unknown Int 1 0 and no water references.
    /// </summary>
    public static byte[] WeakReferenceScene(uint bsVersion = 172)
    {
        var builder = new NifTestFileBuilder(false, bsVersion, 12);
        var name = builder.AddString("Refs");
        builder.AddBlock("BSWeakReferenceNode", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, name);
            AvObject(w, 0x0E, (0f, 0f, 0f));
            w.U32(0);
            w.U32(1);
            if (bsVersion >= 173)
            {
                w.U32(0x0100F00D);
            }

            w.U32(0x11111111).Bytes(Encoding.ASCII.GetBytes("mesh")).U32(0x22222222);
            w.U32(2);
            for (var t = 0; t < 2; t++)
            {
                w.F32s(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);
            }

            w.U32(0);
            if (bsVersion >= 175)
            {
                w.U16(0);
            }

            w.U32(0).U32(0);
        });
        return builder.Build();
    }

    /// <summary>A one-node scene (an NiNode "Root") at a Starfield identity, or under another identity (a neighboring
    /// key).</summary>
    public static byte[] RootOnly(uint bsVersion = BsVersion, uint userVersion = 12, bool bigEndian = false)
    {
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, userVersion);
        var root = builder.AddString("Root");
        builder.AddBlock("NiNode", w => Node(w, root, [], (0f, 0f, 0f), false));
        return builder.Build();
    }

    /// <summary>A file of the key whose root is an NiControllerSequence (a .kf stream; the Starfield archives ship
    /// none).</summary>
    public static byte[] AnimationStream(uint bsVersion = BsVersion)
    {
        var builder = new NifTestFileBuilder(false, bsVersion, 12);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        return builder.Build();
    }

    /// <summary>
    ///     A NiNode-subclass body at the Starfield keys: NiObjectNET, NiAVObject (Flags uint, TRS, Collision; no
    ///     Properties), then Num Children + Children (no Num Effects: nif.xml stores it below BS 130 only), and for a
    ///     BSFaceGenNiNode its Unknown Ushort 1 (0).
    /// </summary>
    private static void Node(NifTestBlockWriter w, int name, int[] children, (float X, float Y, float Z) translation,
        bool faceGen)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w, 0x0E, translation);
        w.U32((uint)children.Length);
        foreach (var child in children)
        {
            w.Ref(child);
        }

        if (faceGen)
        {
            w.U16(0);
        }
    }

    /// <summary>NiAVObject above BS 34: Flags (uint), Translation, Rotation, Scale, Collision Object.</summary>
    private static void AvObject(NifTestBlockWriter w, uint flags, (float X, float Y, float Z) translation)
    {
        w.U32(flags).F32s(translation.X, translation.Y, translation.Z);
        w.F32s(Identity);
        w.F32(1f).Ref(-1);
    }

    /// <summary>
    ///     A BSGeometry body: NiObjectNET (extra data <paramref name="extraData" />), NiAVObject
    ///     (<paramref name="flags" />, identity transform), Bounding Sphere (0.5, 0.5, 0, 3),
    ///     <see cref="BoundingBox" />, Skin, Shader Property, Alpha Property, then four BSMeshArray slots: Has Mesh 0
    ///     for a null path, else Has Mesh 1, Indices Size and Num Verts from <paramref name="counts" />, Flags 64
    ///     (every retail slot's) and the SizedString path.
    /// </summary>
    private static void Geometry(NifTestBlockWriter w, int name, int[] extraData, uint flags, int skin, int shader,
        int alpha, string?[] slotPaths, (uint Indices, uint Vertices) counts)
    {
        NifTestBlockLayouts.ObjectNet(w, name, extraData);
        AvObject(w, flags, (0f, 0f, 0f));
        w.F32s(0.5f, 0.5f, 0f, 3f);
        w.F32s(BoundingBox);
        w.Ref(skin).Ref(shader).Ref(alpha);
        foreach (var path in slotPaths)
        {
            if (path is null)
            {
                w.U8(0);
                continue;
            }

            w.U8(1).U32(counts.Indices).U32(counts.Vertices).U32(64).SizedString(path);
        }
    }

    /// <summary>
    ///     A BSLightingShaderProperty at the Starfield keys: NiObjectNET, then, when the Name holds no string (index -1
    ///     or an empty string), the Fallout 76-layout Shader Property Data with the BS 170+ fields (nif.xml
    ///     BSLightingShaderPropertyDataGTEFO76): Shader Type 0, no flag lists, UV offset (0, 0) and scale (1, 1), no
    ///     texture set, emissive (0, 0, 0) x 1, no root material, Unk Float 0, clamp 3, Alpha 1, refraction 0,
    ///     smoothness 0.5, specular (1, 1, 1) x 1, greyscale scale 1, Fresnel power 5, seven wetness floats (the BS
    ///     170+ BSSPWetnessParams: no Env Map Scale), four luminance floats, Unk Float 1 and 2 (0) and Unk Short 1 (0).
    /// </summary>
    private static void Lighting(NifTestBlockWriter w, int nameIndex, string? name)
    {
        NifTestBlockLayouts.ObjectNet(w, nameIndex);
        if (!string.IsNullOrEmpty(name))
        {
            return;
        }

        w.U32(0).U32(0).U32(0);
        w.F32s(0f, 0f, 1f, 1f);
        w.Ref(-1);
        w.F32s(0f, 0f, 0f, 1f);
        w.StringIndex(-1);
        w.F32(0f);
        w.U32(3);
        w.F32s(1f, 0f, 0.5f);
        w.F32s(1f, 1f, 1f, 1f);
        w.F32s(1f, 5f);
        w.F32s(-1f, -1f, -1f, -1f, -1f, -1f, -1f);
        w.F32s(100f, 13.5f, 2f, 3f);
        w.F32s(0f, 0f).U16(0);
    }
}
