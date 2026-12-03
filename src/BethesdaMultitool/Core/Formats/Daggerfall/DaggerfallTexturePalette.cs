namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The file a Daggerfall <c>TEXTURE.nnn</c> record is drawn through when no scene state supplies the colors
///     (DF1995-TEXTURES): <c>ART_PAL.COL</c> in the data directory, else <c>PAL.RAW</c> (<see cref="DaggerfallPalRaw" />),
///     never <c>PAL.PAL</c>. Every Daggerfall build in the corpus but the two 1995 demos (1995-10 and 1995-11-9) ships
///     ART_PAL.COL beside its TEXTURE files, so the rule draws every other build exactly as before; the mesh preview and
///     gallery tile (<c>DaggerfallMeshTextureSource</c>), the model reader (<c>XnGineModelTextures</c>), the scene flats
///     (<c>DaggerfallSceneFlats</c>) and the TEXTURE sprite route (<c>SpriteRenderPipeline</c>) all take it.
/// </summary>
/// <remarks>
///     <para>
///         Why PAL.RAW: neither 1995 demo ships ART_PAL.COL, and neither demo FALL.EXE names a <c>.col</c> file,
///         <c>pal.pal</c> or <c>art_pal.col</c>; both load <c>pal.raw</c> into the VGA DAC (October 0x35FFF, then 0xC5619,
///         then 0x80551; November 0x35DF2, then 0x135D2D, then 0x82551; the same search finds 1.07's documented load at
///         0x4FEC7). On retail PAL.RAW is ART_PAL.COL shifted right by 2 on all 768 components, so the two files hold one
///         palette there; ART_PAL.COL stays first because BMT has always drawn retail through it, and PAL.RAW widened by
///         bit replication differs from it by up to 3 a channel. PAL.PAL is never a candidate: no demo executable names
///         it, it differs from retail's ART_PAL.COL in 44 entries (1 to 31, 48 to 59 and 255), and the demos' PAL.RAW
///         equals PAL.PAL shifted right by 2 on only 765 of 768 components (entry 255 differs). Measured 2026-11-25 on the
///         staged builds; the measurements and the routes are recorded in docs/formats/reference/daggerfall.md (THE 1995
///         DEMOS' TEXTURES).
///     </para>
///     <para>
///         Each PAL.RAW channel is widened from six to eight bits by replication. Both demos' direct flat loops skip
///         index zero and copy other indices to the framebuffer. The model preview assumes the loaded DAC and uses its
///         base palette before sky writes and fades. Demo model faces use entry 255 in 47 texels in October and 42 in
///         November. Whether the runtime replaces it is unresolved, so the preview uses the stored entry.
///     </para>
/// </remarks>
internal static class DaggerfallTexturePalette
{
    /// <summary>The 8-bit texture palette every Daggerfall build but the 1995 demos ships.</summary>
    public const string ColFileName = "ART_PAL.COL";

    /// <summary>The 6-bit palette FALL.EXE loads into the VGA DAC, the fallback when no ART_PAL.COL is there.</summary>
    public const string RawFileName = DaggerfallPalRaw.FileName;

    /// <summary>
    ///     The evidence a reader records when it draws a TEXTURE record through PAL.RAW (see the type remarks), in the
    ///     words a palette rule carries.
    /// </summary>
    public const string RawChoiceEvidence =
        "no ART_PAL.COL is in the source, so model faces use the PAL.RAW palette that FALL.EXE loads into the VGA " +
        "DAC (the 1995 demos at 0x35FFF and 0x35DF2, 1.07 at 0x4FEC7), widened from six to eight bits. " +
        "The model draw assumes that base DAC state before fades and sky writes. Whether the demos replace entry 255 " +
        "during play is unresolved, so the model uses its stored value";

    /// <summary>The files a TEXTURE record's palette is looked for under, in order: ART_PAL.COL, then PAL.RAW.</summary>
    public static IReadOnlyList<string> FileNames { get; } = [ColFileName, RawFileName];
}
