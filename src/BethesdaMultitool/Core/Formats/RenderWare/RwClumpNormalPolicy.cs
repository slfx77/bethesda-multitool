namespace BethesdaMultitool.Core.Formats.RenderWare;

/// <summary>How <see cref="RwClumpReader" /> treats a geometry normal with a nonfinite component.</summary>
internal enum RwClumpNormalPolicy
{
    /// <summary>Refuse the clump ("Nonfinite geometry normal."): the strict default every other caller keeps.</summary>
    RequireFinite,

    /// <summary>
    ///     Keep the normals as stored and name the geometry in the clump's diagnostics, for a caller that draws such a
    ///     geometry unlit or skips a nonfinite normal itself. The Oblivion PSP placed objects read their clumps this way:
    ///     Hub_1's effect clump (2006-11-21 to 2007-2-1) has an UNLIT geometry (flags 0x1001F, no 0x20) with 5 of its 8
    ///     normals NaN, which the PSP GE never reads (normals feed only the lighting), so the game draws it.
    /// </summary>
    AllowNonfinite
}
