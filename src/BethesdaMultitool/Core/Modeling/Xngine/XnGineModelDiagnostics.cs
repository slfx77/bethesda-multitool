using System.Globalization;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The document diagnostics the XnGine <c>.3D</c> reader raises (cut-1c plan section 3.4, "Diagnostics"), beside the
///     game-identity codes it passes through unchanged (<see cref="XnGineGameIdentity" />). Every message is raw text.
/// </summary>
internal static class XnGineModelDiagnostics
{
    /// <summary>Header +16 is non-zero on a mesh read as static (MENU.ROB's four +16 = 9 segments on retail).</summary>
    public const string StaticFrameCount = "bmt.xngine.static-header-plus16";

    /// <summary>
    ///     The packed-UV unfold was applied to corners 0 to 2 (Daggerfall, object id below 905; plan D2, Assumed). No
    ///     read raises it since 2026-11-16 (DF-PLANE-UV: FALL.EXE tests no object id); kept for the census tag
    ///     <c>unfold=</c>, which reads <c>none</c> for every read now.
    /// </summary>
    public const string UnfoldApplied = "bmt.xngine.uv-unfold-applied";

    /// <summary>
    ///     A Daggerfall record whose object id no container supplied, so the unfold could not be decided. No read
    ///     raises it since 2026-11-16 (see <see cref="UnfoldApplied" />).
    /// </summary>
    public const string UnfoldUndetermined = "bmt.xngine.uv-unfold-undetermined";

    /// <summary>
    ///     Daggerfall planes whose texture gradient FALL.EXE keeps modulo 2^32 (0x13FF65), so their portable UVs follow
    ///     the wrapped gradient instead of the plain differences (<c>DaggerfallPlaneTextureRule</c>), with their count.
    /// </summary>
    public const string GradientWrapped = "bmt.xngine.uv-gradient-wrapped";

    /// <summary>
    ///     Some primitives have no resolved texture size (no texture resolved, or a <c>.3DC</c> whose UVs are undecoded), so
    ///     their portable UVs divide by the legacy 64-texel fallback (Assumed); raised by <see cref="XnGineModelTextures" />.
    /// </summary>
    public const string TextureSizeAssumed = "bmt.xngine.texture-size-assumed";

    /// <summary>Texture keys that resolve to no image or color and keep a placeholder material, each with its reason.</summary>
    public const string TextureMissing = "bmt.xngine.texture-missing";

    /// <summary>
    ///     Battlespire stems GAME.EXE resolves to a LONGER BSI.BSA entry name, the first in directory order its findfirst
    ///     pattern matches (<c>strut0</c> takes <c>STRUT01.BSI</c>; <c>BattlespireBsiLookup</c>), each with its entry.
    /// </summary>
    public const string TexturePrefixMatch = "bmt.xngine.texture-prefix-match";

    /// <summary>
    ///     Battlespire stems no BSI.BSA entry matches, drawn as GAME.EXE draws them: the solid fill word 0xFFFE, white (the
    ///     retail hand keys of EPUNCH.3D).
    /// </summary>
    public const string TextureUnresolvedStem = "bmt.xngine.texture-unresolved-stem";

    /// <summary>
    ///     Battlespire stems looked up by exact name only (<c>STEM.BSI</c>), because the read's companion source answers no
    ///     findfirst pattern (BMT's classic companions do), so GAME.EXE's first-match rule could not be applied.
    /// </summary>
    public const string TextureLookupExactName = "bmt.xngine.texture-lookup-exact-name";

    /// <summary>Images that hold more than frame 0: the carried PNG is a frame-0 derivation, which both writers report Degraded.</summary>
    public const string TextureFrame0 = "bmt.xngine.texture-frame0";

    /// <summary>
    ///     Daggerfall texture keys drawn from another TEXTURE set than they store, as FALL.EXE's sub_145CD remaps them for the
    ///     read's context (<c>DaggerfallTextureVariants</c>, B5): each stored set with the set drawn.
    /// </summary>
    public const string TextureVariant = "bmt.xngine.texture-variant";

    /// <summary>The palette of a Redguard mesh is chosen by an assumed rule (a loose mesh, or a ROB whose WORLD.INI palette is unavailable).</summary>
    public const string PaletteAssumed = "bmt.xngine.palette-assumed";

    /// <summary>Planes yield no triangle and are carried only in <c>bmt.xngine.omitted-planes</c> (plan D5).</summary>
    public const string OmittedPlanes = "bmt.xngine.omitted-planes";

    /// <summary>Zero-area triangles on zero-normal planes were omitted (plan D5).</summary>
    public const string OmittedTriangles = "bmt.xngine.omitted-triangles";

    /// <summary>
    ///     Drawn planes whose corners name one source point twice: one face of all their corners would repeat a point,
    ///     which a Blender mesh cannot hold, so each reaches Faces as its kept triangles that name three distinct points
    ///     (<see cref="XnGineModelGeometry.RepeatedPointFaceRuleId" />; 147 retail planes in 60 meshes, 135 with area, 493
    ///     faces, 92 zero-area triangles left out of Faces).
    /// </summary>
    public const string RepeatedPointFaces = "bmt.xngine.repeated-point-faces";

