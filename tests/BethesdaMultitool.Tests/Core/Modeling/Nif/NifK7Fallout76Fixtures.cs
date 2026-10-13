using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Fallout 76 (20.2.0.7, user 12, BS 155, little-endian) scenes for the cut-2 package K7 reader tests.
///     Every body is transcribed from nif.xml at BS 155 without NifSchema, so the reader is never compared with its own
///     decoder: the BSStreamHeader of BS 155 (Author, the uint Unknown Int in place of Process Script, Export Script,
///     Max Filepath: <see cref="NifTestFileBuilder" />); NiNode without Num Effects; NiAVObject without the Properties
///     list; BSTriShape (Bounding Sphere, then the BS 155 Bounding Box: center and half-extents, then Skin, Shader
///     Property and Alpha Property links, the 64-bit Vertex Desc, the uint Num Triangles, the ushort Num Vertices, Data
///     Size, then the vertex data and triangles when Data Size is above 0); the Fallout 4 BSVertexData (a HalfVector3
///     position with a half-float bitangent X, or an unused ushort, unless Full_Precision is set; then half-float UV,
///     byte normal plus bitangent Y, byte tangent plus bitangent Z, byte color, four half-float Bone Weights and four
///     byte Bone Indices); BSSubIndexTriShape's segments; BSSkin::Instance and BSSkin::BoneData; and the BS 155 shaders
///     (<see cref="NifK7Lighting" />, <see cref="NifK7Effect" />), whose data is stored only when the Name holds no
///     string, with a fifteen-slot BSShaderTextureSet.
/// </summary>
internal static class NifK7Fallout76Fixtures
{
    /// <summary>The Fallout 76 BS stream version.</summary>
    public const uint BsVersion = 155;

    /// <summary>The static attribute set: Vertex, UVs, Normals, Tangents, Vertex_Colors (half positions).</summary>
    public const int StaticAttributes = NifK6Fallout4Fixtures.StaticAttributes;

    /// <summary>The skinned attribute set: Vertex, UVs, Normals, Tangents, Skinned (half positions).</summary>
    public const int SkinnedAttributes = NifK6Fallout4Fixtures.SkinnedAttributes;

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

    /// <summary>The Bounding Box every fixture shape stores: center (1, 1.5, 0), half-extents (1, 1.5, 0).</summary>
    public static readonly float[] BoundingBox = [1f, 1.5f, 0f, 1f, 1.5f, 0f];

