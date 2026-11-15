using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Skyrim SE (20.2.0.7, user 12, BS 100, little-endian) scenes for the cut-2 package K5 reader tests. Every
///     body is transcribed from nif.xml at BS 100 without NifSchema, so the reader is never compared with its own decoder:
///     NiAVObject without the Properties list, BSTriShape (Bounding Sphere, Skin, Shader Property and Alpha Property
///     links, the 64-bit Vertex Desc, the ushort Num Triangles below BS 130, Num Vertices, Data Size, the vertex data
///     and triangles when Data Size is above 0, then Particle Data Size), BSVertexDataSSE (float32 position whenever the
///     Vertex bit is set, the bitangent's X after it, half-float UV, byte normal plus bitangent Y, byte tangent plus
///     bitangent Z, byte color, half-float weights and byte bone indices, eye data), BSDynamicTriShape's Vector4
///     Vertices, BSSubIndexTriShape's SE segments, and the SE NiSkinPartition (Data Size, Vertex Size, Vertex Desc, Vertex
///     Data, then per partition the classic fields, LOD Level, Global VB, Vertex Desc and Triangles Copy). The shaders are
///     written with the BS 83 fields, which nif.xml gives BS 100 unchanged.
/// </summary>
internal static class NifK5SkyrimSeFixtures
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

    /// <summary>nif.xml VertexAttribute bit 8, Eye_Data.</summary>
    public const int EyeBit = 0x100;

    /// <summary>nif.xml VertexAttribute bit 10, Full_Precision.</summary>
    public const int FullPrecisionBit = 0x400;

    /// <summary>The static attribute set of the retail majority: Vertex, UVs, Normals, Tangents, Vertex_Colors.</summary>
    public const int StaticAttributes = VertexBit | UvBit | NormalBit | TangentBit | ColorBit;

    /// <summary>The skinned attribute set: Vertex, UVs, Normals, Tangents, Skinned.</summary>
    public const int SkinnedAttributes = VertexBit | UvBit | NormalBit | TangentBit | SkinnedBit;

    /// <summary>The block index of the shape in <see cref="Scene" />.</summary>
    public const int ShapeBlock = 1;

    /// <summary>The block index of the shader in <see cref="Scene" />.</summary>
    public const int ShaderBlock = 2;

    /// <summary>The stored normal of every vertex: bytes (128, 128, 255).</summary>
    public static readonly byte[] NormalBytes = [128, 128, 255];

    /// <summary>The stored tangent of every vertex (bytes (128, 255, 128), +Y: along +dP/dv for these UVs).</summary>
    public static readonly byte[] TangentBytes = [128, 255, 128];

    /// <summary>The stored bitangent X of every vertex (the float after the position; +X is along +dP/du).</summary>
    public const float BitangentX = 1f;

    /// <summary>The stored bitangent Y and Z bytes (the fourth bytes of the normal and the tangent).</summary>
    public const byte BitangentYz = 128;

    /// <summary>Up to four vertex positions; the triangles use the first three or all four.</summary>
    public static readonly (float X, float Y, float Z)[] Positions = [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 3f, 0f), (2f, 3f, 0f)];

    /// <summary>The texture coordinates (exact half floats), u along +X and v along +Y.</summary>
    public static readonly (float U, float V)[] Uvs = [(0f, 0f), (1f, 0f), (0f, 1f), (1f, 1f)];

    /// <summary>The vertex colors (RGBA bytes).</summary>
    public static readonly (byte R, byte G, byte B, byte A)[] Colors =
        [(255, 0, 0, 128), (0, 255, 0, 128), (0, 0, 255, 128), (255, 255, 255, 255)];

    /// <summary>nif.xml's normbyte mapping as BMT's renderer evaluates it: b / 127.5 - 1 in float32.</summary>
    public static float Unit(byte value)
    {
        return value / 127.5f - 1f;
    }

    /// <summary>
    ///     The BSVertexDesc nif.xml packs for an attribute set: the BSVertexDataSSE size in 4-byte units (bits 0-3), each
    ///     present field's offset in 4-byte units (UV bits 8-11, normal 16-19, tangent 20-23, color 24-27, skin 28-31, eye
    ///     36-39) and the attributes at bit 44.
    /// </summary>
    public static ulong Descriptor(int attributes)
    {
        var offset = 0;
        ulong descriptor = 0;
        if ((attributes & VertexBit) != 0)
        {
            offset += 16;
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

        if ((attributes & EyeBit) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 36;
            offset += 4;
        }

        return descriptor | (ulong)(uint)(offset / 4) | ((ulong)attributes << 44);
    }

    /// <summary>The BSVertexDataSSE size of an attribute set.</summary>
    public static int Stride(int attributes)
    {
        return (int)(Descriptor(attributes) & 0xF) * 4;
    }

    /// <summary>
    ///     A static, lighting-shaded scene: 0 BSFadeNode "Root" [1] translated by (1, 2, 3); 1 BSTriShape "Shape" (shader
    ///     2, alpha 4 when <paramref name="alphaFlags" /> is given) storing the first three vertices with
    ///     <paramref name="attributes" /> and one triangle (0, 1, 2) in its own vertex data; 2 BSLightingShaderProperty
    ///     (texture set 3); 3 BSShaderTextureSet; 4 NiAlphaProperty. <paramref name="positionBytes" /> replaces the stored
    ///     position bytes of every vertex (a counterfactual) and <paramref name="trailingVertexBytes" /> appends bytes the
    ///     attributes do not name to every vertex.
    /// </summary>
    public static byte[] Scene(int attributes = StaticAttributes, NifK4Lighting? shader = null, ushort? alphaFlags = null,
        Func<int, byte[]>? positionBytes = null, int trailingVertexBytes = 0, uint particleDataSize = 0)
    {
        var spec = shader ?? new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("BSFadeNode", w => Node(w, root, [ShapeBlock], (1f, 2f, 3f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, alphaFlags is null ? -1 : 4, attributes, 1, 3,
                (uint)((Stride(attributes) + trailingVertexBytes) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, positionBytes);
                w.Bytes(new byte[trailingVertexBytes]);
            }

            w.U16(0).U16(1).U16(2);
            w.U32(particleDataSize);
            if (particleDataSize > 0)
            {
                // Particle Vertices and Particle Normals (HalfVector3 per vertex), then Particle Triangles.
                for (var v = 0; v < 6; v++)
                {
                    w.U16(Half(1f)).U16(Half(0f)).U16(Half(0f));
                }

                w.U16(0).U16(1).U16(2);
            }
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, 3));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        if (alphaFlags is { } flags)
        {
            builder.AddBlock("NiAlphaProperty", w => NifTestBlockLayouts.AlphaProperty(w, flags, 128));
        }

        return builder.Build();
    }

    /// <summary>
    ///     An effect-shaded scene: 0 NiNode "Root" [1]; 1 BSTriShape "Shape" (shader 2) with the static attributes; 2
    ///     BSEffectShaderProperty.
    /// </summary>
    public static byte[] EffectScene(NifK4Effect? effect = null)
    {
        var spec = effect ?? new NifK4Effect();
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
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
            w.U32(0);
        });
        builder.AddBlock("BSEffectShaderProperty", w => Effect(w, spec));
        return builder.Build();
    }

    /// <summary>
    ///     A skinned scene in the SE layout: 0 NiNode "Root" [1, 2]; 1 NiNode "Bone"; 2 BSTriShape "Body" (skin 3, shader
    ///     6) storing Data Size 0, Num Vertices 0 and Num Triangles 0, as every retail skinned SE BSTriShape does; 3
    ///     BSDismemberSkinInstance (data 4, partition 5, root 0, bones [1], one body part per partition); 4 NiSkinData
    ///     (weights 1 on every vertex); 5 NiSkinPartition holding the four vertices and two partitions: partition 0 maps
    ///     [0, 1, 2] and stores triangle (0, 1, 2), partition 1 maps [1, 3, 2] and stores triangle (1, 3, 2), both in SHAPE
    ///     vertex indices (Triangles equal to Triangles Copy), as retail SE partitions store them; partition 1's point 3 is
    ///     not below its Num Vertices (3), so the BS 83 partition-local reading refuses the file; 6
    ///     BSLightingShaderProperty (texture set 7); 7 BSShaderTextureSet.
    /// </summary>
    /// <param name="bodyPart0">The first partition's authored body-part identity.</param>
    /// <param name="bodyPart1">The second partition's authored body-part identity.</param>
    /// <param name="shader">Stored lighting fields, or the fixture defaults.</param>
    /// <param name="attributes">The declared partition vertex attributes.</param>
    /// <param name="shapeType">The ordinary or dynamic source shape class.</param>
    /// <param name="alphaFlags">Optional NiAlphaProperty flags at block 8, with threshold 77.</param>
    /// <param name="positionBytes">Optional independently authored float32 XYZ bytes for each static partition vertex.</param>
    /// <returns>Owned independently authored BS100 bytes.</returns>
    public static byte[] SkinnedScene(ushort bodyPart0 = 32, ushort bodyPart1 = 38, NifK4Lighting? shader = null,
        int attributes = SkinnedAttributes, string shapeType = "BSTriShape", ushort? alphaFlags = null,
        Func<int, byte[]>? positionBytes = null)
    {
        var spec = shader ?? new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var bone = builder.AddString("Bone");
        var body = builder.AddString("Body");
        builder.AddBlock("NiNode", w => Node(w, root, [1, 2], (0f, 0f, 0f)));
        builder.AddBlock("NiNode", w => Node(w, bone, [], (0f, 0f, 1f)));
        builder.AddBlock(shapeType, w =>
        {
            var dynamic = shapeType == "BSDynamicTriShape";
            TriShapeHead(w, body, 3, 6, alphaFlags is null ? -1 : 8, attributes, 0, (ushort)(dynamic ? 4 : 0), 0);
            w.U32(0);
            if (dynamic)
            {
                DynamicVertices(w, 4);
            }
        });
        builder.AddBlock("BSDismemberSkinInstance", w =>
        {
            NifTestBlockLayouts.SkinInstance(w, 4, 5, 0, [1]);
            NifTestBlockLayouts.DismemberTail(w, [(0x0101, bodyPart0), (0x0101, bodyPart1)]);
        });
        builder.AddBlock("NiSkinData", w => NifTestBlockLayouts.SkinData(w, NifTestBlockLayouts.Identity,
            (0f, 0f, 0f), 1f, true,
            [
                new NifTestSkinBone
                {
                    Translation = (0f, 0f, -1f), BoundingSphere = [0f, 0f, 0f, 4f],
                    Weights = [(0, 1f), (1, 1f), (2, 1f), (3, 1f)]
                }
            ]));
        builder.AddBlock("NiSkinPartition", w => SkinPartition(w, attributes, [[0, 1, 2], [1, 3, 2]],
            [[0, 1, 2], [1, 3, 2]], positionBytes));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, 7));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        if (alphaFlags is { } flags)
        {
            builder.AddBlock("NiAlphaProperty", w => NifTestBlockLayouts.AlphaProperty(w, flags, 77));
        }
        return builder.Build();
    }

    /// <summary>
    ///     A FaceGen-style dynamic shape: the skinned scene of <see cref="SkinnedScene" /> with a BSDynamicTriShape whose
    ///     descriptor carries no Vertex bit (every retail one: UVs, Normals, Tangents, Skinned, Full_Precision), so the
    ///     positions are its Vertices array of Vector4 (x, y, z = the four positions, w = the bitangent X, here 1) and the
    ///     partition's vertex data holds no position.
    /// </summary>
    /// <param name="alphaFlags">Optional NiAlphaProperty flags at block 8, with threshold 77.</param>
    /// <returns>Owned dynamic BS100 bytes with the selected alpha property.</returns>
    public static byte[] DynamicScene(ushort? alphaFlags = null)
    {
        return SkinnedScene(attributes: UvBit | NormalBit | TangentBit | SkinnedBit | FullPrecisionBit,
            shapeType: "BSDynamicTriShape", alphaFlags: alphaFlags);
    }

    /// <summary>
    ///     A terrain-style BSSubIndexTriShape: 0 NiNode "Root" [1]; 1 BSSubIndexTriShape "Shape" (no shader) storing the
    ///     three positions (Vertex only, as the 4,368 retail .btr segment shapes do), one triangle and the SE segment list
    ///     (one segment: Flags 0, Start Index 0, Num Primitives 1).
    /// </summary>
    public static byte[] SubIndexScene()
    {
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSSubIndexTriShape", w =>
        {
            TriShapeHead(w, name, -1, -1, -1, VertexBit, 1, 3, (uint)(Stride(VertexBit) * 3 + 6));
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, VertexBit, v, null);
            }

            w.U16(0).U16(1).U16(2);
            w.U32(0);
            w.U32(1).U8(0).U32(0).U32(1);
        });
        return builder.Build();
    }

    /// <summary>
    ///     A shape with no vertex data anywhere (Data Size 0 and no skin), as 37 retail SE BSTriShape blocks store: 0 NiNode
    ///     "Root" [1]; 1 BSTriShape "Shape" (shader 2); 2 BSLightingShaderProperty (texture set 3); 3 BSShaderTextureSet.
    /// </summary>
    public static byte[] EmptyShapeScene()
    {
        var spec = new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, -1, StaticAttributes, 0, 0, 0);
            w.U32(0);
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, 3));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        return builder.Build();
    }

    /// <summary>
    ///     The layout of <see cref="EmptyShapeScene" /> with a shape that DECLARES three vertices and one triangle but
    ///     stores no vertex data (Data Size 0, then the BS 100 Particle Data Size 0; FO4-PRECOMBINE 3.30): 0 NiNode "Root"
    ///     [1]; 1 BSTriShape "Shape" (shader 2); 2 BSLightingShaderProperty (texture set 3); 3 BSShaderTextureSet. With
    ///     <paramref name="listPackedExtra" /> the shape's extra data list names block 4, a
    ///     BSPackedCombinedSharedGeomDataExtra with no objects laid out at BS 100 as the engine reads it (F1): name (no
    ///     string), vertex desc, two zero totals and a zero object count; F1's two BS 0x80 uints are absent below BS 128
    ///     (nif.xml writes them unconditionally; no reader decodes this block).
    /// </summary>
    public static byte[] DataSizeZeroWithCountsScene(bool listPackedExtra = false)
    {
        var spec = new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 100, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, -1, StaticAttributes, 1, 3, 0, listPackedExtra ? new[] { 4 } : null);
            w.U32(0);
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, 3));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        if (listPackedExtra)
        {
            builder.AddBlock("BSPackedCombinedSharedGeomDataExtra", w =>
            {
                w.StringIndex(-1);
                var descriptor = Descriptor(StaticAttributes);
                w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
                w.U32(0).U32(0);
                w.U32(0);
            });
        }

        return builder.Build();
    }

    /// <summary>A Skyrim SE stream whose only root is an NiControllerSequence (declined before any block decodes).</summary>
    public static byte[] AnimationStream()
    {
        var builder = new NifTestFileBuilder(false, 100, 12);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        return builder.Build();
    }

    /// <summary>A one-node scene under another identity (a neighboring key).</summary>
    public static byte[] RootOnly(uint bsVersion, uint userVersion = 12, bool bigEndian = false)
    {
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, userVersion);
        var root = builder.AddString("Root");
        builder.AddBlock("BSFadeNode", w => Node(w, root, [], (0f, 0f, 0f)));
        return builder.Build();
    }

    /// <summary>The exact binary16 bits of a value the fixtures store as a half float.</summary>
    public static ushort Half(float value)
    {
        return BitConverter.HalfToUInt16Bits((Half)value);
    }

    /// <summary>
    ///     A NiNode-subclass body at BS 100: NiObjectNET, NiAVObject (Flags uint, TRS, Collision; no Properties above BS
    ///     34), then Num Children + Children and Num Effects + Effects (below BS 130).
    /// </summary>
    private static void Node(NifTestBlockWriter w, int name, int[] children, (float X, float Y, float Z) translation)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w, translation);
        NifTestBlockLayouts.NodeTail(w, children);
    }

    private static void AvObject(NifTestBlockWriter w, (float X, float Y, float Z) translation)
    {
        w.U32(0x0E).F32s(translation.X, translation.Y, translation.Z);
        w.F32s(NifTestBlockLayouts.Identity);
        w.F32(1f).Ref(-1);
    }

    /// <summary>
    ///     The BSTriShape fields before its vertex data (nif.xml BSTriShape at BS 100): NiObjectNET, NiAVObject, Bounding
    ///     Sphere, Skin, Shader Property, Alpha Property, Vertex Desc (written as two little-endian uints), Num Triangles
    ///     (ushort), Num Vertices (ushort), Data Size.
    /// </summary>
    private static void TriShapeHead(NifTestBlockWriter w, int name, int skin, int shader, int alpha, int attributes,
        ushort triangles, ushort vertices, uint dataSize, int[]? extraData = null)
    {
        NifTestBlockLayouts.ObjectNet(w, name, extraData);
        AvObject(w, (0f, 0f, 0f));
        w.F32s(1f, 1.5f, 0f, 2f);
        w.Ref(skin).Ref(shader).Ref(alpha);
        var descriptor = Descriptor(attributes);
        w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
        w.U16(triangles).U16(vertices).U32(dataSize);
    }

    /// <summary>One BSVertexDataSSE in nif.xml order for vertex <paramref name="v" /> (see the type remarks).</summary>
    private static void Vertex(NifTestBlockWriter w, int attributes, int v, Func<int, byte[]>? positionBytes)
    {
        if ((attributes & VertexBit) != 0)
        {
            if (positionBytes is not null)
            {
                w.Bytes(positionBytes(v));
            }
            else
            {
                var (x, y, z) = Positions[v];
                w.F32s(x, y, z);
            }

            if ((attributes & TangentBit) != 0)
            {
                w.F32(BitangentX);
            }
            else
            {
                w.U32(0);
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
            w.U16(Half(1f)).U16(Half(0f)).U16(Half(0f)).U16(Half(0f));
            w.Bytes([0, 0, 0, 0]);
        }

        if ((attributes & EyeBit) != 0)
        {
            w.F32(v == 2 ? 1f : 0f);
        }
    }

    /// <summary>BSDynamicTriShape's tail: Dynamic Data Size (Num Vertices x 16), then Vertices as Vector4 (w = 1).</summary>
    private static void DynamicVertices(NifTestBlockWriter w, int count)
    {
        w.U32((uint)(count * 16));
        for (var v = 0; v < count; v++)
        {
            var (x, y, z) = Positions[v];
            w.F32s(x, y, z, BitangentX);
        }
    }

    /// <summary>
    ///     The SE NiSkinPartition (nif.xml NiSkinPartition and SkinPartition at BS 100): Num Partitions, Data Size, Vertex
    ///     Size, Vertex Desc, Vertex Data (four vertices), then per partition Num Vertices, Num Triangles, Num Bones (1),
    ///     Num Strips (0), Num Weights Per Vertex (4), Bones [0], the vertex map, the weights (1, 0, 0, 0 per vertex), no
    ///     strip lengths, Has Faces and the triangles (shape vertex indices), Has Bone Indices and four zero bytes per
    ///     vertex, LOD Level 0, Global VB 0, Vertex Desc and Triangles Copy (the same triangles).
    /// </summary>
    private static void SkinPartition(NifTestBlockWriter w, int attributes, ushort[][] maps, ushort[][] triangles,
        Func<int, byte[]>? positionBytes = null)
    {
        var stride = Stride(attributes);
        var descriptor = Descriptor(attributes);
        w.U32((uint)maps.Length);
        w.U32((uint)(stride * 4)).U32((uint)stride).U32((uint)descriptor).U32((uint)(descriptor >> 32));
        for (var v = 0; v < 4; v++)
        {
            Vertex(w, attributes, v, positionBytes);
        }

        for (var p = 0; p < maps.Length; p++)
        {
            var map = maps[p];
            w.U16((ushort)map.Length).U16((ushort)(triangles[p].Length / 3)).U16(1).U16(0).U16(4);
            w.U16(0);
            w.Bool(true);
            foreach (var vertex in map)
            {
                w.U16(vertex);
            }

            w.Bool(true);
            foreach (var _ in map)
            {
                w.F32s(1f, 0f, 0f, 0f);
            }

            w.Bool(true);
            foreach (var index in triangles[p])
            {
                w.U16(index);
            }

            w.Bool(true);
            w.Bytes(new byte[map.Length * 4]);
            w.U8(0).Bool(false);
            w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
            foreach (var index in triangles[p])
            {
                w.U16(index);
            }
        }
    }

    /// <summary>BSLightingShaderProperty with the BS 83 fields (nif.xml gives BS 100 the same), field by field.</summary>
    private static void Lighting(NifTestBlockWriter w, NifK4Lighting shader, int textureSet)
    {
        w.U32(shader.ShaderType);
        NifTestBlockLayouts.ObjectNet(w, -1);
        w.U32(shader.Flags1).U32(shader.Flags2);
        w.F32s(shader.UvOffset.U, shader.UvOffset.V, shader.UvScale.U, shader.UvScale.V);
        w.Ref(textureSet);
        w.F32s(shader.EmissiveColor.R, shader.EmissiveColor.G, shader.EmissiveColor.B, shader.EmissiveMultiple);
        w.U32(shader.ClampMode);
        w.F32s(shader.Alpha, shader.RefractionStrength, shader.Glossiness);
        w.F32s(shader.SpecularColor.R, shader.SpecularColor.G, shader.SpecularColor.B, shader.SpecularStrength);
        w.F32s(shader.LightingEffect1, shader.LightingEffect2);
        w.F32s(shader.TypeFields);
    }

    /// <summary>BSEffectShaderProperty with the BS 83 fields (nif.xml gives BS 100 the same; the FO4 tail is BS 130+).</summary>
    private static void Effect(NifTestBlockWriter w, NifK4Effect effect)
    {
        NifTestBlockLayouts.ObjectNet(w, -1);
        w.U32(effect.Flags1).U32(effect.Flags2);
        w.F32s(effect.UvOffset.U, effect.UvOffset.V, effect.UvScale.U, effect.UvScale.V);
        w.SizedString(effect.SourceTexture);
        w.U32(effect.MiscParams);
        w.F32s(effect.Falloff);
        w.F32s(effect.BaseColor);
        w.F32s(effect.BaseColorScale, effect.SoftFalloffDepth);
        w.SizedString(effect.GreyscaleTexture);
    }
}
