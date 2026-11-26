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
///         Each PAL.RAW entry is widened from 6 to 8 bits by bit replication, as every BMT 6-bit palette is. Not read: the
///         demos' model and flat draws (that they show their texels through the DAC state this load leaves is Assumed, as
///         BMT draws every other build through ART_PAL.COL, that state's 8-bit copy on retail), and the demos' run-time
///         changes to entries 1 to 31 and 255 (only 1.07's are known: it rewrites both, see
///         <see cref="DaggerfallPalRaw" />); none is applied. The demos' model texels never use entries 1 to 31 and use
///         entry 255 in 47 (October) and 42 (November) texels, which take PAL.RAW's stored entry 255, widened.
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
        "no ART_PAL.COL is in the source, so the textures are drawn through PAL.RAW, the palette FALL.EXE loads into the " +
        "VGA DAC (the 1995 demos at 0x35FFF and 0x35DF2, 1.07 at 0x4FEC7; neither demo names ART_PAL.COL or PAL.PAL), " +
        "each entry widened from 6 to 8 bits: that the game draws model and flat textures through that DAC state is " +
        "Assumed, and the demos' run-time changes to entries 1 to 31 and 255 were not read (only 1.07's are known) and " +
        "none is applied";

    /// <summary>The files a TEXTURE record's palette is looked for under, in order: ART_PAL.COL, then PAL.RAW.</summary>
    public static IReadOnlyList<string> FileNames { get; } = [ColFileName, RawFileName];
}
