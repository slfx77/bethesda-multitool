namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The static vocabulary accounting (plan section 5, <c>vocabulary.&lt;formatId&gt;.absent</c>): per registered reader, the
///     tag families of its independent oracle's vocabulary that its rows do not expose, each with the reason. A family
///     that becomes derivable must be removed here to be compared (the Bucket-B tests pin these lists).
/// </summary>
internal static class MeshCensusVocabulary
{
    /// <summary>The NIF reader's format id.</summary>
    public const string NifFormatId = "bmt.nif";

    /// <summary>The Starfield <c>.mesh</c> reader's format id.</summary>
    public const string StarfieldFormatId = "bmt.starfield.mesh";

    /// <summary>The XnGine <c>.3D</c> reader's format id.</summary>
    public const string XnGineFormatId = "bmt.xngine.3d";

    /// <summary>The Redguard <c>.3DC</c> reader's format id.</summary>
    public const string RedguardFormatId = "bmt.redguard.3dc";

    /// <summary>The Shadowkey mesh-record reader's format id.</summary>
    public const string ShadowkeyMeshFormatId = "bmt.shadowkey.mesh";

    /// <summary>The Shadowkey zone reader's format id.</summary>
    public const string ShadowkeyZoneFormatId = "bmt.shadowkey.zone";

    private static readonly MeshCensusAbsentFamily[] Nif =
    [
        new(MeshCensusTagFamily.NonUnitNormals,
            "the probe samples up to 64 stored normals for a non-unit length; the reader's block rows summarize a " +
            "normal array over 64 elements as count plus SHA-256 and no row records a non-unit count (plan Q2)")
    ];

    private static readonly MeshCensusAbsentFamily[] Starfield =
    [
        new("degenerateTriangles", "no reader row counts triangles that repeat an index"),
        new("cullOvershoot",
            "the cull records are kept as stored with a digest; no row measures whether a box contains its meshlet")
    ];

    private static readonly MeshCensusAbsentFamily[] ShadowkeyMesh =
    [
        new("duplicate-payload",
            "a pack-level fact (another slot of models.huge holds the same bytes); the census reaches a slot only as a " +
            "loose record (plan Q1)"),
        new("duplicate-name", "a pack-level fact (another slot of models.txt has the same name); see duplicate-payload"),
        new("unused-uvs",
            "the reader's UV domain is its vertex domain (one vertex per stored UV), so no row counts UVs no face uses")
    ];

    private static readonly MeshCensusAbsentFamily[] ShadowkeyZone =
    [
        new("cell:painted", "no row records whether the sky texture holds a non-zero texel"),
        new("sky-rate-10", "no row records the sky record's sequence table"),
        new("sky-uv-variant", "no row records the sky's distinct corner pairs"),
        new("outside-grid",
            "the probe counts resident resolved placements outside the grid; no row records residency or the cell a " +
            "placement falls in"),
        new("on-blocked", "as outside-grid, for placements on a blocked cell"),
        new("unterminated-name", "the placements row keeps a name's text, not whether its field held a terminator"),
        new("slot-at-or-above-texture-count", "no row records the .ztx texture count beside the prototype slots")
    ];

    /// <summary>The absent families of one reader, in a fixed order (empty for a reader with none).</summary>
    /// <param name="formatId">The registered format id.</param>
    /// <returns>The families and their reasons.</returns>
    public static IReadOnlyList<MeshCensusAbsentFamily> Absent(string formatId)
    {
        return formatId switch
        {
            NifFormatId => Nif,
            StarfieldFormatId => Starfield,
            ShadowkeyMeshFormatId => ShadowkeyMesh,
            ShadowkeyZoneFormatId => ShadowkeyZone,
            _ => []
        };
    }

    /// <summary>True when the family is absent for the reader.</summary>
    /// <param name="formatId">The registered format id.</param>
    /// <param name="family">The family.</param>
    /// <returns>Whether the reader's rows cannot decide it.</returns>
    public static bool IsAbsent(string formatId, string family)
    {
        foreach (var absent in Absent(formatId))
        {
            if (string.Equals(absent.Family, family, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
