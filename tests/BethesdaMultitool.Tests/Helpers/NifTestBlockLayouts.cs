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
