using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Skyrim LE (20.2.0.7, user 12, BS 83, little-endian) scenes for the cut-2 package K4 reader tests. Every
///     body is transcribed from nif.xml at BS 83 without NifSchema, so the reader is never compared with its own decoder:
///     NiObjectNET (nif.xml:9049-9080; BSLightingShaderProperty alone stores its Shader Type before the Name), NiAVObject
///     without the Properties list (BS above 34), NiGeometry with its Shader Property and Alpha Property links,
///     NiGeometryData with the Material CRC (BS above 34), BSLightingShaderProperty and BSEffectShaderProperty below BS
///     130, and SkinPartition with its LOD Level and Global VB bytes (BS above 34).
/// </summary>
internal static class NifK4SkyrimFixtures
{
    /// <summary>The default lighting-shader SLSF1: Specular, Own_Emit and ZBuffer_Test.</summary>
    public const uint DefaultFlags1 = 0x8040_0001;

    /// <summary>The default SLSF2: ZBuffer_Write.</summary>
    public const uint DefaultFlags2 = 0x0000_0001;

    /// <summary>The base color path every fixture authors in slot 0.</summary>
    public const string BasePath = @"textures\k4\base.dds";

    /// <summary>The tangent-space normal path every default fixture authors in slot 1.</summary>
    public const string NormalPath = @"textures\k4\base_n.dds";

    /// <summary>The block index of the geometry in <see cref="Scene" />.</summary>
    public const int ShapeBlock = 1;

    /// <summary>The block index of the shader in <see cref="Scene" /> and <see cref="EffectScene" />.</summary>
    public const int ShaderBlock = 3;

    /// <summary>The block index of the texture set in <see cref="Scene" />.</summary>
    public const int TextureSetBlock = 4;

    /// <summary>The block index of the alpha property in <see cref="Scene" /> when one is written.</summary>
    public const int AlphaBlock = 5;

    /// <summary>The three vertices every fixture triangle uses.</summary>
    public static readonly float[] Vertices = [0f, 0f, 0f, 2f, 0f, 0f, 0f, 3f, 0f];

