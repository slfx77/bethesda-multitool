using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K8 fixtures: NetImmerse 4.0.0.2 streams (Morrowind) hand-laid from nif.xml's 4.0.0.2 fields, never
///     through NifSchema, NifParser or the decoder. The header is the header line, the version and Num Blocks; each block
///     is its type name (a uint32 length and the ASCII name) followed by its body; the footer is Num Roots and the Roots. A
///     bool is 32 bits at this version (nif.xml: "32-bit up to and including 4.0.0.2"), stored here as
///     <see cref="TrueBool" />, a non-0/1 value as Morrowind's own files store it (its Has flags hold pointer-like values),
///     and every string is an inline uint32-length string. The byte layouts were checked against an independent nif.xml
///     walk (TestOutput/cut2-k8-morrowind-reader-20261013/scratch/k8_fixture_mirror.py).
/// </summary>
internal static class NifK8MorrowindFixtures
{
    /// <summary>The header line of the version.</summary>
    public const string HeaderLine = "NetImmerse File Format, Version 4.0.0.2";

    /// <summary>The binary version.</summary>
    public const uint Version = 0x04000002;

    /// <summary>The value a set 32-bit bool holds in these fixtures (not 1, as in the retail files).</summary>
    public const uint TrueBool = 0x00BEEF00;

    /// <summary>The fixture's base texture name, authored with the .tga extension the retail files mostly use.</summary>
    public const string BaseTextureName = "Tx_k8_base.tga";

    /// <summary>The three corners of every fixture triangle.</summary>
    public static readonly Vector3[] Positions = [new(0, 0, 0), new(2, 0, 0), new(0, 3, 0)];

    /// <summary>The fixture triangle (one face).</summary>
    public static readonly ushort[] Triangle = [0, 1, 2];

    /// <summary>The first UV set.</summary>
    public static readonly Vector2[] Uv0 = [new(0, 0), new(1, 0), new(0, 1)];

    /// <summary>The second UV set (distinct from the first).</summary>
    public static readonly Vector2[] Uv1 = [new(0.25f, 0.5f), new(0.75f, 0.5f), new(0.25f, 1)];

