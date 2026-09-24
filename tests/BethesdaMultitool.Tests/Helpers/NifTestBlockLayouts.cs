namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Hand-laid 20.2.0.7 block prefixes shared by the block-decoder tests, transcribed from nif.xml for user version
///     11 and BS 14 to 34 (no NifSchema involved). Each method names the nif.xml definition it lays out.
/// </summary>
internal static class NifTestBlockLayouts
{
    /// <summary>The identity rotation, row by row.</summary>
    public static readonly float[] Identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     NiObjectNET (nif.xml:9049-9076) at 20.2.0.7: Name (string = NiFixedString index), Num Extra Data List (uint),
    ///     Extra Data List (Ref[]), Controller (Ref). Shader Type is onlyT BSLightingShaderProperty; Legacy Extra Data
    ///     and Extra Data are pre-10.0 fields.
    /// </summary>
    public static void ObjectNet(NifTestBlockWriter w, int nameIndex, int[]? extraData = null, int controller = -1)
    {
        extraData ??= [];
        w.StringIndex(nameIndex);
        w.U32((uint)extraData.Length);
        foreach (var reference in extraData)
        {
            w.Ref(reference);
        }

        w.Ref(controller);
    }

    /// <summary>
    ///     NiAVObject (nif.xml:9178-9272) at 20.2.0.7: Flags (uint when BS &gt; 26, else ushort), Translation (Vector3),
    ///     Rotation (Matrix33, nine floats), Scale (float), Num Properties + Properties (BS &lt;= 34), Collision Object
    ///     (Ref). Velocity, bounding volume and the 2.3 unknowns are pre-10.0 fields.
    /// </summary>
    public static void AvObject(
        NifTestBlockWriter w,
        uint bsVersion,
        uint flags,
        (float X, float Y, float Z) translation,
        float[] rotation,
        float scale,
        int[]? properties = null,
        int collisionObject = -1)
    {
        properties ??= [];
        if (bsVersion > 26)
        {
            w.U32(flags);
        }
        else
        {
            w.U16((ushort)flags);
        }

        w.F32s(translation.X, translation.Y, translation.Z);
        w.F32s(rotation);
        w.F32(scale);
        w.U32((uint)properties.Length);
        foreach (var property in properties)
        {
            w.Ref(property);
        }

        w.Ref(collisionObject);
    }

    /// <summary>
    ///     NiNode (nif.xml:10927-10946): Num Children + Children (Ref[]), then Num Effects + Effects (BS &lt; 130).
    /// </summary>
    public static void NodeTail(NifTestBlockWriter w, int[] children, int[]? effects = null)
    {
        effects ??= [];
        w.U32((uint)children.Length);
        foreach (var child in children)
        {
            w.Ref(child);
        }

        w.U32((uint)effects.Length);
        foreach (var effect in effects)
        {
            w.Ref(effect);
        }
    }

    /// <summary>A complete NiNode body with identity transform, no properties, no extra data.</summary>
    public static void Node(NifTestBlockWriter w, uint bsVersion, int nameIndex, int[] children)
    {
        ObjectNet(w, nameIndex);
        AvObject(w, bsVersion, 0x0E, (0f, 0f, 0f), Identity, 1f);
        NodeTail(w, children);
    }

    /// <summary>
    ///     A NiGeometry block body for BS 14 to 34 (NiTriShape, NiTriStrips; nif.xml:9886-9931): NiObjectNET, NiAVObject
    ///     with an identity transform, then Data (Ref, #NI_BS_LT_SSE#), Skin Instance (Ref), Material Data (Num Materials
    ///     uint 0, Active Material int -1, Material Needs Update bool since 20.2.0.7). Shader Property and Alpha Property
    ///     are BS &gt; 34 only.
    /// </summary>
    public static void GeometryShape(NifTestBlockWriter w, uint bsVersion, int nameIndex, int data,
        int skinInstance = -1, int controller = -1, uint flags = 0x0E)
    {
        ObjectNet(w, nameIndex, controller: controller);
        AvObject(w, bsVersion, flags, (0f, 0f, 0f), Identity, 1f);
        w.Ref(data);
        w.Ref(skinInstance);
        w.U32(0);
        w.I32(-1);
        w.Bool(false);
    }

