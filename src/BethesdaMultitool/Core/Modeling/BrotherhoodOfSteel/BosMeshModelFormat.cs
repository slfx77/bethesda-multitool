using System.Numerics;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The static description of the two Fallout: Brotherhood of Steel object mesh readers (BoS level plan, slice S8;
///     docs/formats/bos-level-worlds.md section 15): <c>bmt.bos.mesh.ps2</c> (<see cref="BosPs2MeshModelReader" />, a
///     PS2 VIF type-1 section) and <c>bmt.bos.mesh.xbox</c> (<see cref="BosXboxMeshModelReader" />, an Xbox type-1
///     section): their ids, bounds, rules, units, basis and catalog metadata.
/// </summary>
/// <remarks>
///     <para>
///         Units: positions are stored / 16 in model space, which equals the world unit (spec 15.4 [C]); on the Xbox the
///         stored integers are the PS2 twin's (305,257 of 305,257 vertices over 615 twin pairs), so the same division
///         holds. The world unit is one inch, Assumed, as the level scene reader declares it (the owner's 2026-10-14
///         decision; the level scene's unit evidence states both readings the data allow), so a placed mesh composes
///         into a level without a unit change and a converted GLB is in meters.
///     </para>
///     <para>
///         Basis: +Z up (spec 16), handedness Unknown until V-HAND, and the +Y forward placeholder the level scene reader
///         declares, so a placed mesh composes into a level without a basis turn. The engine's own heading is model -Y
///         (spec 14.2), which the evidence states; no writer reads the forward of a +Z-up basis of unknown handedness.
///     </para>
/// </remarks>
internal static class BosMeshModelFormat
{
    /// <summary>The PS2 reader's format id.</summary>
    public const string Ps2FormatId = "bmt.bos.mesh.ps2";

    /// <summary>The Xbox reader's format id.</summary>
    public const string XboxFormatId = "bmt.bos.mesh.xbox";

    /// <summary>The short <c>bmt.game</c> value the readers accept beside the enum name.</summary>
    public const string GameAlias = "bos";

    /// <summary>
    ///     The largest section either reader loads: 4 MiB (Assumed bound; the largest retail sections are 147,264 bytes on
    ///     the PS2 and 198,094 on the Xbox, scripts/census_ps2_batches.py and the cache census).
    /// </summary>
    public const int MaximumSourceBytes = 4 * 1024 * 1024;

    /// <summary>World units per stored model unit (spec 15.4: stored / 16).</summary>
    public const float StoredUnit = 1f / 16f;

    /// <summary>The PS2 display name.</summary>
    public const string Ps2DisplayName =
        "Fallout: Brotherhood of Steel object mesh, PS2 (a type-1 VIF section of a .CLP clump, entry #XXXXXXXX or a " +
        "known asset name, or a loose extracted section)";

    /// <summary>The Xbox display name.</summary>
    public const string XboxDisplayName =
        "Fallout: Brotherhood of Steel object mesh, Xbox (a type-1 section of a .clp clump: segment table, 16-bit strip " +
        "indices, 32- or 38-byte skinned vertices)";

    /// <summary>The orientation rule both readers follow.</summary>
    public const string OrientationRuleId = "bmt.bos.mesh.orientation/1";

    /// <summary>The orientation rule's text.</summary>
    public const string OrientationRule =
        "each kept strip triangle (three different vertices) is oriented by its vertex normals: its geometric normal " +
        "g = (p1 - p0) x (p2 - p0) of the stored integer positions against the sum s of its three stored integer " +
        "normals; g . s > 0 keeps the strip order, g . s < 0 swaps corners 2 and 3; a zero-area triangle, a zero " +
        "normal sum and a perpendicular one keep the strip order and are counted, because winding carries no facing on " +
        "either console (spec 8: models 48.8 percent per triangle); the material is double-sided";

    /// <summary>The normal repair rule (Assumed).</summary>
    public const string NormalRepairRuleId = "bmt.bos.mesh.normal-repair/1";

    /// <summary>The normal repair rule's text.</summary>
    public const string NormalRepairRule =
        "Assumed: a stored normal (PS2 V3-8 over 127, Xbox NORMSHORT3 over 32767) is normalized; one of length 0, or " +
        "below half its scale (none on retail, where 317,712 PS2 pool normals are 120 or longer and 14 are 0, and " +
        "304,709 Xbox vertex normals are 31,000 or longer and 13 are 0), is recomputed as the sum of its incident kept " +
        "triangles' geometric normals, each turned to agree with the largest incident one and weighted by its area, " +
        "normalized; a vertex whose incident triangles all have zero area takes +Z; every case is counted";

    /// <summary>The untextured rule.</summary>
    public const string UntexturedRule =
        "a mesh section names no texture (a record's first type-2 slot after its mesh slot does, spec 15.1; slice S9 " +
        "binds it), so every primitive uses the one untextured material, white, opaque, double-sided and lit; PS2 UVs " +
        "are texel units (U / 16, V / 16: 12.4 fixed point of an unknown texture size, spec 6.5), Xbox UVs the stored " +
        "NORMSHORT2 over 32767 (a fraction of the power-of-two texture the engine creates, spec 7.4)";

    /// <summary>The visibility rule.</summary>
    public const string VisibilityRule =
        "one node per submesh (PS2 span k, Xbox segment k of both batches), named submesh:<k>; a submesh the u64 at " +
        "+0x08 hides by default (3 distinct retail meshes, 19 occurrences) is a member of the default-off layer set " +
        "bmt.bos.mesh.hidden-submeshes; variants (PS2 flag 0x02) are not applied and stay native rows";

    /// <summary>The skin rule.</summary>
    public const string SkinRule =
        "skinned meshes are stored in bind pose and drawn so; no skeleton is in the section, so the weights are not bound: " +
        "PS2 batches keep their V4-8 weight entries and the walk's outcome (BosPs2MeshSkin), Xbox vertices their FLOAT4 " +
        "lanes, both bone tables and batch 2's rebinding, in native rows";

    /// <summary>The second-pass rule.</summary>
    public const string PassesRule =
        "the PS2 shell-normal set (flag 0x20) and the Xbox halo vector (the 38-byte stride, the same meshes) feed a " +
        "second pass that is not drawn; the program-68 environment pass (PS2 flag 0x10) and the ALPHA_1 / ALPHA_2 " +
        "values are not applied (spec 17, V-ALPHA); all are native rows and the material stays opaque";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the BoS world unit (positions stored / 16, spec 15.4; the Xbox stores the PS2 twin's integers), one inch " +
        "(0.0254 m), Assumed, as the level scene reader declares it: the drawn sizes fit people only at the inch, while " +
        "the gravity constant fits 1 g at the half inch (the unit evidence states both); basis +Z up, handedness Unknown " +
        "until V-HAND, +Y forward a placeholder (the engine's heading is model -Y, spec 14.2); the bmt.game option " +
        "may be absent, auto, bos or FalloutBrotherhoodOfSteel";

    /// <summary>Meters per world unit: one inch, Assumed, the level scene reader's factor.</summary>
    public const double MetersPerUnit = 0.0254;

    /// <summary>The unit evidence.</summary>
    public const string UnitEvidence =
        "the BoS world unit: object positions are stored / 16 in model space, which equals world units (spec 15.4: VU1 " +
        "program 66's ITOF4 and an unscaled object view), Assumed 1 inch as the level scene reader declares it: the drawn " +
        "sizes fit people only at the inch (10 of 10 size checks, 0 at the half inch), while the gravity 0x4440E9C7 = " +
        "32.1522 ft/s^2 x 24 is 1 g at the half inch and 2 g at the inch; the sizes decide, and neither executable holds " +
        "a length conversion (bos-xbox-boost-re-20261014, independently verified)";

    /// <summary>The basis evidence.</summary>
    public const string BasisEvidence =
        "+Z up, read from the engine (spec 16: rotations about z only, the ground query); the engine's heading is " +
        "model -Y (spec 14.2, 0x0013CD90); handedness not established until V-HAND (spec 16 [U]); +Y forward is the " +
        "placeholder the level scene reader declares, read by no writer for a +Z-up basis of unknown handedness";

    /// <summary>The documents' units: one inch a unit, provenance Assumed.</summary>
    public static SceneUnits Units { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>The documents' basis: +Z up, +Y forward placeholder, handedness Unknown.</summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.Unknown,
        normalizedByReader: false, SceneValueProvenance.Assumed, BasisEvidence);

    /// <summary>The PS2 reader's catalog metadata.</summary>
    public static ModelSourceFormatMetadata Ps2Metadata { get; } = new(Ps2DisplayName,
    [
        "PS2 object mesh, programs 66 and 68, skin weights",
        "PS2 object mesh with shell normals (flag 0x20)",
        "PS2 object mesh with a variant table (flag 0x02)"
    ], Units, UnitPolicy, Rules(
        new ModelStaticAdmissionRule("bmt.bos.mesh.ps2.recognition", "Any input",
            "Recognized by content alone: an s8 submesh count of 1 to 64 at +0x12, (count + 1) u32 offsets at +0x28 " +
            "non-decreasing from the table's end with the last equal to the section length, a variant table (flag " +
            "0x02) between the table and the first span, and every span inside the probe prefix walking as VIF object " +
            "batches (spec 15.2); Confirmed when the whole section is inside the prefix, Tentative otherwise. The name " +
            "is never consulted. On the PS2 disc it claims the 2,356 mesh-shaped sections of 21,092 and nothing else; " +
            "on the Xbox disc nothing"),
        new ModelStaticAdmissionRule("bmt.bos.mesh.ps2.geometry", "Every submesh span",
            "Each batch is read by BosVifBatch (object layout, absolute positions) and replayed by BosStripAssembler " +
            "(spec 6.4); its kept triangles (three defined slots holding three different pool vertices) become one " +
            "primitive per submesh, one vertex per distinct (pool vertex, slot UV) of a batch's kept corners, position " +
            "stored / 16, normal per the normal rule, color white")));

    /// <summary>The Xbox reader's catalog metadata.</summary>
    public static ModelSourceFormatMetadata XboxMetadata { get; } = new(XboxDisplayName,
    [
        "Xbox object mesh, 32-byte skinned vertices",
        "Xbox object mesh, 38-byte halo vertices",
        "Xbox object mesh with a drawn second batch"
    ], Units, UnitPolicy, Rules(
        new ModelStaticAdmissionRule("bmt.bos.mesh.xbox.recognition", "Any input",
            "Recognized by content alone: N of 1 or more at +0x12, the segment table T0 .. T(2N+1) at +0xAC (T0 = 0, " +
            "non-decreasing) ending before the index buffer, the index buffer ending exactly at the vertex buffer " +
            "(T(2N+1) u16 indices), and, when inside the prefix, the vertex buffer ending exactly at the section end with " +
            "a declared stride the render flags agree with (BosXboxMesh); Confirmed when the whole section is inside the " +
            "prefix, Tentative otherwise. On the Xbox disc it claims the 2,358 mesh sections of 21,905 and nothing else; " +
            "on the PS2 disc nothing"),
        new ModelStaticAdmissionRule("bmt.bos.mesh.xbox.geometry", "Every segment",
            "Batch 1 draws T0 .. T(N) and batch 2 T(N+1) .. T(2N+1) when it holds more than 2 indices, each maximal run " +
            "of adjacent visible segments as one strip (spec 15.3); a kept triangle (three different indices) belongs to " +
            "the segment holding its last index; one primitive per submesh holds the vertices its triangles use, " +
            "position stored / 16, normal per the normal rule, UV as stored over 32767, color white; a default-hidden " +
            "segment is drawn as its own strip")));

    /// <summary>
    ///     Accepts an absent or <c>auto</c> game option, the enum name <c>FalloutBrotherhoodOfSteel</c> or
    ///     <see cref="GameAlias" />, without regard to case; refuses any other.
    /// </summary>
    /// <param name="options">The read's application options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    public static void RequireBrotherhoodOfSteel(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value))
        {
            return;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, GameAlias, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, nameof(BethesdaGame.FalloutBrotherhoodOfSteel), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(
            $"A Brotherhood of Steel object mesh is Fallout: Brotherhood of Steel's; the {BethesdaModelRegistration.GameOption} " +
            $"option '{value}' names another game (use {GameAlias} or auto).", nameof(options));
    }

    /// <summary>The rules both readers share, after the reader's own two.</summary>
    private static ModelStaticAdmissionRule[] Rules(ModelStaticAdmissionRule recognition,
        ModelStaticAdmissionRule geometry)
    {
        return
        [
            recognition,
            geometry,
            new ModelStaticAdmissionRule(OrientationRuleId, "Every kept triangle", OrientationRule),
            new ModelStaticAdmissionRule(NormalRepairRuleId, "A stored normal of length 0 or below half its scale",
                NormalRepairRule),
            new ModelStaticAdmissionRule("bmt.bos.mesh.untextured", "Every mesh", UntexturedRule),
            new ModelStaticAdmissionRule("bmt.bos.mesh.visibility", "Every submesh", VisibilityRule),
            new ModelStaticAdmissionRule("bmt.bos.mesh.skin", "A skinned mesh", SkinRule),
            new ModelStaticAdmissionRule("bmt.bos.mesh.passes", "A second pass or an alpha state", PassesRule)
        ];
    }
}