    /// <summary>A body nif.xml cannot walk for any block type (no count, length or link fits in it).</summary>
    private static readonly byte[] UnwalkableBody = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>
    ///     The scene the scope, scene and material tests share: a root NiNode with one textured NiTriShape and, as the
    ///     options say, a RootCollisionNode hull and the optional properties.
    /// </summary>
    public static byte[] Scene(NifK8SceneOptions? options = null)
    {
        var o = options ?? new NifK8SceneOptions();
        var s = new NifK8Stream();
        var root = s.Reserve();
        var shape = s.Reserve();
        var data = s.Reserve();
        var properties = new List<int>();
        var texturing = s.Reserve();
        properties.Add(texturing);
        var material = s.Reserve();
        properties.Add(material);
        var source = s.Reserve();
        var darkSource = o.DarkMap ? s.Reserve() : -1;
        if (o.AlphaFlags is { } alpha)
        {
            properties.Add(s.Add("NiAlphaProperty", w => Alpha(w, alpha, o.AlphaThreshold)));
        }

        if (o.ZBufferFlags is { } zBuffer)
        {
            properties.Add(s.Add("NiZBufferProperty", w => FlagsProperty(w, zBuffer)));
        }

        if (o.VertexColor is { } vertexColor)
        {
            properties.Add(s.Add("NiVertexColorProperty",
                w => VertexColor(w, vertexColor.Flags, vertexColor.VertexMode, vertexColor.LightingMode)));
        }

        if (o.SpecularFlags is { } specular)
        {
            properties.Add(s.Add("NiSpecularProperty", w => FlagsProperty(w, specular)));
        }

        var children = new List<int> { shape };
        if (o.Collision)
        {
            var hull = s.Reserve();
            var hullData = s.Reserve();
            s.Set(hull, "NiTriShape", w => TriShape(w, "", hullData, [], flags: 4));
            s.Set(hullData, "NiTriShapeData", w => TriShapeData(w, Positions, null, null, [], Triangle));
            if (o.CollisionUnderRoot)
            {
                children.Add(hull);
            }
            else
            {
                children.Add(s.Add("RootCollisionNode", w => Node(w, "", [hull], [], 3)));
            }
        }

        if (o.AvoidNode)
        {
            var avoid = s.Reserve();
            var avoidShape = s.Reserve();
            var avoidData = s.Reserve();
            s.Set(avoidShape, "NiTriShape", w => TriShape(w, "Avoid", avoidData, []));
            s.Set(avoidData, "NiTriShapeData", w => TriShapeData(w, Positions, null, null, [Uv0], Triangle));
            s.Set(avoid, "AvoidNode", w => Node(w, "", [avoidShape], [], 10));
            children.Add(avoid);
        }

        var textKeys = o.TextKeys is { } keys ? s.Add("NiTextKeyExtraData", w => TextKeyExtraData(w, keys)) : -1;
        s.Set(root, "NiNode", w => Node(w, "Root", children.ToArray(), [], extraData: textKeys));
        s.Set(shape, "NiTriShape", w => TriShape(w, "Shape", data, properties.ToArray()));
        Vector2[][] uvSets = o.UvSets switch
        {
            0 => [],
            1 => [Uv0],
            _ => [Uv0, Uv1]
        };
        s.Set(data, "NiTriShapeData", w => TriShapeData(w, Positions, [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            [new Vector4(1, 0, 0, 1), new Vector4(0, 1, 0, 1), new Vector4(0, 0, 1, 0.5f)], uvSets, Triangle,
            o.HasFlagValue));
        (int Source, uint Clamp, uint Filter, uint UvSet)? dark = null;
        if (o.DarkMap)
        {
            dark = (darkSource, 3u, 2u, 1u);
        }

        s.Set(texturing, "NiTexturingProperty", w => Texturing(w, o.ApplyMode, (source, o.BaseClamp, 2u, 0u), dark));
        s.Set(material, "NiMaterialProperty", w => Material(w, "Material #1", o.Specular));
        s.Set(source, "NiSourceTexture", w => SourceTexture(w, o.TextureName));
        if (o.DarkMap)
        {
            s.Set(darkSource, "NiSourceTexture", w => SourceTexture(w, "Tx_k8_dark.tga"));
        }

        return s.Build(root);
    }

    /// <summary>
    ///     A skinned scene: Root > Bip01 (at the origin) > Bip01 Spine (10 above it), and the NiTriShape "Body" with an
    ///     NiSkinInstance over those two bones. Vertex 0 is weighted 0.75 / 0.25, vertex 1 1.0 / -, vertex 2 0.5 / 0.5 (two
    ///     entries at most, so the stride is 2). The inverse binds are the bones' inverse rest worlds (a bind pose).
    ///     <paramref name="swapBones" /> lists the bones in the opposite order in the skin instance and its data, which
    ///     swaps the joints the weights name.
    /// </summary>
    public static byte[] SkinnedScene(bool swapBones = false)
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var hip = s.Reserve();
        var spine = s.Reserve();
        var shape = s.Reserve();
        var data = s.Reserve();
        var instance = s.Reserve();
        var skin = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [hip, shape], []));
        s.Set(hip, "NiNode", w => Node(w, "Bip01", [spine], []));
        s.Set(spine, "NiNode", w => Node(w, "Bip01 Spine", [], [], translation: new Vector3(0, 0, 10)));
        s.Set(shape, "NiTriShape", w => TriShape(w, "Body", data, [], skin: instance));
        s.Set(data, "NiTriShapeData",
            w => TriShapeData(w, Positions, [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ], null, [Uv0], Triangle));
        var hipBone = (new Vector3(0, 0, 0), new (ushort, float)[] { (0, 0.75f), (1, 1f), (2, 0.5f) });
        var spineBone = (new Vector3(0, 0, -10), new (ushort, float)[] { (0, 0.25f), (2, 0.5f) });
        s.Set(instance, "NiSkinInstance", w => SkinInstance(w, skin, root, swapBones ? [spine, hip] : [hip, spine]));
        s.Set(skin, "NiSkinData", w => SkinData(w, swapBones ? [spineBone, hipBone] : [hipBone, spineBone]));
        return s.Build(root);
    }

    /// <summary>
    ///     A shape driven by an NiGeomMorpherController whose NiMorphData stores the base (the positions) and one target
    ///     (+1 along Z on every vertex), declaring and storing <paramref name="declaredVertices" /> vectors per morph (a
    ///     count other than the shape's 3 stays a valid file; the base is padded with zero vectors).
    /// </summary>
    public static byte[] MorphScene(uint declaredVertices = 3)
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var shape = s.Reserve();
        var data = s.Reserve();
        var morpher = s.Reserve();
        var morphs = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [shape], []));
        s.Set(shape, "NiTriShape", w => TriShape(w, "Head", data, [], controller: morpher));
        s.Set(data, "NiTriShapeData", w => TriShapeData(w, Positions, null, null, [Uv0], Triangle));
        s.Set(morpher, "NiGeomMorpherController", w =>
        {
            TimeController(w, shape);
            w.Write(morphs);
            w.Write((byte)1); // Always Update.
        });
        var count = (int)declaredVertices;
        var basis = Enumerable.Range(0, count).Select(i => i < Positions.Length ? Positions[i] : Vector3.Zero).ToArray();
        var target = Enumerable.Repeat(Vector3.UnitZ, count).ToArray();
        s.Set(morphs, "NiMorphData", w => MorphData(w, declaredVertices, [basis, target]));
        return s.Build(root);
    }

    /// <summary>
    ///     The controllers a 4.0.0.2 scene stores before interpolators existed: an NiKeyframeController (NiKeyframeData) on
    ///     the root, an NiAlphaController (NiFloatData) on the shape's material and an NiUVController (NiUVData) on the
    ///     shape. Block indices: root 0, shape 1, data 2, texturing 3, material 4, source texture 5, keyframe controller 6,
    ///     keyframe data 7, alpha controller 8, float data 9, UV controller 10, UV data 11.
    /// </summary>
    public static byte[] ControllerScene()
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var shape = s.Reserve();
        var data = s.Reserve();
        var texturing = s.Reserve();
        var material = s.Reserve();
        var source = s.Reserve();
        var keyframe = s.Reserve();
        var keyframeData = s.Reserve();
        var alpha = s.Reserve();
        var floatData = s.Reserve();
        var uv = s.Reserve();
        var uvData = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [shape], [], controller: keyframe));
        s.Set(shape, "NiTriShape", w => TriShape(w, "Shape", data, [texturing, material], controller: uv));
        s.Set(data, "NiTriShapeData", w => TriShapeData(w, Positions, null, null, [Uv0], Triangle));
        s.Set(texturing, "NiTexturingProperty", w => Texturing(w, 2, (source, 3u, 2u, 0u), null));
        s.Set(material, "NiMaterialProperty", w => Material(w, "Material #1", Vector3.Zero, controller: alpha));
        s.Set(source, "NiSourceTexture", w => SourceTexture(w, BaseTextureName));
        s.Set(keyframe, "NiKeyframeController", w =>
        {
            TimeController(w, root);
            w.Write(keyframeData);
        });
        s.Set(keyframeData, "NiKeyframeData", w =>
        {
            w.Write(0u); // Num Rotation Keys
            w.Write(0u); // Translations: Num Keys
            w.Write(0u); // Scales: Num Keys
        });
        s.Set(alpha, "NiAlphaController", w =>
        {
            TimeController(w, material);
            w.Write(floatData);
        });
        s.Set(floatData, "NiFloatData", w => w.Write(0u)); // Data: Num Keys
        s.Set(uv, "NiUVController", w =>
        {
            TimeController(w, shape);
            w.Write((ushort)0); // Texture Set
            w.Write(uvData);
        });
        s.Set(uvData, "NiUVData", w =>
        {
            for (var group = 0; group < 4; group++)
            {
                w.Write(0u); // UV Groups[group]: Num Keys
            }
        });
        return s.Build(root);
    }

    /// <summary>
    ///     A root NiNode over one NiBillboardNode "Sprite" whose Flags hold the given billboard mode in bits 5 and 6 (and
    ///     bits 1 and 3, as retail's 10 and 74 do), over the textured shape.
    /// </summary>
    public static byte[] BillboardScene(int mode)
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var sprite = s.Reserve();
        var quad = s.Reserve();
        var data = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [sprite], []));
        s.Set(sprite, "NiBillboardNode", w => Node(w, "Sprite", [quad], [], (ushort)(10 | (mode << 5))));
        s.Set(quad, "NiTriShape", w => TriShape(w, "Quad", data, []));
        s.Set(data, "NiTriShapeData", w => TriShapeData(w, Positions, null, null, [Uv0], Triangle));
        return s.Build(root);
    }

    /// <summary>A root NiNode over an NiCamera, as Morrowind's first-person skeleton files place theirs.</summary>
    public static byte[] CameraScene()
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var camera = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [camera], []));
        s.Set(camera, "NiCamera", w =>
        {
            AvObject(w, "Camera", 4, Vector3.Zero, [], -1);
            foreach (var value in new[] { -0.767f, 0.767f, 0.575f, -0.575f, 1f, 5000f, 0f, 1f, 1f, 0f, 1f })
            {
                w.Write(value); // Frustum Left to Far, Viewport Left to Bottom, LOD Adjust.
            }

            w.Write(-1); // Scene
            w.Write(0u); // Num Screen Polygons
        });
        return s.Build(root);
    }

    /// <summary>A .kf stream: an NiSequenceStreamHelper root with an NiKeyframeController and its empty NiKeyframeData.</summary>
    public static byte[] KfStream()
    {
        var s = new NifK8Stream();
        var helper = s.Reserve();
        var controller = s.Reserve();
        var data = s.Reserve();
        s.Set(helper, "NiSequenceStreamHelper", w => ObjectNet(w, "Idle", controller: controller));
        s.Set(controller, "NiKeyframeController", w =>
        {
            TimeController(w, -1);
            w.Write(data);
        });
        s.Set(data, "NiKeyframeData", w =>
        {
            w.Write(0u);
            w.Write(0u);
            w.Write(0u);
        });
        return s.Build(helper);
    }

    /// <summary>
    ///     A file whose block <paramref name="index" /> names <paramref name="type" /> over a body nif.xml could not walk
    ///     (eight 0xFF bytes): a type declined before it is walked never reads that body. The other block is a root NiNode
    ///     (block 0 when <paramref name="index" /> is 1).
    /// </summary>
    public static byte[] WithUnwalkableBlock(string type, int index)
    {
        var s = new NifK8Stream();
        var first = s.Reserve();
        var second = s.Reserve();
        var unwalkable = index == 0 ? first : second;
        var root = index == 0 ? second : first;
        s.Set(unwalkable, type, w => w.Write(UnwalkableBody));
        s.Set(root, "NiNode", w => Node(w, "Root", [], []));
        return s.Build(root);
    }

    // ---- block bodies (nif.xml, 4.0.0.2) -------------------------------------------------------------------------

    /// <summary>An inline string: a uint32 length and the ASCII bytes (nif.xml string = SizedString until 20.0.0.5).</summary>
    public static void String(BinaryWriter w, string text)
    {
        w.Write((uint)text.Length);
        w.Write(Encoding.ASCII.GetBytes(text));
    }

    /// <summary>NiObjectNET at 4.0.0.2: Name, Extra Data (a single link), Controller.</summary>
    public static void ObjectNet(BinaryWriter w, string name, int extraData = -1, int controller = -1)
    {
        String(w, name);
        w.Write(extraData);
        w.Write(controller);
    }

    /// <summary>
    ///     NiAVObject at 4.0.0.2: NiObjectNET, Flags (ushort), Translation, Rotation (identity), Scale, Velocity, the
    ///     Properties list and Has Bounding Volume (a 32-bit bool, clear).
    /// </summary>
    public static void AvObject(BinaryWriter w, string name, ushort flags, Vector3 translation, int[] properties,
        int controller, int extraData = -1)
    {
        ObjectNet(w, name, extraData, controller);
        w.Write(flags);
        Vector(w, translation);
        foreach (var value in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 })
        {
            w.Write(value);
        }

        w.Write(1f); // Scale
        Vector(w, Vector3.Zero); // Velocity
        w.Write((uint)properties.Length);
        foreach (var property in properties)
        {
            w.Write(property);
        }

        w.Write(0u); // Has Bounding Volume
    }

    /// <summary>NiNode at 4.0.0.2: NiAVObject, Children, Effects (none).</summary>
    public static void Node(BinaryWriter w, string name, int[] children, int[] properties, ushort flags = 12,
        Vector3 translation = default, int controller = -1, int extraData = -1)
    {
        AvObject(w, name, flags, translation, properties, controller, extraData);
        w.Write((uint)children.Length);
        foreach (var child in children)
        {
            w.Write(child);
        }

        w.Write(0u); // Num Effects
    }

    /// <summary>NiTriShape at 4.0.0.2: NiAVObject, Data, Skin Instance.</summary>
    public static void TriShape(BinaryWriter w, string name, int data, int[] properties, int skin = -1,
        int controller = -1, ushort flags = 4)
    {
        AvObject(w, name, flags, Vector3.Zero, properties, controller);
        w.Write(data);
        w.Write(skin);
    }

    /// <summary>
    ///     NiTriShapeData at 4.0.0.2: Num Vertices (ushort), Has Vertices and the Vertices, Has Normals and the Normals, the
    ///     Bounding Sphere, Has Vertex Colors and the colors, Data Flags (the UV set count in its low six bits), Has UV, the
    ///     UV sets, Num Triangles, Num Triangle Points, the Triangles and Num Match Groups (0). The Has bools hold
    ///     <paramref name="hasValue" /> when set.
    /// </summary>
    public static void TriShapeData(BinaryWriter w, Vector3[] positions, Vector3[]? normals, Vector4[]? colors,
        Vector2[][] uvSets, ushort[] triangles, uint hasValue = TrueBool)
    {
        w.Write((ushort)positions.Length);
        w.Write(hasValue);
        foreach (var position in positions)
        {
            Vector(w, position);
        }

        w.Write(normals is null ? 0u : hasValue);
        foreach (var normal in normals ?? [])
        {
            Vector(w, normal);
        }

        Vector(w, new Vector3(1, 1.5f, 0)); // Bounding Sphere center
        w.Write(2f); // radius
        w.Write(colors is null ? 0u : hasValue);
        foreach (var color in colors ?? [])
        {
            w.Write(color.X);
            w.Write(color.Y);
            w.Write(color.Z);
            w.Write(color.W);
        }

        w.Write((ushort)uvSets.Length); // Data Flags
        w.Write(uvSets.Length > 0 ? hasValue : 0u); // Has UV
        foreach (var set in uvSets)
        {
            foreach (var uv in set)
            {
                w.Write(uv.X);
                w.Write(uv.Y);
            }
        }

        w.Write((ushort)(triangles.Length / 3));
        w.Write((uint)triangles.Length); // Num Triangle Points
        foreach (var index in triangles)
        {
            w.Write(index);
        }

        w.Write((ushort)0); // Num Match Groups
    }

    /// <summary>
    ///     NiTexturingProperty at 4.0.0.2: NiObjectNET, Flags (ushort), Apply Mode, Texture Count 7, then Has and TexDesc for
    ///     Base, Dark, Detail, Gloss and Glow, Has Bump Map (clear) and Has Decal 0 (clear).
    /// </summary>
    public static void Texturing(BinaryWriter w, uint applyMode, (int Source, uint Clamp, uint Filter, uint UvSet)? baseMap,
        (int Source, uint Clamp, uint Filter, uint UvSet)? darkMap)
    {
        ObjectNet(w, "");
        w.Write((ushort)1); // Flags
        w.Write(applyMode);
        w.Write(7u); // Texture Count
        Map(w, baseMap);
        Map(w, darkMap);
        Map(w, null); // Detail
        Map(w, null); // Gloss
        Map(w, null); // Glow
        w.Write(0u); // Has Bump Map Texture
        w.Write(0u); // Has Decal 0 Texture
    }

    /// <summary>NiSourceTexture at 4.0.0.2: NiObjectNET, Use External 1, File Name, Format Prefs, Is Static.</summary>
    public static void SourceTexture(BinaryWriter w, string fileName)
    {
        ObjectNet(w, "");
        w.Write((byte)1); // Use External
        String(w, fileName);
        w.Write(5u); // Pixel Layout
        w.Write(1u); // Use Mipmaps
        w.Write(3u); // Alpha Format
        w.Write((byte)1); // Is Static
    }

    /// <summary>
    ///     NiMaterialProperty at 4.0.0.2: NiObjectNET, Flags, Ambient (0.2, 0.3, 0.4), Diffuse (0.6, 0.7, 0.8), the given
    ///     Specular, Emissive (0, 0, 0), Glossiness 17 and Alpha 1.
    /// </summary>
    public static void Material(BinaryWriter w, string name, Vector3 specular, int controller = -1)
    {
        ObjectNet(w, name, controller: controller);
        w.Write((ushort)1); // Flags
        Vector(w, new Vector3(0.2f, 0.3f, 0.4f));
        Vector(w, new Vector3(0.6f, 0.7f, 0.8f));
        Vector(w, specular);
        Vector(w, Vector3.Zero);
        w.Write(17f);
        w.Write(1f);
    }

    /// <summary>NiAlphaProperty: NiObjectNET, Flags, Threshold.</summary>
    public static void Alpha(BinaryWriter w, ushort flags, byte threshold)
    {
        ObjectNet(w, "");
        w.Write(flags);
        w.Write(threshold);
    }

    /// <summary>A property that stores Flags only (NiZBufferProperty, NiSpecularProperty and the like at 4.0.0.2).</summary>
    public static void FlagsProperty(BinaryWriter w, ushort flags)
    {
        ObjectNet(w, "");
        w.Write(flags);
    }

    /// <summary>
    ///     NiTextKeyExtraData at 4.0.0.2 (nif.xml): NiExtraData's Next Extra Data (none) and Num Bytes (0), then Num Text
    ///     Keys and each key's Time and inline string Value.
    /// </summary>
    public static void TextKeyExtraData(BinaryWriter w, (float Time, string Text)[] keys)
    {
        w.Write(-1); // Next Extra Data
        w.Write(0u); // Num Bytes
        w.Write((uint)keys.Length);
        foreach (var (time, text) in keys)
        {
            w.Write(time);
            String(w, text);
        }
    }

    /// <summary>NiVertexColorProperty at 4.0.0.2: NiObjectNET, Flags, Vertex Mode, Lighting Mode.</summary>
    public static void VertexColor(BinaryWriter w, ushort flags, uint vertexMode, uint lightingMode)
    {
        ObjectNet(w, "");
        w.Write(flags);
        w.Write(vertexMode);
        w.Write(lightingMode);
    }

    /// <summary>NiSkinInstance at 4.0.0.2: Data, Skeleton Root, Num Bones, Bones (no Skin Partition before 10.1.0.101).</summary>
    public static void SkinInstance(BinaryWriter w, int data, int skeletonRoot, int[] bones)
    {
        w.Write(data);
        w.Write(skeletonRoot);
        w.Write((uint)bones.Length);
        foreach (var bone in bones)
        {
            w.Write(bone);
        }
    }

    /// <summary>
    ///     NiSkinData at 4.0.0.2: the overall Skin Transform (identity), Num Bones, Skin Partition (none), then per bone its
    ///     Skin Transform (identity rotation, the given translation, scale 1), Bounding Sphere, Num Vertices and the vertex
    ///     weights (no Has Vertex Weights byte before 4.2.1.0).
    /// </summary>
    public static void SkinData(BinaryWriter w, (Vector3 Translation, (ushort Vertex, float Weight)[] Weights)[] bones)
    {
        Transform(w, Vector3.Zero);
        w.Write((uint)bones.Length);
        w.Write(-1); // Skin Partition
        foreach (var (translation, weights) in bones)
        {
            Transform(w, translation);
            Vector(w, Vector3.Zero); // Bounding Sphere center
            w.Write(5f); // radius
            w.Write((ushort)weights.Length);
            foreach (var (vertex, weight) in weights)
            {
                w.Write(vertex);
                w.Write(weight);
            }
        }
    }

    /// <summary>
    ///     NiTimeController: Next Controller (none), Flags 8 (active), Frequency 1, Phase 0, Start 0, Stop 1, Target.
    /// </summary>
    public static void TimeController(BinaryWriter w, int target)
    {
        w.Write(-1);
        w.Write((ushort)8);
        w.Write(1f);
        w.Write(0f);
        w.Write(0f);
        w.Write(1f);
        w.Write(target);
    }

    /// <summary>
    ///     NiMorphData: Num Morphs, Num Vertices, Relative Targets 1, then per morph Num Keys 0, Interpolation 1 (stored
    ///     whatever the key count at 4.0.0.2, as every retail morph does) and the vectors.
    /// </summary>
    public static void MorphData(BinaryWriter w, uint declaredVertices, Vector3[][] morphs)
    {
        w.Write((uint)morphs.Length);
        w.Write(declaredVertices);
        w.Write((byte)1);
        foreach (var morph in morphs)
        {
            w.Write(0u);
            w.Write(1u);
            foreach (var vector in morph)
            {
                Vector(w, vector);
            }
        }
    }

    private static void Map(BinaryWriter w, (int Source, uint Clamp, uint Filter, uint UvSet)? map)
    {
        if (map is not { } value)
        {
            w.Write(0u);
            return;
        }

        w.Write(TrueBool);
        w.Write(value.Source);
        w.Write(value.Clamp);
        w.Write(value.Filter);
        w.Write(value.UvSet);
        w.Write((short)0); // PS2 L
        w.Write((short)-75); // PS2 K
        w.Write((ushort)0); // Unknown Short 1
    }

    private static void Transform(BinaryWriter w, Vector3 translation)
    {
        foreach (var value in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 })
        {
            w.Write(value);
        }

        Vector(w, translation);
        w.Write(1f);
    }

    private static void Vector(BinaryWriter w, Vector3 value)
    {
        w.Write(value.X);
        w.Write(value.Y);
        w.Write(value.Z);
    }
}

