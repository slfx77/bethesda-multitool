using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Fallout 4 (20.2.0.7, user 12, BS 130, little-endian) scenes for the cut-2 package K6 reader tests.
///     Every body is transcribed from nif.xml at BS 130 without NifSchema, so the reader is never compared with its own
///     decoder: the BSStreamHeader with its fourth export string, Max Filepath (<see cref="NifTestFileBuilder" />);
///     NiNode without Num Effects (below BS 130 only); NiAVObject without the Properties list; BSTriShape (Bounding
///     Sphere, Skin, Shader Property and Alpha Property links, the 64-bit Vertex Desc, the uint Num Triangles of BS
///     130, the ushort Num Vertices, Data Size, then the vertex data and triangles when Data Size is above 0, and no
///     particle data); BSVertexData (a HalfVector3 position with a half-float bitangent X, or an unused ushort, unless
///     Full_Precision is set, when they are a Vector3 and a float; then half-float UV, byte normal plus bitangent Y,
///     byte tangent plus bitangent Z, byte color, four half-float Bone Weights and four byte Bone Indices, eye data);
///     BSSubIndexTriShape's BS 130 segments (Num Primitives, Num Segments, Total Segments, each segment's Start Index,
///     Num Primitives, Parent Array Index and sub-segments, then the shared Segment Data when Num Segments is below
///     Total Segments); BSMeshLODTriShape's three LOD sizes; BSSkin::Instance and BSSkin::BoneData; and the BS 130
///     shaders (<see cref="NifK6Lighting" />, <see cref="NifK6Effect" />) with a ten-slot BSShaderTextureSet.
/// </summary>
internal static class NifK6Fallout4Fixtures
{
    /// <summary>nif.xml VertexAttribute bit 0, Vertex.</summary>
    public const int VertexBit = 0x001;

    /// <summary>nif.xml VertexAttribute bit 1, UVs.</summary>
    public const int UvBit = 0x002;

    /// <summary>nif.xml VertexAttribute bit 3, Normals.</summary>
    public const int NormalBit = 0x008;

    /// <summary>nif.xml VertexAttribute bit 4, Tangents.</summary>
    public const int TangentBit = 0x010;

    /// <summary>nif.xml VertexAttribute bit 5, Vertex_Colors.</summary>
    public const int ColorBit = 0x020;

    /// <summary>nif.xml VertexAttribute bit 6, Skinned.</summary>
    public const int SkinnedBit = 0x040;

    /// <summary>nif.xml VertexAttribute bit 10, Full_Precision.</summary>
    public const int FullPrecisionBit = 0x400;

    /// <summary>The static attribute set: Vertex, UVs, Normals, Tangents, Vertex_Colors (half positions).</summary>
    public const int StaticAttributes = VertexBit | UvBit | NormalBit | TangentBit | ColorBit;

    /// <summary>The skinned attribute set: Vertex, UVs, Normals, Tangents, Skinned (half positions).</summary>
    public const int SkinnedAttributes = VertexBit | UvBit | NormalBit | TangentBit | SkinnedBit;

    /// <summary>The attribute set of a retail .btr land shape: Vertex and UVs (half positions; 0x003).</summary>
    public const int TerrainAttributes = VertexBit | UvBit;

    /// <summary>The block index of the shape in <see cref="Scene" />.</summary>
    public const int ShapeBlock = 1;

    /// <summary>The block index of the shader in <see cref="Scene" />.</summary>
    public const int ShaderBlock = 2;

    /// <summary>The block index of the texture set in <see cref="Scene" />.</summary>
    public const int TextureSetBlock = 3;

    /// <summary>The block index of the shape in <see cref="SkinnedScene" />.</summary>
    public const int SkinnedShapeBlock = 3;

    /// <summary>The block index of the BSSkin::Instance in <see cref="SkinnedScene" />.</summary>
    public const int SkinInstanceBlock = 4;

    /// <summary>The block index of the BSSkin::BoneData in <see cref="SkinnedScene" />.</summary>
    public const int BoneDataBlock = 5;

    /// <summary>The stored normal of every vertex: bytes (128, 128, 255).</summary>
    public static readonly byte[] NormalBytes = [128, 128, 255];

    /// <summary>The stored tangent of every vertex (bytes (128, 255, 128), +Y: along +dP/dv for these UVs).</summary>
    public static readonly byte[] TangentBytes = [128, 255, 128];