    /// <summary>
    ///     The BSSegmentedTriShape tail after its NiTriShape fields (nif.xml:16409-16420): Num Segments (uint), then per
    ///     BSGeometrySegmentData below BS 130 (nif.xml:16390-16407) Flags (byte), Start Index (uint), Num Primitives (uint).
    /// </summary>
    public static void SegmentedTail(NifTestBlockWriter w, (byte Flags, uint Start, uint Count)[] segments)
    {
        w.U32((uint)segments.Length);
        foreach (var (flags, start, count) in segments)
        {
            w.U8(flags).U32(start).U32(count);
        }
    }

    /// <summary>
    ///     NiGeometryData (nif.xml:9933-10042) at 20.2.0.7 with BS &gt; 0 and BS &lt;= 34: Group ID (int), Num Vertices
    ///     (ushort), Keep Flags, Compress Flags (bytes), Has Vertices (bool) + Vertices, BS Data Flags (ushort; the #BS202#
    ///     branch, which also drops "Data Flags"; no Material CRC at BS &lt;= 34), Has Normals + Normals, then Tangents and
    ///     Bitangents when Has Normals and bit 12, Bounding Sphere (center, radius), Has Vertex Colors + Color4 colors, UV
    ///     Sets ((BS Data Flags &amp; 1) rows of Num Vertices TexCoords), Consistency Flags (ushort), Additional Data (Ref).
    /// </summary>
    public static void GeometryData(NifTestBlockWriter w, NifTestGeometryStreams streams)
    {
        w.I32(0);
        w.U16(streams.VertexCount);
        w.U8(0).U8(0);
        w.Bool(streams.HasVertices);
        if (streams.HasVertices)
        {
            w.F32s(streams.Vertices);
        }

        w.U16(streams.BsDataFlags);
        w.Bool(streams.Normals is not null);
        if (streams.Normals is not null)
        {
            w.F32s(streams.Normals);
            if (streams.Tangents is not null)
            {
                w.F32s(streams.Tangents);
                w.F32s(streams.Bitangents ?? throw new ArgumentException("Tangents need bitangents.", nameof(streams)));
            }
        }

        w.F32s(streams.BoundingSphere);
        var hasColors = streams.ColorBits is not null || streams.Colors is not null;
        w.Bool(hasColors);
        if (streams.ColorBits is not null)
        {
            foreach (var bits in streams.ColorBits)
            {
                w.U32(bits);
            }
        }
        else if (streams.Colors is not null)
        {
            w.F32s(streams.Colors);
        }

        if (streams.Uvs is not null)
        {
            w.F32s(streams.Uvs);
        }

        w.U16(streams.ConsistencyFlags);
        w.Ref(streams.AdditionalData);
    }

    /// <summary>
    ///     The NiTriShapeData tail (nif.xml:10047-10052, 12564-12592): Num Triangles (ushort, NiTriBasedGeomData), Num
    ///     Triangle Points (uint), Has Triangles (bool) + Triangles (three ushorts each), Num Match Groups (ushort) + Match
    ///     Groups (each its own ushort count, then that many ushort indices).
    /// </summary>
    public static void TriShapeDataTail(NifTestBlockWriter w, ushort[] triangleIndices, bool hasTriangles = true,
        ushort[][]? matchGroups = null)
    {
        matchGroups ??= [];
        var count = (ushort)(triangleIndices.Length / 3);
        w.U16(count);
        w.U32((uint)count * 3);
        w.Bool(hasTriangles);
        if (hasTriangles)
        {
            foreach (var index in triangleIndices)
            {
                w.U16(index);
            }
        }

        w.U16((ushort)matchGroups.Length);
        foreach (var group in matchGroups)
        {
            w.U16((ushort)group.Length);
            foreach (var index in group)
            {
                w.U16(index);
            }
        }
    }