/// <summary>The options of <see cref="NifK8MorrowindFixtures.Scene" />.</summary>
internal sealed record NifK8SceneOptions
{
    /// <summary>The UV sets the shape stores (0, 1 or 2).</summary>
    public int UvSets { get; init; } = 1;

    /// <summary>Adds the collision hull: under a RootCollisionNode, or (<see cref="CollisionUnderRoot" />) the root.</summary>
    public bool Collision { get; init; }

    /// <summary>Places the hull directly under the root instead of under a RootCollisionNode (the control).</summary>
    public bool CollisionUnderRoot { get; init; }

    /// <summary>An NiZBufferProperty with these Flags, or none.</summary>
    public ushort? ZBufferFlags { get; init; }

    /// <summary>An NiAlphaProperty with these Flags, or none.</summary>
    public ushort? AlphaFlags { get; init; }

    /// <summary>The NiAlphaProperty's Threshold.</summary>
    public byte AlphaThreshold { get; init; }

    /// <summary>An NiVertexColorProperty with these fields, or none.</summary>
    public (ushort Flags, uint VertexMode, uint LightingMode)? VertexColor { get; init; }

    /// <summary>An NiSpecularProperty with these Flags, or none.</summary>
    public ushort? SpecularFlags { get; init; }

    /// <summary>The NiMaterialProperty's Specular color.</summary>
    public Vector3 Specular { get; init; } = new(0.5f, 0.5f, 0.5f);