    /// <summary>The stored bitangent X of every vertex (+X is along +dP/du); exact as a half float.</summary>
    public const float BitangentX = 1f;

    /// <summary>The stored bitangent Y and Z bytes (the fourth bytes of the normal and the tangent).</summary>
    public const byte BitangentYz = 128;

    /// <summary>
    ///     Up to four vertex positions, every component exact as a half float (so the half and float32 layouts store
    ///     the same values); the triangles use the first three or all four.
    /// </summary>
    public static readonly (float X, float Y, float Z)[] Positions =
        [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 3f, 0f), (2f, 3f, 0f)];

    /// <summary>The texture coordinates (exact half floats), u along +X and v along +Y.</summary>
    public static readonly (float U, float V)[] Uvs = [(0f, 0f), (1f, 0f), (0f, 1f), (1f, 1f)];

    /// <summary>The vertex colors (RGBA bytes).</summary>
    public static readonly (byte R, byte G, byte B, byte A)[] Colors =
        [(255, 0, 0, 128), (0, 255, 0, 128), (0, 0, 255, 128), (255, 255, 255, 255)];

    /// <summary>
    ///     The skinned scene's lanes per vertex, exact as half floats: vertex 0 fully on slot 0, vertex 1 three
    ///     quarters on slot 0 and a quarter on slot 1, vertex 2 fully on slot 1; unused lanes weigh 0 and name slot 0.
    /// </summary>
    public static readonly (float[] Weights, byte[] Bones)[] Lanes =
    [
        ([1f, 0f, 0f, 0f], [0, 0, 0, 0]),
        ([0.75f, 0.25f, 0f, 0f], [0, 1, 0, 0]),
        ([1f, 0f, 0f, 0f], [1, 0, 0, 0])
    ];

    /// <summary>A quarter turn about Z in Matrix33 file order (the rotation the skin tests' second bone
    /// stores).</summary>
    public static readonly float[] QuarterTurnAboutZ = [0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f];

    /// <summary>The identity Matrix33 in file order.</summary>
    public static readonly float[] Identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>nif.xml's normbyte mapping as BMT's renderer evaluates it: b / 127.5 - 1 in float32.</summary>
    public static float Unit(byte value)
    {
        return value / 127.5f - 1f;
    }

    /// <summary>The exact binary16 bits of a value the fixtures store as a half float.</summary>
    public static ushort Half(float value)
    {
        return BitConverter.HalfToUInt16Bits((Half)value);
    }

    /// <summary>
    ///     The BSVertexDesc nif.xml packs for a BSVertexData attribute set: the struct size in 4-byte units (bits 0-3),
    ///     each present field's offset in 4-byte units (UV bits 8-11, normal 16-19, tangent 20-23, color 24-27, skin
    ///     28-31) and the attributes at bit 44. The position block is 8 bytes (HalfVector3 + hfloat or ushort) unless
    ///     Full_Precision is set, when it is 16 (Vector3 + float or uint).
    /// </summary>
    public static ulong Descriptor(int attributes)
    {
        var offset = 0;
        ulong descriptor = 0;
        if ((attributes & VertexBit) != 0)
        {
            offset += (attributes & FullPrecisionBit) != 0 ? 16 : 8;
        }

        if ((attributes & UvBit) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 8;
            offset += 4;
        }

        if ((attributes & NormalBit) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 16;
            offset += 4;
        }

        if ((attributes & (NormalBit | TangentBit)) == (NormalBit | TangentBit))
        {
            descriptor |= (ulong)(offset / 4) << 20;
            offset += 4;
        }

        if ((attributes & ColorBit) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 24;
            offset += 4;
        }

        if ((attributes & SkinnedBit) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 28;
            offset += 12;
        }

        return descriptor | (ulong)(uint)(offset / 4) | ((ulong)attributes << 44);
    }

    /// <summary>The BSVertexData size of an attribute set.</summary>
    public static int Stride(int attributes)
    {
        return (int)(Descriptor(attributes) & 0xF) * 4;
    }

    /// <summary>
    ///     A static, lighting-shaded scene: 0 BSFadeNode "Root" [1] translated by (1, 2, 3); 1
    ///     <paramref name="shapeType" /> "Shape" (shader 2, alpha 4 when <paramref name="alphaFlags" /> is given)
    ///     storing the first three vertices with <paramref name="attributes" /> and one triangle (0, 1, 2) in its own
    ///     vertex data; 2 BSLightingShaderProperty (texture set 3); 3 BSShaderTextureSet (ten slots); 4
    ///     NiAlphaProperty. <paramref name="positionBytes" /> replaces the stored position block of every vertex (a
    ///     counterfactual) and <paramref name="trailingVertexBytes" /> appends bytes the attributes do not name to
    ///     every vertex. A BSSubIndexTriShape stores one segment covering the triangle and no shared data; a
    ///     BSMeshLODTriShape stores the LOD sizes (1, 0, 0).
    /// </summary>
    public static byte[] Scene(int attributes = StaticAttributes, NifK6Lighting? shader = null, ushort? alphaFlags = null,
        Func<int, byte[]>? positionBytes = null, int trailingVertexBytes = 0, string shapeType = "BSTriShape")
    {
        var spec = shader ?? new NifK6Lighting();
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var shaderName = spec.Name.Length > 0 ? builder.AddString(spec.Name) : -1;
        var rootMaterial = spec.RootMaterial.Length > 0 ? builder.AddString(spec.RootMaterial) : -1;
        builder.AddBlock("BSFadeNode", w => Node(w, root, [ShapeBlock], (1f, 2f, 3f)));
        builder.AddBlock(shapeType, w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, alphaFlags is null ? -1 : 4, attributes, 1, 3,
                (uint)((Stride(attributes) + trailingVertexBytes) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, positionBytes);
                w.Bytes(new byte[trailingVertexBytes]);
            }

            w.U16(0).U16(1).U16(2);
            if (shapeType == "BSSubIndexTriShape")
            {
                // Num Primitives 1, Num Segments 1, Total Segments 1; segment: Start Index 0, Num Primitives 1, Parent
                // Array Index 0xFFFFFFFF, no sub-segments. Num Segments equals Total Segments: no Segment Data.
                w.U32(1).U32(1).U32(1);
                w.U32(0).U32(1).U32(0xFFFFFFFF).U32(0);
            }
            else if (shapeType == "BSMeshLODTriShape")
            {
                w.U32(1).U32(0).U32(0);
            }
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, shaderName, rootMaterial, TextureSetBlock));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        if (alphaFlags is { } flags)
        {
            builder.AddBlock("NiAlphaProperty", w => NifTestBlockLayouts.AlphaProperty(w, flags, 128));
        }

        return builder.Build();
    }

    /// <summary>
    ///     A BSSubIndexTriShape with the full BS 130 segment layout: 0 NiNode "Root" [1]; 1 BSSubIndexTriShape "Shape"
    ///     (no shader) storing the four positions with <paramref name="attributes" /> and two triangles, Num Primitives
    ///     2, one segment (Start Index 0, Num Primitives 2, Parent Array Index 0xFFFFFFFF) with one sub-segment (Start
    ///     Index 0, Num Primitives 1, Parent Array Index 0, Unused 0), Total Segments 2, and the shared Segment Data
    ///     (Num Segments 1, Total Segments 2, Segment Starts [0], Per Segment Data (0, 0xFFFFFFFF, no cut offsets) and
    ///     (1, 0x12345678, one cut offset 0.5), SSF File <paramref name="ssfFile" />).
    /// </summary>
    public static byte[] SegmentedScene(int attributes = VertexBit | UvBit, string ssfFile = @"meshes\k6\shape.ssf")
    {
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSSubIndexTriShape", w =>
        {
            TriShapeHead(w, name, -1, -1, -1, attributes, 2, 4, (uint)(Stride(attributes) * 4 + 12));
            for (var v = 0; v < 4; v++)
            {
                Vertex(w, attributes, v, null);
            }

            w.U16(0).U16(1).U16(2).U16(1).U16(3).U16(2);
            w.U32(2).U32(1).U32(2);
            w.U32(0).U32(2).U32(0xFFFFFFFF).U32(1);
            w.U32(0).U32(1).U32(0).U32(0);
            w.U32(1).U32(2).U32(0);
            w.U32(0).U32(0xFFFFFFFF).U32(0);
            w.U32(1).U32(0x12345678).U32(1).F32(0.5f);
            w.U16((ushort)ssfFile.Length).Bytes(System.Text.Encoding.ASCII.GetBytes(ssfFile));
        });
        return builder.Build();
    }

    /// <summary>
    ///     A BSMeshLODTriShape: 0 NiNode "Root" [1]; 1 BSMeshLODTriShape "Shape" (no shader) storing the four positions
    ///     and two triangles, then LOD0, LOD1 and LOD2 Size (<paramref name="lod0" />, <paramref name="lod1" />,
    ///     <paramref name="lod2" />).
    /// </summary>
    public static byte[] MeshLodScene(uint lod0 = 1, uint lod1 = 1, uint lod2 = 0)
    {
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSMeshLODTriShape", w =>
        {
            TriShapeHead(w, name, -1, -1, -1, VertexBit, 2, 4, (uint)(Stride(VertexBit) * 4 + 12));
            for (var v = 0; v < 4; v++)
            {
                Vertex(w, VertexBit, v, null);
            }

            w.U16(0).U16(1).U16(2).U16(1).U16(3).U16(2);
            w.U32(lod0).U32(lod1).U32(lod2);
        });
        return builder.Build();
    }

    /// <summary>
    ///     A retail-shaped .btr land shape: 0 NiNode "Root" [1]; 1 BSTriShape "Land" (no shader) storing the first
    ///     three vertices with <see cref="TerrainAttributes" /> (half positions and UVs, a 12-byte vertex, as every
    ///     retail Fallout 4 .btr land shape stores them) and one triangle.
    /// </summary>
    public static byte[] TerrainScene()
    {
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Land");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, -1, -1, TerrainAttributes, 1, 3, (uint)(Stride(TerrainAttributes) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, TerrainAttributes, v, null);
            }

            w.U16(0).U16(1).U16(2);
        });
        return builder.Build();
    }

    /// <summary>
    ///     An effect-shaded scene: 0 NiNode "Root" [1]; 1 BSTriShape "Shape" (shader 2) with the static attributes; 2
    ///     BSEffectShaderProperty.
    /// </summary>
    public static byte[] EffectScene(NifK6Effect? effect = null)
    {
        var spec = effect ?? new NifK6Effect();
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var shaderName = spec.Name.Length > 0 ? builder.AddString(spec.Name) : -1;
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, -1, StaticAttributes, 1, 3,
                (uint)(Stride(StaticAttributes) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, StaticAttributes, v, null);
            }

            w.U16(0).U16(1).U16(2);
        });
        builder.AddBlock("BSEffectShaderProperty", w => Effect(w, spec, shaderName));
        return builder.Build();
    }

    /// <summary>
    ///     A skinned scene: 0 NiNode "Root" [1, 2, 3]; 1 NiNode "Bone A" translated by (0, 0, 1); 2 NiNode "Bone B"; 3
    ///     BSTriShape "Body" (skin 4, shader 6) storing three vertices with <paramref name="attributes" />, the lanes
    ///     of <see cref="Lanes" /> (vertex 2's first Bone Index replaced by <paramref name="vertex2Bone" />) and one
    ///     triangle; 4 BSSkin::Instance (Skeleton Root 0, Data 5, Bones [1, 2], Scales two (1, 1, 1)); 5
    ///     BSSkin::BoneData: bone 0 the identity rotation, translation (0, 0, -1), scale 1; bone 1
    ///     <paramref name="secondRotation" /> (default a quarter turn about Z), translation (1, 2, 3), scale 2; each
    ///     with a Bounding Sphere (0, 0, 0, 4); 6 BSLightingShaderProperty (texture set 7); 7 BSShaderTextureSet.
    ///     <paramref name="dataLink" /> replaces the instance's Data link (a refusal control).
    /// </summary>
    public static byte[] SkinnedScene(int attributes = SkinnedAttributes, byte vertex2Bone = 1,
        float[]? secondRotation = null, int dataLink = BoneDataBlock)
    {
        var spec = new NifK6Lighting();
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var boneA = builder.AddString("Bone A");
        var boneB = builder.AddString("Bone B");
        var body = builder.AddString("Body");
        builder.AddBlock("NiNode", w => Node(w, root, [1, 2, SkinnedShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("NiNode", w => Node(w, boneA, [], (0f, 0f, 1f)));
        builder.AddBlock("NiNode", w => Node(w, boneB, [], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, body, SkinInstanceBlock, 6, -1, attributes, 1, 3, (uint)(Stride(attributes) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, null, v == 2 ? vertex2Bone : null);
            }

            w.U16(0).U16(1).U16(2);
        });
        builder.AddBlock("BSSkin::Instance", w =>
        {
            w.Ref(0).Ref(dataLink);
            w.U32(2).Ref(1).Ref(2);
            w.U32(2).F32s(1f, 1f, 1f, 1f, 1f, 1f);
        });
        builder.AddBlock("BSSkin::BoneData", w =>
        {
            w.U32(2);
            w.F32s(0f, 0f, 0f, 4f).F32s(Identity).F32s(0f, 0f, -1f).F32(1f);
            w.F32s(0f, 0f, 0f, 4f).F32s(secondRotation ?? QuarterTurnAboutZ).F32s(1f, 2f, 3f).F32(2f);
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, -1, -1, 7));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        return builder.Build();
    }

    /// <summary>
    ///     A precombined-style shape that stores no vertex data (Data Size 0, as every shape of the retail MeshesExtra
    ///     archive): 0 NiNode "Root" [1]; 1 BSTriShape "Shape" (shader 2) declaring three vertices and one triangle; 2
    ///     BSLightingShaderProperty (texture set 3); 3 BSShaderTextureSet.
    /// </summary>
    public static byte[] EmptyShapeScene()
    {
        var spec = new NifK6Lighting();
        var builder = new NifTestFileBuilder(false, 130, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w => TriShapeHead(w, name, -1, ShaderBlock, -1, StaticAttributes, 1, 3, 0));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, -1, -1, TextureSetBlock));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        return builder.Build();
    }

    /// <summary>A Fallout 4 stream whose only root is an NiControllerSequence (declined before any block
    /// decodes).</summary>
    public static byte[] AnimationStream()
    {
        var builder = new NifTestFileBuilder(false, 130, 12);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        return builder.Build();
    }

    /// <summary>A one-node scene at a BS 130 identity, or under another identity (a neighboring key).</summary>
    public static byte[] RootOnly(uint bsVersion = 130, uint userVersion = 12, bool bigEndian = false)
    {
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, userVersion);
        var root = builder.AddString("Root");
        builder.AddBlock("BSFadeNode", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, root);
            AvObject(w, (0f, 0f, 0f));
            w.U32(0);
            if (bsVersion < 130)
            {
                w.U32(0);
            }
        });
        return builder.Build();
    }

    /// <summary>
    ///     A NiNode-subclass body at BS 130: NiObjectNET, NiAVObject (Flags uint, TRS, Collision; no Properties above
    ///     BS 34), then Num Children + Children (no Num Effects: nif.xml stores it below BS 130 only).
    /// </summary>
    private static void Node(NifTestBlockWriter w, int name, int[] children, (float X, float Y, float Z) translation)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w, translation);
        w.U32((uint)children.Length);
        foreach (var child in children)
        {
            w.Ref(child);
        }
    }

    private static void AvObject(NifTestBlockWriter w, (float X, float Y, float Z) translation)
    {
        w.U32(0x0E).F32s(translation.X, translation.Y, translation.Z);
        w.F32s(Identity);
        w.F32(1f).Ref(-1);
    }

    /// <summary>
    ///     The BSTriShape fields before its vertex data (nif.xml BSTriShape at BS 130): NiObjectNET, NiAVObject,
    ///     Bounding Sphere (center (1, 1.5, 0), radius 2: it holds every fixture position), Skin, Shader Property,
    ///     Alpha Property, Vertex Desc (written as two little-endian uints), Num Triangles (uint at BS 130), Num
    ///     Vertices (ushort), Data Size.
    /// </summary>
    private static void TriShapeHead(NifTestBlockWriter w, int name, int skin, int shader, int alpha, int attributes,
        uint triangles, ushort vertices, uint dataSize)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w, (0f, 0f, 0f));
        w.F32s(1f, 1.5f, 0f, 2f);
        w.Ref(skin).Ref(shader).Ref(alpha);
        var descriptor = Descriptor(attributes);
        w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
        w.U32(triangles).U16(vertices).U32(dataSize);
    }

    /// <summary>One BSVertexData in nif.xml order for vertex <paramref name="v" /> (see the type remarks).</summary>
    private static void Vertex(NifTestBlockWriter w, int attributes, int v, Func<int, byte[]>? positionBytes,
        byte? firstBone = null)
    {
        if ((attributes & VertexBit) != 0)
        {
            var full = (attributes & FullPrecisionBit) != 0;
            var tangents = (attributes & TangentBit) != 0;
            if (positionBytes is not null)
            {
                w.Bytes(positionBytes(v));
            }
            else if (full)
            {
                var (x, y, z) = Positions[v];
                w.F32s(x, y, z);
                if (tangents)
                {
                    w.F32(BitangentX);
                }
                else
                {
                    w.U32(0);
                }
            }
            else
            {
                var (x, y, z) = Positions[v];
                w.U16(Half(x)).U16(Half(y)).U16(Half(z));
                w.U16(tangents ? Half(BitangentX) : (ushort)0);
            }
        }

        if ((attributes & UvBit) != 0)
        {
            w.U16(Half(Uvs[v].U)).U16(Half(Uvs[v].V));
        }

        if ((attributes & NormalBit) != 0)
        {
            w.Bytes(NormalBytes).U8(BitangentYz);
        }

        if ((attributes & (NormalBit | TangentBit)) == (NormalBit | TangentBit))
        {
            w.Bytes(TangentBytes).U8(BitangentYz);
        }

        if ((attributes & ColorBit) != 0)
        {
            var (r, g, b, a) = Colors[v];
            w.U8(r).U8(g).U8(b).U8(a);
        }

        if ((attributes & SkinnedBit) != 0)
        {
            var (weights, bones) = Lanes[v];
            foreach (var weight in weights)
            {
                w.U16(Half(weight));
            }

            var stored = (byte[])bones.Clone();
            if (firstBone is { } replacement)
            {
                stored[0] = replacement;
            }

            w.Bytes(stored);
        }
    }

    /// <summary>BSLightingShaderProperty at BS 130, field by field (see <see cref="NifK6Lighting" />).</summary>
    private static void Lighting(NifTestBlockWriter w, NifK6Lighting shader, int name, int rootMaterial, int textureSet)
    {
        w.U32(shader.ShaderType);
        NifTestBlockLayouts.ObjectNet(w, name);
        w.U32(shader.Flags1).U32(shader.Flags2);
        w.F32s(shader.UvOffset.U, shader.UvOffset.V, shader.UvScale.U, shader.UvScale.V);
        w.Ref(textureSet);
        w.F32s(shader.EmissiveColor.R, shader.EmissiveColor.G, shader.EmissiveColor.B, shader.EmissiveMultiple);
        w.StringIndex(rootMaterial);
        w.U32(shader.ClampMode);
        w.F32s(shader.Alpha, shader.RefractionStrength, shader.Smoothness);
        w.F32s(shader.SpecularColor.R, shader.SpecularColor.G, shader.SpecularColor.B, shader.SpecularStrength);
        w.F32s(shader.SubsurfaceRolloff, shader.RimlightPower);
        if (shader.RimlightPower >= float.MaxValue && shader.RimlightPower < float.PositiveInfinity)
        {
            w.F32(shader.BacklightPower);
        }

        w.F32s(shader.GrayscaleToPaletteScale, shader.FresnelPower);
        w.F32s(shader.Wetness);
        w.F32s(shader.TypeFloats);
        w.Bytes(shader.TypeBytes);
    }

    /// <summary>BSEffectShaderProperty at BS 130, field by field (see <see cref="NifK6Effect" />).</summary>
    private static void Effect(NifTestBlockWriter w, NifK6Effect effect, int name)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        w.U32(effect.Flags1).U32(effect.Flags2);
        w.F32s(effect.UvOffset.U, effect.UvOffset.V, effect.UvScale.U, effect.UvScale.V);
        w.SizedString(effect.SourceTexture);
        w.U32(effect.MiscParams);
        w.F32s(effect.Falloff);
        w.F32s(effect.BaseColor);
        w.F32s(effect.BaseColorScale, effect.SoftFalloffDepth);
        w.SizedString(effect.GreyscaleTexture);
        w.SizedString(effect.EnvMapTexture).SizedString(effect.NormalTexture).SizedString(effect.EnvMaskTexture);
        w.F32(effect.EnvironmentMapScale);
    }
}