    /// <summary>Kept n-gon triangles fold against the polygon's Newell normal (the fan does not cover the polygon exactly).</summary>
    public const string FoldedTriangles = "bmt.xngine.folded-triangles";

    /// <summary>A coordinate's magnitude reaches 2^24, so its float32 position is rounded (no retail coordinate does).</summary>
    public const string PositionRounded = "bmt.xngine.position-rounded";

    /// <summary>The declared byte areas overlap or do not fit the record (no retail mesh does; plan M-T).</summary>
    public const string AreaTiling = "bmt.xngine.area-tiling";

    /// <summary>A raw-text diagnostic.</summary>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }

    /// <summary>
    ///     Appends the geometry diagnostics both XnGine readers raise, in this order, when they occur: the omitted planes,
    ///     the omitted zero-area triangles, the faces that repeat a source point, the folded fan triangles and a position
    ///     rounded to float32. The <c>.3D</c> reader raises them between its header and tiling diagnostics; the <c>.3DC</c>
    ///     reader beside its own. (The texture-size fallback, raised here through slice 6, is the texture resolution's since
    ///     slice 7, which knows which primitives resolved a size.)
    /// </summary>
    public static void AddGeometry(List<SceneDiagnostic> diagnostics, IReadOnlyList<XnGineTriangulatedPlane> planes,
        XnGineModelGeometryResult geometry)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(geometry);
        var omitted = planes.Where(static plane => plane.IsOmitted).ToList();
        if (omitted.Count > 0)
        {
            var keys = geometry.EmptiedKeys.Count == 0
                ? "no texture key is left without a plane"
                : "texture keys left with no plane: " + string.Join(", ", geometry.EmptiedKeys.Select(static key =>
                    string.Create(CultureInfo.InvariantCulture, $"0x{key.Key:X} ({key.MaterialName})")));
            diagnostics.Add(Create(OmittedPlanes, string.Create(CultureInfo.InvariantCulture,
                $"{omitted.Count} plane(s) yield no triangle under the reference triangulation " +
                $"({omitted.Count(static p => p.Omission == XnGinePlaneOmission.ZeroNormalNoArea)} with a zero normal and " +
                $"no area, {omitted.Count(static p => p.Omission == XnGinePlaneOmission.FewerThanThreeKeptCorners)} " +
                $"keeping fewer than 3 corners, {omitted.Count(static p => p.Omission == XnGinePlaneOmission.FewerThanThreeCorners)} " +
                $"with fewer than 3 corners) and are carried in bmt.xngine.omitted-planes; {keys}")));
        }

        var omittedTriangles = planes.Where(static plane => !plane.IsOmitted).Sum(static plane => plane.OmittedZeroAreaTriangles);
        if (omittedTriangles > 0)
        {
            diagnostics.Add(Create(OmittedTriangles, string.Create(CultureInfo.InvariantCulture,
                $"{omittedTriangles} zero-area triangle(s) on zero-normal planes that still have area were omitted")));
        }

        if (geometry.RepeatedPointPlanes.Count > 0)
        {
            diagnostics.Add(Create(RepeatedPointFaces, string.Create(CultureInfo.InvariantCulture,
                $"{geometry.RepeatedPointPlanes.Count} drawn plane(s) name one source point at two corners (planes " +
                $"{DescribeOrdinals(geometry.RepeatedPointPlaneOrdinals)}; {geometry.RepeatedPointPlanesWithArea} with a " +
                $"triangle that covers area); one face of all its corners would repeat a point, which a Blender mesh " +
                $"cannot hold, so each reaches Faces as its kept triangles that name three distinct points " +
                $"({geometry.RepeatedPointFaces} 3-corner faces), leaving {geometry.RepeatedPointTrianglesLeftOut} kept " +
                $"triangle(s) that name a point twice, which cover no area, out of Faces " +
                $"({geometry.RepeatedPointPlanesWithoutFace} plane(s) keep no face); the triangle indices are unchanged " +
                $"and bmt.xngine.uv-rule keeps every such plane's stored corners and faces " +
                $"({XnGineModelGeometry.RepeatedPointFaceRuleId})")));
        }

        var folded = planes.Sum(static plane => plane.FoldedTriangles);
        if (folded > 0)
        {
            diagnostics.Add(Create(FoldedTriangles, string.Create(CultureInfo.InvariantCulture,
                $"{folded} reference fan triangle(s) point against their polygon's Newell normal, so the fan does not " +
                $"cover those polygons exactly (the reference triangulation is kept)")));
        }

        if (geometry.PositionRounded)
        {
            diagnostics.Add(Create(PositionRounded,
                "a coordinate's magnitude reaches 2^24, so its float32 position is rounded"));
        }
    }

    /// <summary>A plane-ordinal list for a diagnostic: the first 16 ordinals, then how many more.</summary>
    private static string DescribeOrdinals(IReadOnlyList<int> ordinals)
    {
        const int shown = 16;
        var text = string.Join(", ",
            ordinals.Take(shown).Select(static ordinal => ordinal.ToString(CultureInfo.InvariantCulture)));
        return ordinals.Count > shown
            ? string.Create(CultureInfo.InvariantCulture, $"{text} and {ordinals.Count - shown} more")
            : text;
    }
}