    /// <summary>The base NiSourceTexture's File Name.</summary>
    public string TextureName { get; init; } = NifK8MorrowindFixtures.BaseTextureName;

    /// <summary>The NiTexturingProperty's Apply Mode.</summary>
    public uint ApplyMode { get; init; } = 2;

    /// <summary>The base map's Clamp Mode.</summary>
    public uint BaseClamp { get; init; } = 3;

    /// <summary>Adds a Dark map on UV set 1.</summary>
    public bool DarkMap { get; init; }

    /// <summary>The value a set Has bool of the geometry data holds.</summary>
    public uint HasFlagValue { get; init; } = NifK8MorrowindFixtures.TrueBool;

    /// <summary>Adds an AvoidNode under the root with its own textureless NiTriShape "Avoid" (MW-K8).</summary>
    public bool AvoidNode { get; init; }

    /// <summary>An NiTextKeyExtraData on the root with these keys, or none (MW-K8).</summary>
    public (float Time, string Text)[]? TextKeys { get; init; }
}

/// <summary>
///     A 4.0.0.2 stream under construction: blocks in index order, each reserved or added, then the header, the blocks with
///     their inline type names, and the footer.
/// </summary>
internal sealed class NifK8Stream
{
    private readonly List<(string? Type, byte[]? Body)> _blocks = [];

