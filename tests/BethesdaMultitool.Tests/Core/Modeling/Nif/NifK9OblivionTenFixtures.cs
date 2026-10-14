using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K9 fixtures: Gamebryo 10.x streams (Oblivion's 10.0.1.0 to 10.2.0.0 meshes) hand-laid from nif.xml's
///     fields at each key, never through NifSchema, NifParser or the decoder. The header is the header line, the Version
///     (no Endian Type byte before 20.0.0.3), the User Version (since 10.0.1.8), Num Blocks, the BSStreamHeader (10.0.1.2,
///     and 10.1.0.0 to 20.0.0.4 from user version 3; its three export strings empty here), Num Block Types, the Block
///     Types in first-use order, each block's Block Type Index and Num Groups (0); there is no Block Size array and no
///     string table. Below 10.2.0.0 a 4-byte word precedes every block body (0 unless a test plants another). Every string
///     is an inline uint32-length string and a bool is one byte. The byte layouts were checked against an independent
///     nif.xml walk (TestOutput/cut2-k9-oblivion-10x-reader-20261013/scratch/k9_fixture_mirror.py), which also gives the
///     block sizes and SHA-256 values the tests pin.
/// </summary>
internal static class NifK9OblivionTenFixtures
{
    /// <summary>NIF 10.0.1.0.</summary>
    public const uint V10010 = 0x0A000100;

    /// <summary>NIF 10.0.1.2.</summary>
    public const uint V10012 = 0x0A000102;

    /// <summary>NIF 10.1.0.101.</summary>
    public const uint V101101 = 0x0A010065;

    /// <summary>NIF 10.1.0.106.</summary>
    public const uint V101106 = 0x0A01006A;

    /// <summary>NIF 10.2.0.0.</summary>
    public const uint V10200 = 0x0A020000;

    /// <summary>The base NiSourceTexture's File Name (a Data-relative path, as the retail 10.x files store them).</summary>
    public const string BaseTextureName = @"textures\k9\base.dds";

    /// <summary>The 10.0.1.0 key: no user version, no BSStreamHeader.</summary>
    public static readonly NifK9Key Key10010 = new(V10010, 0, 0);

    /// <summary>The 10.0.1.2 key at BS 1.</summary>
    public static readonly NifK9Key Key10012Bs1 = new(V10012, 0, 1);

    /// <summary>The 10.0.1.2 key at BS 3.</summary>
    public static readonly NifK9Key Key10012Bs3 = new(V10012, 0, 3);

    /// <summary>The 10.1.0.101 key (user 10, BS 4).</summary>
    public static readonly NifK9Key Key101101 = new(V101101, 10, 4);

    /// <summary>The 10.1.0.106 key (user 10, BS 5).</summary>
    public static readonly NifK9Key Key101106 = new(V101106, 10, 5);

    /// <summary>The 10.2.0.0 key at BS 9 (user 10).</summary>
    public static readonly NifK9Key Key10200Bs9 = new(V10200, 10, 9);

    /// <summary>The 10.2.0.0 key at BS 11 (user 10).</summary>
    public static readonly NifK9Key Key10200Bs11 = new(V10200, 10, 11);

    /// <summary>The three corners of the triangle-list shape.</summary>
    public static readonly Vector3[] Positions = [new(0, 0, 0), new(2, 0, 0), new(0, 3, 0)];

    /// <summary>The shape's one triangle.</summary>
    public static readonly ushort[] Triangle = [0, 1, 2];

    /// <summary>The shape's UV set.</summary>
    public static readonly Vector2[] Uv0 = [new(0, 0), new(1, 0), new(0, 1)];

    /// <summary>The four corners of the strip shape.</summary>
    public static readonly Vector3[] StripPositions = [new(0, 0, 1), new(1, 0, 1), new(0, 1, 1), new(1, 1, 1)];

    /// <summary>The strip shape's UV set.</summary>
    public static readonly Vector2[] StripUv0 = [new(0, 0), new(1, 0), new(0, 1), new(1, 1)];

    /// <summary>The strip shape's one four-point strip (two triangles).</summary>
    public static readonly ushort[] StripPoints = [0, 1, 2, 3];

    /// <summary>A body no NiControllerSequence layout fits (no count, string or link fits in it).</summary>
    private static readonly byte[] UnwalkableBody = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>
    ///     The scene the scope, decoder and reader tests share: a root NiNode with, as the options say, an NiTriShape and an
    ///     NiTriStrips (the latter optionally under an NiBillboardNode), both linking one NiTexturingProperty (a Base map
    ///     on UV set 0 naming <see cref="BaseTextureName" />) and one NiMaterialProperty, and optionally a BSXFlags block as
    ///     the root's extra data. Block order: root, shape and its data (when present), texturing, material, source texture,
    ///     strips and their data (when present), billboard, BSXFlags.
    /// </summary>
    public static byte[] Scene(NifK9Key key, NifK9SceneOptions? options = null)
    {
        var o = options ?? new NifK9SceneOptions();
        var dataLayout = o.DataLayout ?? key;
        var propertyLayout = o.PropertyLayout ?? key;
        var s = new NifK9Stream(key);
        var root = s.Reserve();
        var shape = o.Shape ? s.Reserve() : -1;
        var shapeData = o.Shape ? s.Reserve() : -1;
        var texturing = s.Reserve();
        var material = s.Reserve();
        var source = s.Reserve();
        var children = new List<int>();
        if (o.Shape)
        {
            children.Add(shape);
            s.Set(shape, "NiTriShape", w => Geometry(w, "Shape", shapeData, [texturing, material]));
            s.Set(shapeData, "NiTriShapeData", w => TriShapeData(w, dataLayout, Positions, Uv0, Triangle));
        }

        s.Set(texturing, "NiTexturingProperty", w => Texturing(w, propertyLayout, source));
        s.Set(material, "NiMaterialProperty", w => Material(w, propertyLayout, "Material"));
        s.Set(source, "NiSourceTexture", w => SourceTexture(w, propertyLayout, BaseTextureName));
        if (o.Strips)
        {
            var strips = s.Reserve();
            var stripsData = s.Reserve();
            s.Set(strips, "NiTriStrips", w => Geometry(w, "Strips", stripsData, [texturing, material]));
            s.Set(stripsData, "NiTriStripsData", w => TriStripsData(w, dataLayout, StripPositions, StripUv0,
                StripPoints));
            if (o.BillboardMode is { } mode)
            {
                children.Add(s.Add("NiBillboardNode",
                    w => Billboard(w, key, "Billboard", [strips], mode, o.BillboardFlags)));
            }
            else
            {
                children.Add(strips);
            }
        }

        int[] extras = o.BsxFlags ? [s.Add("BSXFlags", w => IntegerExtra(w, "BSX", 2))] : [];
        s.Set(root, "NiNode", w => Node(w, "Root", children.ToArray(), extras));
        foreach (var (block, word) in o.Separators)
        {
            s.SetSeparator(block, word);
        }

        return s.Build(root);
    }

    /// <summary>
    ///     A skinned scene at 10.0.1.2 or later (the tests read it at 10.0.1.2 BS 3 and 10.1.0.106, whose bounds hold the
    ///     skin types): Root &gt; Bip01 (at the origin) &gt; Bip01 Spine (10 above it), and the
    ///     NiTriShape "Body" with an NiSkinInstance over those two bones. Vertex 0 is weighted 0.75 / 0.25, vertex 1 1.0 /
    ///     -, vertex 2 0.5 / 0.5, so the stride is 2; the inverse binds are the bones' inverse rest worlds. Block 7 is an
    ///     NiSkinPartition (one partition over the three vertices, laid out at the key's version); through 10.1.0.0 the
    ///     NiSkinData links it when <paramref name="linkPartition" /> is true (nif.xml stores the link on NiSkinData until
    ///     10.1.0.0), from 10.1.0.101 the NiSkinInstance does.
    /// </summary>
    public static byte[] SkinnedScene(NifK9Key key, bool linkPartition = true)
    {
        var s = new NifK9Stream(key);
        var root = s.Reserve();
        var hip = s.Reserve();
        var spine = s.Reserve();
        var body = s.Reserve();
        var data = s.Reserve();
        var instance = s.Reserve();
        var skinData = s.Reserve();
        var partition = s.Reserve();
        var link = linkPartition ? partition : -1;
        s.Set(root, "NiNode", w => Node(w, "Root", [hip, body], []));
        s.Set(hip, "NiNode", w => Node(w, "Bip01", [spine], []));
        s.Set(spine, "NiNode", w => Node(w, "Bip01 Spine", [], [], translation: new Vector3(0, 0, 10)));
        s.Set(body, "NiTriShape", w => Geometry(w, "Body", data, [], instance));
        s.Set(data, "NiTriShapeData", w => TriShapeData(w, key, Positions, Uv0, Triangle));
        s.Set(instance, "NiSkinInstance",
            w => SkinInstance(w, key, skinData, key.Version >= V101101 ? link : -1, root, [hip, spine]));
        var hipBone = (Vector3.Zero, new (ushort, float)[] { (0, 0.75f), (1, 1f), (2, 0.5f) });
        var spineBone = (new Vector3(0, 0, -10), new (ushort, float)[] { (0, 0.25f), (2, 0.5f) });
        s.Set(skinData, "NiSkinData",
            w => SkinData(w, key, key.Version <= 0x0A010000 ? link : -1, [hipBone, spineBone]));
        s.Set(partition, "NiSkinPartition", w => SkinPartition(w, key));
        return s.Build(root);
    }

    /// <summary>
    ///     A scene whose root NiNode drives an active NiTransformController (from 10.1.0.104 with its Interpolator; at
    ///     10.1.0.106 after NiInterpController's Manager Controlled bool) over an NiTransformInterpolator and an empty
    ///     NiTransformData. Blocks: 0 root, 1 controller, 2 interpolator, 3 data.
    /// </summary>
    public static byte[] AnimatedScene(NifK9Key key)
    {
        var s = new NifK9Stream(key);
        var root = s.Reserve();
        var controller = s.Reserve();
        var interpolator = s.Reserve();
        var data = s.Reserve();
        s.Set(root, "NiNode", w => Node(w, "Root", [], [], controller: controller));
        s.Set(controller, "NiTransformController", w =>
        {
            TimeController(w, root);
            if (key.Version is >= 0x0A010068 and <= 0x0A01006C)
            {
                w.Write((byte)0); // Manager Controlled (NiInterpController, 10.1.0.104 to 10.1.0.108)
            }

            w.Write(interpolator);
        });
        s.Set(interpolator, "NiTransformInterpolator", w =>
        {
            Vector(w, Vector3.Zero); // Transform.Translation
            w.Write(1f); // Rotation w
            w.Write(0f); // x
            w.Write(0f); // y
            w.Write(0f); // z
            w.Write(1f); // Scale
            if (key.Version <= 0x0A01006D)
            {
                w.Write((byte)1); // TRS Valid[3] (until 10.1.0.109)
                w.Write((byte)1);
                w.Write((byte)1);
            }

            w.Write(data);
        });
        s.Set(data, "NiTransformData", w =>
        {
            w.Write(0u); // Num Rotation Keys
            w.Write(0u); // Translations.Num Keys
            w.Write(0u); // Scales.Num Keys
        });
        return s.Build(root);
    }

    /// <summary>
    ///     A stream whose block 0 is an NiControllerSequence (a .kf at the key). Its body is eight 0xFF bytes, which no
    ///     NiControllerSequence layout fits: the probe and the read decline the stream by block 0's type in the header,
    ///     before any block is walked.
    /// </summary>
    public static byte[] KfStream(NifK9Key key)
    {
        var s = new NifK9Stream(key);
        var sequence = s.Add("NiControllerSequence", w => w.Write(UnwalkableBody));
        return s.Build(sequence);
    }

    /// <summary>NiObjectNET: Name, Num Extra Data List (since 10.0.1.0) and its links, Controller.</summary>
    public static void ObjectNet(BinaryWriter w, string name, int[]? extras = null, int controller = -1)
    {
        String(w, name);
        w.Write((uint)(extras?.Length ?? 0));
        foreach (var extra in extras ?? [])
        {
            w.Write(extra);
        }

        w.Write(controller);
    }

    /// <summary>
    ///     NiAVObject at 10.x: NiObjectNET, Flags (a ushort below BS 26), Translation, Rotation (identity), Scale 1, Num
    ///     Properties and the links, Collision Object (none; since 10.0.1.0).
    /// </summary>
    public static void AvObject(BinaryWriter w, string name, ushort flags, Vector3 translation, int[] properties,
        int controller = -1, int[]? extras = null)
    {
        ObjectNet(w, name, extras, controller);
        w.Write(flags);
        Vector(w, translation);
        foreach (var value in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 })
        {
            w.Write(value);
        }

        w.Write(1f);
        w.Write((uint)properties.Length);
        foreach (var property in properties)
        {
            w.Write(property);
        }

        w.Write(-1); // Collision Object
    }

    /// <summary>NiNode: NiAVObject (Flags 0x000E), Num Children and the links, Num Effects 0.</summary>
    public static void Node(BinaryWriter w, string name, int[] children, int[] extras, int controller = -1,
        Vector3 translation = default)
    {
        AvObject(w, name, 0x000E, translation, [], controller, extras);
        w.Write((uint)children.Length);
        foreach (var child in children)
        {
            w.Write(child);
        }

        w.Write(0u); // Num Effects
    }

    /// <summary>NiBillboardNode: NiNode with the given Flags, then Billboard Mode (a ushort, since 10.1.0.0).</summary>
    public static void Billboard(BinaryWriter w, NifK9Key key, string name, int[] children, ushort mode, ushort flags)
    {
        AvObject(w, name, flags, Vector3.Zero, []);
        w.Write((uint)children.Length);
        foreach (var child in children)
        {
            w.Write(child);
        }

        w.Write(0u); // Num Effects
        if (key.Version >= 0x0A010000)
        {
            w.Write(mode);
        }
    }

    /// <summary>
    ///     NiTriShape or NiTriStrips at 10.x: NiAVObject (Flags 0x000E), Data, Skin Instance, then MaterialData's Has Shader
    ///     (clear; 10.0.1.0 to 20.1.0.3).
    /// </summary>
    public static void Geometry(BinaryWriter w, string name, int data, int[] properties, int skin = -1)
    {
        AvObject(w, name, 0x000E, Vector3.Zero, properties);
        w.Write(data);
        w.Write(skin);
        w.Write((byte)0); // Has Shader
    }

    /// <summary>
    ///     NiTriShapeData laid out at <paramref name="layout" />'s version: Group ID (since 10.1.0.114), Num Vertices, Keep
    ///     and Compress Flags (since 10.1.0.0), Has Vertices and the Vertices, Data Flags (one UV set, no tangents), Has
    ///     Normals and the normals (+Z), the Bounding Sphere, Has Vertex Colors (clear), the UV set, Consistency Flags, Num
    ///     Triangles, Num Triangle Points, Has Triangles (since 10.1.0.0), the Triangles and Num Match Groups (0). No
    ///     Additional Data (since 20.0.0.4).
    /// </summary>
    public static void TriShapeData(BinaryWriter w, NifK9Key layout, Vector3[] positions, Vector2[] uvs,
        ushort[] triangles)
    {
        GeometryDataHead(w, layout, positions, uvs);
        w.Write((ushort)(triangles.Length / 3)); // Num Triangles
        w.Write((uint)triangles.Length); // Num Triangle Points
        if (layout.Version >= 0x0A010000)
        {
            w.Write((byte)1); // Has Triangles
        }

        foreach (var index in triangles)
        {
            w.Write(index);
        }

        w.Write((ushort)0); // Num Match Groups
    }

    /// <summary>
    ///     NiTriStripsData laid out at <paramref name="layout" />'s version: the NiGeometryData head of
    ///     <see cref="TriShapeData" />, Num Triangles, Num Strips (1), the Strip Lengths, Has Points (since 10.0.1.3) and the
    ///     Points.
    /// </summary>
    public static void TriStripsData(BinaryWriter w, NifK9Key layout, Vector3[] positions, Vector2[] uvs,
        ushort[] points)
    {
        GeometryDataHead(w, layout, positions, uvs);
        w.Write((ushort)(points.Length - 2)); // Num Triangles
        w.Write((ushort)1); // Num Strips
        w.Write((ushort)points.Length); // Strip Lengths[0]
        if (layout.Version >= 0x0A000103)
        {
            w.Write((byte)1); // Has Points
        }

        foreach (var point in points)
        {
            w.Write(point);
        }
    }

    /// <summary>
    ///     NiTexturingProperty laid out at <paramref name="layout" />'s version: NiObjectNET, Flags (a ushort, until
    ///     10.0.1.2), Apply Mode 2, Texture Count 7, the Base map (Source, clamp 3, filter 2, UV set 0, PS2 L 0, PS2 K -75,
    ///     Has Texture Transform clear since 10.1.0.0), Has Dark, Detail, Gloss, Glow, Bump Map and Decal 0 (clear), Num
    ///     Shader Textures 0.
    /// </summary>
    public static void Texturing(BinaryWriter w, NifK9Key layout, int source)
    {
        ObjectNet(w, "Texturing");
        if (layout.Version <= V10012)
        {
            w.Write((ushort)0); // Flags
        }

        w.Write(2u); // Apply Mode
        w.Write(7u); // Texture Count
        w.Write((byte)1); // Has Base Texture
        w.Write(source);
        w.Write(3u); // Clamp Mode
        w.Write(2u); // Filter Mode
        w.Write(0u); // UV Set
        w.Write((short)0); // PS2 L
        w.Write((short)-75); // PS2 K
        if (layout.Version >= 0x0A010000)
        {
            w.Write((byte)0); // Has Texture Transform
        }

        for (var absent = 0; absent < 6; absent++)
        {
            w.Write((byte)0); // Has Dark, Detail, Gloss, Glow, Bump Map, Decal 0
        }

        w.Write(0u); // Num Shader Textures
    }

    /// <summary>
    ///     NiMaterialProperty laid out at <paramref name="layout" />'s version: NiObjectNET, Flags (a ushort, until
    ///     10.0.1.2), Ambient (0.2, 0.3, 0.4), Diffuse (0.6, 0.7, 0.8), Specular (0.5, 0.5, 0.5), Emissive (0, 0, 0),
    ///     Glossiness 17, Alpha 1.
    /// </summary>
    public static void Material(BinaryWriter w, NifK9Key layout, string name)
    {
        ObjectNet(w, name);
        if (layout.Version <= V10012)
        {
            w.Write((ushort)0); // Flags
        }

        Vector(w, new Vector3(0.2f, 0.3f, 0.4f));
        Vector(w, new Vector3(0.6f, 0.7f, 0.8f));
        Vector(w, new Vector3(0.5f, 0.5f, 0.5f));
        Vector(w, Vector3.Zero);
        w.Write(17f);
        w.Write(1f);
    }

    /// <summary>
    ///     NiSourceTexture laid out at <paramref name="layout" />'s version: NiObjectNET, Use External 1, File Name, Pixel
    ///     Data (none; for an external texture since 10.1.0.0), Format Prefs (6, 1, 3), Is Static 1, Direct Render 1 (since
    ///     10.1.0.103).
    /// </summary>
    public static void SourceTexture(BinaryWriter w, NifK9Key layout, string fileName)
    {
        ObjectNet(w, "");
        w.Write((byte)1); // Use External
        String(w, fileName);
        if (layout.Version >= 0x0A010000)
        {
            w.Write(-1); // Pixel Data
        }

        w.Write(6u); // Pixel Layout
        w.Write(1u); // Use Mipmaps
        w.Write(3u); // Alpha Format
        w.Write((byte)1); // Is Static
        if (layout.Version >= 0x0A010067)
        {
            w.Write((byte)1); // Direct Render
        }
    }

    /// <summary>NiIntegerExtraData (BSXFlags): Name (since 10.0.1.0), Integer Data.</summary>
    public static void IntegerExtra(BinaryWriter w, string name, uint value)
    {
        String(w, name);
        w.Write(value);
    }

    /// <summary>NiSkinInstance: Data, Skin Partition (since 10.1.0.101), Skeleton Root, Num Bones and the Bones.</summary>
    public static void SkinInstance(BinaryWriter w, NifK9Key key, int data, int partition, int skeletonRoot,
        int[] bones)
    {
        w.Write(data);
        if (key.Version >= V101101)
        {
            w.Write(partition);
        }

        w.Write(skeletonRoot);
        w.Write((uint)bones.Length);
        foreach (var bone in bones)
        {
            w.Write(bone);
        }
    }

    /// <summary>
    ///     NiSkinData: the overall Skin Transform (identity), Num Bones, Skin Partition (4.0.0.2 to 10.1.0.0), Has Vertex
    ///     Weights 1 (since 4.2.1.0), then per bone its Skin Transform (identity rotation, the given translation, scale 1),
    ///     Bounding Sphere, Num Vertices and the weights.
    /// </summary>
    public static void SkinData(BinaryWriter w, NifK9Key key, int partition,
        (Vector3 Translation, (ushort Vertex, float Weight)[] Weights)[] bones)
    {
        Transform(w, Vector3.Zero);
        w.Write((uint)bones.Length);
        if (key.Version <= 0x0A010000)
        {
            w.Write(partition);
        }

        w.Write((byte)1); // Has Vertex Weights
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
    ///     NiSkinPartition with one partition over the three shape vertices and both bones: Num Vertices 3, Num Triangles 1,
    ///     Num Bones 2, Num Strips 0, Num Weights Per Vertex 2, Bones (0, 1), the Vertex Map and Vertex Weights (each behind a
    ///     Has bool since 10.1.0.0), the Strip Lengths (none), Has Faces (since 10.1.0.0), the one triangle, Has Bone Indices
    ///     and the bone indices.
    /// </summary>
    public static void SkinPartition(BinaryWriter w, NifK9Key key)
    {
        var flags = key.Version >= 0x0A010000;
        w.Write(1u); // Num Partitions
        w.Write((ushort)3); // Num Vertices
        w.Write((ushort)1); // Num Triangles
        w.Write((ushort)2); // Num Bones
        w.Write((ushort)0); // Num Strips
        w.Write((ushort)2); // Num Weights Per Vertex
        w.Write((ushort)0);
        w.Write((ushort)1);
        if (flags)
        {
            w.Write((byte)1); // Has Vertex Map
        }

        foreach (ushort vertex in new ushort[] { 0, 1, 2 })
        {
            w.Write(vertex);
        }

        if (flags)
        {
            w.Write((byte)1); // Has Vertex Weights
        }

        foreach (var weight in new[] { 0.75f, 0.25f, 1f, 0f, 0.5f, 0.5f })
        {
            w.Write(weight);
        }

        if (flags)
        {
            w.Write((byte)1); // Has Faces
        }

        foreach (ushort index in Triangle)
        {
            w.Write(index);
        }

        w.Write((byte)1); // Has Bone Indices
        foreach (byte bone in new byte[] { 0, 1, 0, 1, 0, 1 })
        {
            w.Write(bone);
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

    /// <summary>An inline uint32-length string.</summary>
    public static void String(BinaryWriter w, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        w.Write((uint)bytes.Length);
        w.Write(bytes);
    }

    /// <summary>
    ///     The NiGeometryData fields both data types share, at <paramref name="layout" />'s version: Group ID (since
    ///     10.1.0.114), Num Vertices, Keep and Compress Flags (since 10.1.0.0), Has Vertices and the Vertices, Data Flags (one
    ///     UV set), Has Normals and the normals (+Z), the Bounding Sphere, Has Vertex Colors (clear), the UV set and the
    ///     Consistency Flags.
    /// </summary>
    private static void GeometryDataHead(BinaryWriter w, NifK9Key layout, Vector3[] positions, Vector2[] uvs)
    {
        if (layout.Version >= 0x0A010072)
        {
            w.Write(0); // Group ID
        }

        w.Write((ushort)positions.Length);
        if (layout.Version >= 0x0A010000)
        {
            w.Write((byte)0); // Keep Flags
            w.Write((byte)0); // Compress Flags
        }

        w.Write((byte)1); // Has Vertices
        foreach (var position in positions)
        {
            Vector(w, position);
        }

        w.Write((ushort)1); // Data Flags: one UV set, no tangents
        w.Write((byte)1); // Has Normals
        for (var i = 0; i < positions.Length; i++)
        {
            Vector(w, Vector3.UnitZ);
        }

        Vector(w, new Vector3(1, 1.5f, 0)); // Bounding Sphere center
        w.Write(2f); // radius
        w.Write((byte)0); // Has Vertex Colors
        foreach (var uv in uvs)
        {
            w.Write(uv.X);
            w.Write(uv.Y);
        }

        w.Write((ushort)0); // Consistency Flags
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

/// <summary>A Gamebryo 10.x key: version, user version and BS version.</summary>
internal readonly record struct NifK9Key(uint Version, uint UserVersion, uint BsVersion);

/// <summary>The options of <see cref="NifK9OblivionTenFixtures.Scene" />.</summary>
internal sealed record NifK9SceneOptions
{
    /// <summary>Includes the NiTriShape (the 10.1.0.101 and 10.2.0.0 BS 11 bounds have no NiTriShape).</summary>
    public bool Shape { get; init; } = true;

    /// <summary>Includes the NiTriStrips.</summary>
    public bool Strips { get; init; } = true;

    /// <summary>Places the NiTriStrips under an NiBillboardNode with this Billboard Mode, or directly under the root.</summary>
    public ushort? BillboardMode { get; init; }

    /// <summary>The NiBillboardNode's Flags (bits 5 and 6 hold a mode before 10.1.0.0).</summary>
    public ushort BillboardFlags { get; init; } = 0x000E;

    /// <summary>Adds a BSXFlags block as the root's extra data.</summary>
    public bool BsxFlags { get; init; }

    /// <summary>Writes the geometry data blocks with this key's field versions instead of the stream's (a near miss).</summary>
    public NifK9Key? DataLayout { get; init; }

    /// <summary>Writes the property and texture blocks with this key's field versions instead of the stream's.</summary>
    public NifK9Key? PropertyLayout { get; init; }

    /// <summary>The 4-byte word to store before a block (below 10.2.0.0), by block index; every other word is 0.</summary>
    public IReadOnlyDictionary<int, uint> Separators { get; init; } = new Dictionary<int, uint>();
}

/// <summary>
///     A Gamebryo 10.x stream under construction: blocks in index order, each reserved or added, then the header (type
///     table in first-use order), the blocks (each after its 4-byte word below 10.2.0.0) and the footer.
/// </summary>
internal sealed class NifK9Stream(NifK9Key key)
{
    private readonly List<(string? Type, byte[]? Body)> _blocks = [];
    private readonly Dictionary<int, uint> _separators = [];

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

    /// <summary>Plants the 4-byte word stored before a block (below 10.2.0.0).</summary>
    public void SetSeparator(int index, uint word)
    {
        _separators[index] = word;
    }

    /// <summary>The whole file.</summary>
    public byte[] Build(params int[] roots)
    {
        var names = new List<string>();
        var indices = new List<ushort>();
        foreach (var (type, body) in _blocks)
        {
            if (type is null || body is null)
            {
                throw new InvalidOperationException("A reserved block was never set.");
            }

            var index = names.IndexOf(type);
            if (index < 0)
            {
                index = names.Count;
                names.Add(type);
            }

            indices.Add((ushort)index);
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, true);
        var family = key.Version <= NifK9OblivionTenFixtures.V10012 ? "NetImmerse" : "Gamebryo";
        writer.Write(Encoding.ASCII.GetBytes(
            $"{family} File Format, Version {key.Version >> 24}.{(key.Version >> 16) & 0xFF}." +
            $"{(key.Version >> 8) & 0xFF}.{key.Version & 0xFF}\n"));
        writer.Write(key.Version);
        if (key.Version >= 0x0A000108)
        {
            writer.Write(key.UserVersion);
        }

        writer.Write((uint)_blocks.Count);
        if (key.Version == NifK9OblivionTenFixtures.V10012 || (key.Version >= 0x0A010000 && key.UserVersion is >= 3 and <= 11))
        {
            writer.Write(key.BsVersion);
            for (var export = 0; export < 3; export++)
            {
                writer.Write((byte)1); // an empty export string: its length byte counts the terminator
                writer.Write((byte)0);
            }
        }

        writer.Write((ushort)names.Count);
        foreach (var name in names)
        {
            NifK9OblivionTenFixtures.String(writer, name);
        }

        foreach (var index in indices)
        {
            writer.Write(index);
        }

        writer.Write(0u); // Num Groups
        for (var i = 0; i < _blocks.Count; i++)
        {
            if (key.Version < NifK9OblivionTenFixtures.V10200)
            {
                writer.Write(_separators.GetValueOrDefault(i));
            }

            writer.Write(_blocks[i].Body!);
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