    /// <summary>The fixtures' normals (+Z).</summary>
    public static readonly float[] Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];

    /// <summary>The fixtures' texture coordinates.</summary>
    public static readonly float[] Uvs = [0f, 0f, 1f, 0f, 0f, 1f];

    /// <summary>
    ///     A lighting-shaded scene: 0 BSFadeNode "Root" [1] translated by (1, 2, 3); 1 NiTriShape "Shape" (data 2,
    ///     shader 3, alpha 5 when <paramref name="alphaFlags" /> is given, else none); 2 NiTriShapeData (one triangle,
    ///     normals, UV set 0 unless <paramref name="uvs" /> is false, colors when <paramref name="colors" /> is set); 3
    ///     BSLightingShaderProperty (texture set 4); 4 BSShaderTextureSet; 5 NiAlphaProperty.
    /// </summary>
    public static byte[] Scene(NifK4Lighting? shader = null, ushort? alphaFlags = null, byte threshold = 128,
        bool uvs = true, bool colors = false)
    {
        var spec = shader ?? new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var shape = builder.AddString("Shape");
        builder.AddBlock("BSFadeNode", w => Node(w, root, [ShapeBlock], (1f, 2f, 3f)));
        builder.AddBlock("NiTriShape", w => Geometry(w, shape, 2, -1, ShaderBlock, alphaFlags is null ? -1 : AlphaBlock));
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, uvs, colors));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, TextureSetBlock));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        if (alphaFlags is { } flags)
        {
            builder.AddBlock("NiAlphaProperty", w => NifTestBlockLayouts.AlphaProperty(w, flags, threshold));
        }

        return builder.Build();
    }

    /// <summary>
    ///     An effect-shaded scene: 0 NiNode "Root" [1]; 1 NiTriShape "Shape" (data 2, shader 3, no alpha); 2 NiTriShapeData
    ///     with UV set 0 (and vertex colors when <paramref name="colors" /> is set); 3 BSEffectShaderProperty.
    /// </summary>
    public static byte[] EffectScene(NifK4Effect? effect = null, bool colors = false)
    {
        var spec = effect ?? new NifK4Effect();
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var shape = builder.AddString("Shape");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("NiTriShape", w => Geometry(w, shape, 2, -1, ShaderBlock, -1));
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, true, colors));
        builder.AddBlock("BSEffectShaderProperty", w => Effect(w, spec));
        return builder.Build();
    }

    /// <summary>
    ///     A dismember-skinned scene: 0 NiNode "Root" [1, 2]; 1 NiNode "Bone"; 2 NiTriShape "Body" (data 3, skin 4,
    ///     shader 7); 3 NiTriShapeData; 4 BSDismemberSkinInstance (data 5, partition 6, root 0, bones [1], one body part
    ///     <paramref name="bodyPart" /> with Part Flag 0x0101); 5 NiSkinData (identity, weights 1 on every vertex); 6
    ///     NiSkinPartition (one partition of the three vertices); 7 BSLightingShaderProperty (texture set 8, the
    ///     <paramref name="shader" /> fields, default <see cref="NifK4Lighting" />); 8 BSShaderTextureSet.
    /// </summary>
    public static byte[] SkinnedScene(ushort bodyPart = 32, NifK4Lighting? shader = null)
    {
        var spec = shader ?? new NifK4Lighting();
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var bone = builder.AddString("Bone");
        var body = builder.AddString("Body");
        builder.AddBlock("NiNode", w => Node(w, root, [1, 2], (0f, 0f, 0f)));
        builder.AddBlock("NiNode", w => Node(w, bone, [], (0f, 0f, 1f)));
        builder.AddBlock("NiTriShape", w => Geometry(w, body, 3, 4, 7, -1));
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, true, false));
        builder.AddBlock("BSDismemberSkinInstance", w =>
        {
            NifTestBlockLayouts.SkinInstance(w, 5, 6, 0, [1]);
            NifTestBlockLayouts.DismemberTail(w, [(0x0101, bodyPart)]);
        });
        builder.AddBlock("NiSkinData", w => NifTestBlockLayouts.SkinData(w, NifTestBlockLayouts.Identity,
            (0f, 0f, 0f), 1f, true,
            [
                new NifTestSkinBone
                {
                    Rotation = NifTestBlockLayouts.Identity, Translation = (0f, 0f, -1f), Scale = 1f,
                    BoundingSphere = [0f, 0f, 0f, 4f], Weights = [(0, 1f), (1, 1f), (2, 1f)]
                }
            ]));
        builder.AddBlock("NiSkinPartition", SinglePartition);
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, spec, 8));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, spec.Slots));
        return builder.Build();
    }

    /// <summary>Rigid Prn source with noncommuting authored root/shape transforms and scale.</summary>
    public static byte[] RigidShieldScene(bool parentMetadata = true, uint rootFlags = 0x0E)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("ShieldSource");
        var shape = builder.AddString("ShieldSurface");
        var parent = builder.AddString("Prn");
        var target = builder.AddString("AuthoredParentDecoy"); // Engine's shield branch selects literal Shield.
        builder.AddBlock("NiNode", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, root, parentMetadata ? [5] : []);
            w.U32(rootFlags).F32s(3, 4, 5).F32s(0, -1, 0, 1, 0, 0, 0, 0, 1).F32(2).Ref(-1);
            NifTestBlockLayouts.NodeTail(w, [1]);
        });
        builder.AddBlock("NiTriShape", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, shape);
            w.U32(0x0E).F32s(1, 2, 3).F32s(1, 0, 0, 0, 0, -1, 0, 1, 0).F32(1).Ref(-1);
            w.Ref(2).Ref(-1).U32(0).I32(-1).Bool(false).Ref(3).Ref(-1);
        });
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, true, false));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, new NifK4Lighting(), 4));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, new NifK4Lighting().Slots));
        builder.AddBlock("NiStringExtraData", w => w.StringIndex(parent).StringIndex(target));
        return builder.Build();
    }

    /// <summary>
    ///     A terrain-style segmented shape: 0 NiNode "Root" [1]; 1 BSSegmentedTriShape named <paramref name="shapeName" />
    ///     (data 2, no shader, no alpha, one segment over the triangle); 2 NiTriShapeData. Retail .btr segmented shapes link
    ///     no shader (4,368 of 4,368, receipts/k4-census.json).
    /// </summary>
    public static byte[] Segment(string shapeName = "Shape")
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var shape = builder.AddString(shapeName);
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSSegmentedTriShape", w =>
        {
            Geometry(w, shape, 2, -1, -1, -1);
            NifTestBlockLayouts.SegmentedTail(w, [(0, 0u, 1u)]);
        });
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, true, false));
        return builder.Build();
    }

    /// <summary>
    ///     A BSLODTriShape scene: 0 NiNode "Root" [1]; 1 BSLODTriShape "Lod" (data 2, shader 3, LOD sizes
    ///     <paramref name="lod0" />, <paramref name="lod1" />, <paramref name="lod2" />); 2 NiTriShapeData (one triangle);
    ///     3 BSLightingShaderProperty (texture set 4); 4 BSShaderTextureSet.
    /// </summary>
    public static byte[] LodShape(uint lod0 = 1, uint lod1 = 0, uint lod2 = 0)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var shape = builder.AddString("Lod");
        builder.AddBlock("NiNode", w => Node(w, root, [ShapeBlock], (0f, 0f, 0f)));
        builder.AddBlock("BSLODTriShape", w =>
        {
            Geometry(w, shape, 2, -1, ShaderBlock, -1);
            w.U32(lod0).U32(lod1).U32(lod2);
        });
        builder.AddBlock("NiTriShapeData", w => TriangleData(w, true, false));
        builder.AddBlock("BSLightingShaderProperty", w => Lighting(w, new NifK4Lighting(), TextureSetBlock));
        builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, new NifK4Lighting().Slots));
        return builder.Build();
    }

    /// <summary>
    ///     A Skyrim-key stream whose only root is an NiControllerSequence (its body is a placeholder: the key is declined
    ///     before any block is decoded).
    /// </summary>
    public static byte[] AnimationStream()
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        return builder.Build();
    }

    /// <summary>The scene of <see cref="Scene" /> written under another user version (a neighboring identity).</summary>
    public static byte[] SceneAtUserVersion(uint userVersion)
    {
        var builder = new NifTestFileBuilder(false, 83, userVersion);
        var root = builder.AddString("Root");
        builder.AddBlock("BSFadeNode", w => Node(w, root, [], (0f, 0f, 0f)));
        return builder.Build();
    }

    /// <summary>
    ///     A BS 83 NiNode-subclass body: NiObjectNET, NiAVObject (Flags uint, TRS, Collision; no Properties above BS 34),
    ///     then Num Children + Children and Num Effects + Effects (below BS 130).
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
    ///     NiGeometry at BS 83 (nif.xml:9886-9927): Data, Skin Instance, MaterialData (no materials, active -1, no update),
    ///     Shader Property, Alpha Property.
    /// </summary>
    private static void Geometry(NifTestBlockWriter w, int name, int data, int skin, int shader, int alpha)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w, (0f, 0f, 0f));
        w.Ref(data).Ref(skin);
        w.U32(0).I32(-1).Bool(false);
        w.Ref(shader).Ref(alpha);
    }

    /// <summary>
    ///     NiTriShapeData at BS 83: Group ID, Num Vertices, Keep and Compress Flags, Has Vertices + Vertices, BS Data Flags
    ///     (bit 0 for UV set 0), Material CRC (BS above 34), Has Normals + Normals, Bounding Sphere, Has Vertex Colors +
    ///     Color4 colors, the UV set, Consistency Flags, Additional Data, then the one-triangle NiTriShapeData tail.
    /// </summary>
    private static void TriangleData(NifTestBlockWriter w, bool uvs, bool colors)
    {
        w.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(Vertices);
        w.U16(uvs ? (ushort)1 : (ushort)0).U32(0);
        w.Bool(true).F32s(Normals);
        w.F32s(1f, 1f, 0f, 2f);
        w.Bool(colors);
        if (colors)
        {
            w.F32s(1f, 0f, 0f, 0.5f, 0f, 1f, 0f, 0.5f, 0f, 0f, 1f, 0.5f);
        }

        if (uvs)
        {
            w.F32s(Uvs);
        }

        w.U16(0x4000).Ref(-1);
        NifTestBlockLayouts.TriShapeDataTail(w, [0, 1, 2]);
    }

    /// <summary>BSLightingShaderProperty at BS 83, field by field (see <see cref="NifK4Lighting" />).</summary>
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

    /// <summary>BSEffectShaderProperty at BS 83, field by field (see <see cref="NifK4Effect" />).</summary>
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

    /// <summary>
    ///     NiSkinPartition at BS 83: one partition (3 vertices, 1 triangle, 1 bone, no strips, 1 weight per vertex), Bones
    ///     [0], the vertex map 0-2, weights 1, the triangle, bone indices 0, then LOD Level 0 and Global VB 1 (BS above 34).
    /// </summary>
    private static void SinglePartition(NifTestBlockWriter w)
    {
        w.U32(1);
        w.U16(3).U16(1).U16(1).U16(0).U16(1);
        w.U16(0);
        w.Bool(true).U16(0).U16(1).U16(2);
        w.Bool(true).F32s(1f, 1f, 1f);
        w.Bool(true).U16(0).U16(1).U16(2);
        w.Bool(true).Bytes([0, 0, 0]);
        w.U8(0).Bool(true);
    }
}