    /// <summary>Reserves the next block index (set later with <see cref="Set" />).</summary>
    public int Reserve()
    {
        _blocks.Add((null, null));
        return _blocks.Count - 1;
    }

    /// <summary>Adds a block and returns its index.</summary>
    public int Add(string type, Action<BinaryWriter> body)
    {
        var index = Reserve();
        Set(index, type, body);
        return index;
    }

    /// <summary>Sets a reserved block.</summary>
    public void Set(int index, string type, Action<BinaryWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.Latin1, true))
        {
            body(writer);
        }

        _blocks[index] = (type, stream.ToArray());
    }

    /// <summary>The whole file: header line, version, Num Blocks, each block's type name and body, then the footer.</summary>
    public byte[] Build(params int[] roots)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, true);
        writer.Write(Encoding.ASCII.GetBytes(NifK8MorrowindFixtures.HeaderLine + "\n"));
        writer.Write(NifK8MorrowindFixtures.Version);
        writer.Write((uint)_blocks.Count);
        foreach (var (type, body) in _blocks)
        {
            if (type is null || body is null)
            {
                throw new InvalidOperationException("A reserved block was never set.");
            }

            NifK8MorrowindFixtures.String(writer, type);
            writer.Write(body);
        }

        writer.Write((uint)roots.Length);
        foreach (var root in roots)
        {
            writer.Write(root);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