    /// <summary>
    ///     The NiTriStripsData tail (nif.xml:10047-10052, 12598-12620): Num Triangles (ushort; written as the sum of
    ///     max(0, L - 2)), Num Strips (ushort), Strip Lengths (ushort each), Has Points (bool) + Points (each strip's
    ///     ushorts, jagged by Strip Lengths).
    /// </summary>
    public static void TriStripsDataTail(NifTestBlockWriter w, ushort[][] strips, bool hasPoints = true)
    {
        w.U16((ushort)strips.Sum(strip => Math.Max(0, strip.Length - 2)));
        w.U16((ushort)strips.Length);
        foreach (var strip in strips)
        {
            w.U16((ushort)strip.Length);
        }

        w.Bool(hasPoints);
        if (!hasPoints)
        {
            return;
        }

        foreach (var strip in strips)
        {
            foreach (var point in strip)
            {
                w.U16(point);
            }
        }
    }

    /// <summary>
    ///     NiGeomMorpherController at 20.2.0.7 (nif.xml:9494-9570): NiTimeController Next Controller (Ref), Flags
    ///     (ushort), Frequency, Phase, Start Time, Stop Time (floats), Target (Ptr); then Morpher Flags (ushort), Data
    ///     (Ref), Always Update (byte), Num Interpolators (uint) and Interpolator Weights (MorphWeight: Ref + float, since
    ///     20.1.0.3). NiInterpController's Manager Controlled and the pre-20.0.0.5 arrays are absent.
    /// </summary>
    public static void GeomMorpherController(NifTestBlockWriter w, int target, int data, int next = -1,
        int interpolators = 0)
    {
        w.Ref(next);
        w.U16(0x000C);
        w.F32s(1f, 0f, 0f, 1f);
        w.Ref(target);
        w.U16(0);
        w.Ref(data);
        w.U8(0);
        w.U32((uint)interpolators);
        for (var i = 0; i < interpolators; i++)
        {
            w.Ref(-1).F32(0f);
        }
    }

    /// <summary>
    ///     NiMorphData (nif.xml:10908-10925) with Morph (nif.xml:6938-6958) at 20.2.0.7: Num Morphs (uint), Num Vertices
    ///     (uint), Relative Targets (byte), then per morph Frame Name (string index) and Num Vertices Vector3s.
    /// </summary>
    public static void MorphData(NifTestBlockWriter w, uint numVertices, byte relativeTargets,
        params (int NameIndex, float[] Vectors)[] morphs)
    {
        w.U32((uint)morphs.Length);
        w.U32(numVertices);
        w.U8(relativeTargets);
        foreach (var (nameIndex, vectors) in morphs)
        {
            w.StringIndex(nameIndex);
            w.F32s(vectors);
        }
    }

    /// <summary>
    ///     An additional-geometry block with no channels (NiAdditionalGeometryData and BSPackedAdditionalGeometryData share
    ///     this prefix, nif.xml:16474-16495): Num Vertices (ushort), Num Block Infos (uint 0), Num Blocks (uint 0).
    /// </summary>
    public static void EmptyAdditionalGeometryData(NifTestBlockWriter w, ushort numVertices)
    {
        w.U16(numVertices);
        w.U32(0);
        w.U32(0);
    }

    /// <summary>
    ///     The NiShadeProperty + BSShaderProperty + BSShaderLightingProperty run (nif.xml:12095-12100, 13966-13989)
    ///     for BS &lt;= 34: Flags (ShadeFlags ushort), Shader Type (uint), Shader Flags (uint), Shader Flags 2 (uint),
    ///     Environment Map Scale (float), Texture Clamp Mode (uint).
    /// </summary>
    public static void ShaderLightingPrefix(
        NifTestBlockWriter w,
        ushort shadeFlags,
        uint shaderType,
        uint shaderFlags,
        uint shaderFlags2,
        float environmentMapScale,
        uint textureClampMode)
    {
        w.U16(shadeFlags);
        w.U32(shaderType);
        w.U32(shaderFlags);
        w.U32(shaderFlags2);
        w.F32(environmentMapScale);
        w.U32(textureClampMode);
    }
}