    /// <summary>
    ///     A static, lighting-shaded scene: 0 BSFadeNode "Root" [1] translated by (1, 2, 3); 1
    ///     <paramref name="shapeType" /> "Shape" (shader 2, alpha 4 when <paramref name="alphaFlags" /> is given)
    ///     storing the first three vertices of <see cref="NifK6Fallout4Fixtures.Positions" /> with
    ///     <paramref name="attributes" /> and one triangle (0, 1, 2); 2 BSLightingShaderProperty (data when its Name holds
    ///     no string, then texture set 3); 3 BSShaderTextureSet (fifteen slots); 4 NiAlphaProperty.
    ///     <paramref name="boundingBox" /> false omits the BS 155 Bounding Box (a counterfactual: the Fallout 4 layout of
    ///     the same shape). A BSSubIndexTriShape stores one segment covering the triangle and no shared data.
    ///     <paramref name="rootType" /> names the root's type: BSFadeNode, or BSLeafAnimNode (an NiNode with no fields of
    ///     its own in nif.xml) for the tree-animation ancestry.
    /// </summary>
    public static byte[] Scene(int attributes = StaticAttributes, NifK7Lighting? shader = null,
        ushort? alphaFlags = null, string shapeType = "BSTriShape", bool boundingBox = true,
        string rootType = "BSFadeNode")
    {
        var spec = shader ?? new NifK7Lighting();
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var shaderName = spec.Name is null ? -1 : builder.AddString(spec.Name);
        var rootMaterial = spec.RootMaterial.Length > 0 ? builder.AddString(spec.RootMaterial) : -1;
        builder.AddBlock(rootType, w => Node(w, root, [ShapeBlock], (1f, 2f, 3f)));
        builder.AddBlock(shapeType, w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, alphaFlags is null ? -1 : 4, attributes, 1, 3,
                (uint)(NifK6Fallout4Fixtures.Stride(attributes) * 3 + 6), boundingBox);
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, null);
            }

            w.U16(0).U16(1).U16(2);
            if (shapeType == "BSSubIndexTriShape")
            {
                // Num Primitives 1, Num Segments 1, Total Segments 1; segment: Start Index 0, Num Primitives 1, Parent
                // Array Index 0xFFFFFFFF, no sub-segments. Num Segments equals Total Segments: no Segment Data.
                w.U32(1).U32(1).U32(1);
                w.U32(0).U32(1).U32(0xFFFFFFFF).U32(0);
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
    ///     An effect-shaded scene: 0 NiNode "Root" [1]; 1 BSTriShape "Shape" (shader 2) with the static attributes; 2
    ///     BSEffectShaderProperty (data when its Name holds no string).
    /// </summary>
    public static byte[] EffectScene(NifK7Effect? effect = null)
    {
        var spec = effect ?? new NifK7Effect();
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        var shaderName = spec.Name is null ? -1 : builder.AddString(spec.Name);
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, ShaderBlock, -1, StaticAttributes, 1, 3,
                (uint)(NifK6Fallout4Fixtures.Stride(StaticAttributes) * 3 + 6), true);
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
    ///     BSTriShape "Body" (skin 4, shader 6) storing three vertices with <paramref name="attributes" />, the lanes of
    ///     <see cref="NifK6Fallout4Fixtures.Lanes" /> (vertex 2's first Bone Index replaced by
    ///     <paramref name="vertex2Bone" />) and one triangle; 4 BSSkin::Instance (Skeleton Root 0, Data 5, Bones [1, 2],
    ///     Scales two (1, 1, 1)); 5 BSSkin::BoneData: bone 0 the identity rotation, translation (0, 0, -1), scale 1;
    ///     bone 1 a quarter turn about Z, translation (1, 2, 3), scale 2; each with a Bounding Sphere (0, 0, 0, 4); 6
    ///     BSLightingShaderProperty with data (texture set 7); 7 BSShaderTextureSet.
    /// </summary>
    public static byte[] SkinnedScene(int attributes = SkinnedAttributes, byte vertex2Bone = 1)
    {
        var spec = new NifK7Lighting();
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var boneA = builder.AddString("Bone A");
        var boneB = builder.AddString("Bone B");
        var body = builder.AddString("Body");
        builder.AddBlock("NiNode", w => Node(w, root, [1, 2, SkinnedShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("NiNode", w => Node(w, boneA, [], (0f, 0f, 1f)));
        builder.AddBlock("NiNode", w => Node(w, boneB, [], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, body, SkinInstanceBlock, 6, -1, attributes, 1, 3,
                (uint)(NifK6Fallout4Fixtures.Stride(attributes) * 3 + 6), true);
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, v == 2 ? vertex2Bone : null);
            }

            w.U16(0).U16(1).U16(2);
        });
        builder.AddBlock("BSSkin::Instance", w =>
        {
            w.Ref(0).Ref(BoneDataBlock);
            w.U32(2).Ref(1).Ref(2);
            w.U32(2).F32s(1f, 1f, 1f, 1f, 1f, 1f);
        });
        builder.AddBlock("BSSkin::BoneData", w =>
        {
            w.U32(2);
            w.F32s(0f, 0f, 0f, 4f).F32s(NifK6Fallout4Fixtures.Identity).F32s(0f, 0f, -1f).F32(1f);
            w.F32s(0f, 0f, 0f, 4f).F32s(NifK6Fallout4Fixtures.QuarterTurnAboutZ).F32s(1f, 2f, 3f).F32(2f);
        });
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, -1, -1, 7));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        return builder.Build();
    }

    /// <summary>
    ///     A terrain-style shape at BS 155 (the Vertex-and-UVs shape of the Fallout 4 .btr files; the Fallout 76 .bto
    ///     files store BSSubIndexTriShape with Vertex, UVs, Normals and Tangents, or Vertex alone, under a
    ///     BSMultiBoundNode): 0 NiNode "Root" [1]; 1 BSTriShape "Land" (no shader) storing the first three vertices with
    ///     Vertex and UVs (half positions and UVs, a 12-byte vertex) and one triangle.
    /// </summary>
    public static byte[] TerrainScene()
    {
        const int attributes = NifK6Fallout4Fixtures.TerrainAttributes;
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Land");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w =>
        {
            TriShapeHead(w, name, -1, -1, -1, attributes, 1, 3,
                (uint)(NifK6Fallout4Fixtures.Stride(attributes) * 3 + 6), true);
            for (var v = 0; v < 3; v++)
            {
                Vertex(w, attributes, v, null);
            }

            w.U16(0).U16(1).U16(2);
        });
        return builder.Build();
    }

    /// <summary>
    ///     A shape that stores no vertex data (Data Size 0): 0 NiNode "Root" [1]; 1 BSTriShape "Shape" (no shader)
    ///     declaring three vertices and one triangle.
    /// </summary>
    public static byte[] EmptyShapeScene()
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var root = builder.AddString("Root");
        var name = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSTriShape", w => TriShapeHead(w, name, -1, -1, -1, StaticAttributes, 1, 3, 0, true));
        return builder.Build();
    }

    /// <summary>A Fallout 76 stream whose only root is an NiControllerSequence (declined before any block decodes).</summary>
    public static byte[] AnimationStream()
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        return builder.Build();
    }

    /// <summary>A one-node scene at a BS 155 identity, or under another identity (a neighboring key).</summary>
    public static byte[] RootOnly(uint bsVersion = BsVersion, uint userVersion = 12, bool bigEndian = false)
    {
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, userVersion);
        var root = builder.AddString("Root");
        builder.AddBlock("BSFadeNode", w => Node(w, root, [], (0f, 0f, 0f)));
        return builder.Build();
    }

    /// <summary>
    ///     A NiNode-subclass body at BS 155: NiObjectNET, NiAVObject (Flags uint, TRS, Collision; no Properties), then
    ///     Num Children + Children (no Num Effects: nif.xml stores it below BS 130 only).
    /// </summary>
    private static void Node(NifTestBlockWriter w, int name, int[] children, (float X, float Y, float Z) translation)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        w.U32(0x0E).F32s(translation.X, translation.Y, translation.Z);
        w.F32s(NifK6Fallout4Fixtures.Identity);
        w.F32(1f).Ref(-1);
        w.U32((uint)children.Length);
        foreach (var child in children)
        {
            w.Ref(child);
        }
    }

    /// <summary>
    ///     The BSTriShape fields before its vertex data (nif.xml BSTriShape at BS 155): NiObjectNET, NiAVObject, Bounding
    ///     Sphere (center (1, 1.5, 0), radius 2), Bounding Box (<see cref="BoundingBox" />; omitted when
    ///     <paramref name="boundingBox" /> is false, the counterfactual), Skin, Shader Property, Alpha Property, Vertex
    ///     Desc (two little-endian uints), Num Triangles (uint), Num Vertices (ushort), Data Size.
    /// </summary>
    private static void TriShapeHead(NifTestBlockWriter w, int name, int skin, int shader, int alpha, int attributes,
        uint triangles, ushort vertices, uint dataSize, bool boundingBox)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        w.U32(0x0E).F32s(0f, 0f, 0f);
        w.F32s(NifK6Fallout4Fixtures.Identity);
        w.F32(1f).Ref(-1);
        w.F32s(1f, 1.5f, 0f, 2f);
        if (boundingBox)
        {
            w.F32s(BoundingBox);
        }

        w.Ref(skin).Ref(shader).Ref(alpha);
        var descriptor = NifK6Fallout4Fixtures.Descriptor(attributes);
        w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
        w.U32(triangles).U16(vertices).U32(dataSize);
    }

    /// <summary>One BSVertexData in nif.xml order for vertex <paramref name="v" /> (the Fallout 4 struct).</summary>
    private static void Vertex(NifTestBlockWriter w, int attributes, int v, byte? firstBone)
    {
        if ((attributes & NifK6Fallout4Fixtures.VertexBit) != 0)
        {
            var (x, y, z) = NifK6Fallout4Fixtures.Positions[v];
            var tangents = (attributes & NifK6Fallout4Fixtures.TangentBit) != 0;
            if ((attributes & NifK6Fallout4Fixtures.FullPrecisionBit) != 0)
            {
                w.F32s(x, y, z);
                w.U32(tangents ? BitConverter.SingleToUInt32Bits(NifK6Fallout4Fixtures.BitangentX) : 0u);
            }
            else
            {
                w.U16(NifK6Fallout4Fixtures.Half(x)).U16(NifK6Fallout4Fixtures.Half(y))
                    .U16(NifK6Fallout4Fixtures.Half(z));
                w.U16(tangents ? NifK6Fallout4Fixtures.Half(NifK6Fallout4Fixtures.BitangentX) : (ushort)0);
            }
        }

        if ((attributes & NifK6Fallout4Fixtures.UvBit) != 0)
        {
            w.U16(NifK6Fallout4Fixtures.Half(NifK6Fallout4Fixtures.Uvs[v].U))
                .U16(NifK6Fallout4Fixtures.Half(NifK6Fallout4Fixtures.Uvs[v].V));
        }

        if ((attributes & NifK6Fallout4Fixtures.NormalBit) != 0)
        {
            w.Bytes(NifK6Fallout4Fixtures.NormalBytes).U8(NifK6Fallout4Fixtures.BitangentYz);
        }

        if ((attributes & (NifK6Fallout4Fixtures.NormalBit | NifK6Fallout4Fixtures.TangentBit)) ==
            (NifK6Fallout4Fixtures.NormalBit | NifK6Fallout4Fixtures.TangentBit))
        {
            w.Bytes(NifK6Fallout4Fixtures.TangentBytes).U8(NifK6Fallout4Fixtures.BitangentYz);
        }

        if ((attributes & NifK6Fallout4Fixtures.ColorBit) != 0)
        {
            var (r, g, b, a) = NifK6Fallout4Fixtures.Colors[v];
            w.U8(r).U8(g).U8(b).U8(a);
        }

        if ((attributes & NifK6Fallout4Fixtures.SkinnedBit) != 0)
        {
            var (weights, bones) = NifK6Fallout4Fixtures.Lanes[v];
            foreach (var weight in weights)
            {
                w.U16(NifK6Fallout4Fixtures.Half(weight));
            }

            var stored = (byte[])bones.Clone();
            if (firstBone is { } replacement)
            {
                stored[0] = replacement;
            }

            w.Bytes(stored);
        }
    }

    /// <summary>BSLightingShaderProperty at BS 155, field by field (see <see cref="NifK7Lighting" />).</summary>
    private static void Lighting(NifTestBlockWriter w, NifK7Lighting shader, int name, int rootMaterial, int textureSet)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        if (!string.IsNullOrEmpty(shader.Name))
        {
            return;
        }

        w.U32(shader.ShaderType);
        w.U32((uint)shader.Flags1.Length).U32((uint)shader.Flags2.Length);
        foreach (var flag in shader.Flags1)
        {
            w.U32(flag);
        }

        foreach (var flag in shader.Flags2)
        {
            w.U32(flag);
        }

        w.F32s(shader.UvOffset.U, shader.UvOffset.V, shader.UvScale.U, shader.UvScale.V);
        w.Ref(textureSet);
        w.F32s(shader.EmissiveColor.R, shader.EmissiveColor.G, shader.EmissiveColor.B, shader.EmissiveMultiple);
        w.StringIndex(rootMaterial);
        w.U32(shader.ClampMode);
        w.F32s(shader.Alpha, shader.RefractionStrength, shader.Smoothness);
        w.F32s(shader.SpecularColor.R, shader.SpecularColor.G, shader.SpecularColor.B, shader.SpecularStrength);
        w.F32s(shader.GrayscaleToPaletteScale, shader.FresnelPower);
        w.F32s(shader.Wetness);
        w.F32s(shader.Luminance);
        w.U8(0).U8(0);
        w.F32s(shader.TypeFloats);
    }

    /// <summary>BSEffectShaderProperty at BS 155, field by field (see <see cref="NifK7Effect" />).</summary>
    private static void Effect(NifTestBlockWriter w, NifK7Effect effect, int name)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        if (!string.IsNullOrEmpty(effect.Name))
        {
            return;
        }

        w.U32((uint)effect.Flags1.Length).U32((uint)effect.Flags2.Length);
        foreach (var flag in effect.Flags1)
        {
            w.U32(flag);
        }

        foreach (var flag in effect.Flags2)
        {
            w.U32(flag);
        }

        w.F32s(effect.UvOffset.U, effect.UvOffset.V, effect.UvScale.U, effect.UvScale.V);
        w.SizedString(effect.SourceTexture);
        w.U32(effect.MiscParams);
        w.F32s(effect.Falloff);
        w.F32(effect.RefractionPower);
        w.F32s(effect.BaseColor);
        w.F32s(effect.BaseColorScale, effect.SoftFalloffDepth);
        w.SizedString(effect.GreyscaleTexture);
        w.SizedString(effect.EnvMapTexture).SizedString(effect.NormalTexture).SizedString(effect.EnvMaskTexture);
        w.F32(effect.EnvironmentMapScale);
        w.SizedString(effect.ReflectanceTexture).SizedString(effect.LightingTexture);
        w.F32s(effect.EmittanceColor.R, effect.EmittanceColor.G, effect.EmittanceColor.B);
        w.SizedString(effect.EmitGradientTexture);
        w.F32s(effect.Luminance);
    }
}
