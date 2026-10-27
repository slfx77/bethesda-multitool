namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One row of a zone's <c>.sur</c> surface table — a texture plus the UV window it is sampled
///     through. 351 rows over the 21 retail zones, 7 to 27 per zone.
///     <para>
///         <b>The texture index is the LAST byte of the record, not the first.</b> Under that
///         reading <c>max(TextureIndex) == textureCount - 1</c> in 21/21 zones, where the count is
///         byte 0 of the inflated <c>&lt;zone&gt;.ztx</c> (azra 20 against 21 textures, ffarena 6
///         against 7, GlacierCrawl 5 against 6, dstar_e 21 against 22). That is the strongest
///         cross-file identity in this family and it is what fixes the field order; reading the
///         index off the front instead leaves a byte whose range fits nothing in the install.
///     </para>
///     <para>
///         ⚑ The other fields are read from <c>6R51.APP</c> (investigator and binding verifier 2026-10-26;
///         <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>; the drawer 0x1005D784 loads bytes 0, 1, 6 and 7
///         signed, 0x1005D7B4..0x1005D800). The texture coordinates of a zone face are generated, never stored:
///         <c>u = (a + OffsetU) &lt;&lt; Log2U</c> and <c>v = (b + OffsetV) &lt;&lt; Log2V</c> (32-bit, a left shift by a
///         register whose low byte is the field, so 32..255 give 0), with (a, b) the vertex's (x, row) on floors and
///         ceilings and (row or -row, height) or (x or -x, height) on walls, all in 1/256 tile; <see cref="Log2U" /> and
///         <see cref="Log2V" /> are SHIFTS (2^s texels per tile; retail 1..7) and the offsets are added before them (in
///         1/256 tile). Then u is negated under flag 0x02 (which also swaps the x-edge wall modes) and v under 0x01; a face
///         whose surface carries 0x20 is not drawn; 0x40 and 0x80 decrease <see cref="OffsetU" /> and
///         <see cref="OffsetV" /> by 4 every rendered frame (a scroll). Retail flags: 0 x340, 0x20 x8, 0x80 x1 (azra 9),
///         0x01 x2 (fearfrst 12, 13). The texel is <c>texture[(v &gt;&gt; 8) &amp; 127][(u &gt;&gt; 8) &amp; 127]</c> of
///         texture <see cref="DrawnTextureIndex" />. Field names are kept so the <c>SSUR</c> records do not change.
///     </para>
/// </summary>
/// <param name="Log2U">Byte +0: the u shift, 2^s texels per tile (loaded signed; a shift amount of 32..255 gives 0).</param>
/// <param name="Log2V">Byte +1: the v shift, 2^s texels per tile.</param>
/// <param name="OffsetU">s16 at +2: added to the u source before the shift, in 1/256 tile.</param>
/// <param name="OffsetV">s16 at +4: added to the v source before the shift, in 1/256 tile.</param>
/// <param name="Flags">Byte +6: 0x01 negate v, 0x02 negate u, 0x20 not drawn, 0x40/0x80 scroll u/v.</param>
/// <param name="TextureIndex">Byte +7: the index into the zone's <c>.ztx</c> texture set as stored (see <see cref="DrawnTextureIndex" />).</param>
internal sealed record ShadowkeySurface(
    byte Log2U,
    byte Log2V,
    short OffsetU,
    short OffsetV,
    byte Flags,
    byte TextureIndex)
{
    /// <summary>The flag that negates v.</summary>
    public const byte NegateVFlag = 0x01;

    /// <summary>The flag that negates u and swaps the x-edge wall modes 1 and 0.</summary>
    public const byte NegateUFlag = 0x02;

    /// <summary>The flag that hides every face drawn with the surface.</summary>
    public const byte HiddenFlag = 0x20;

    /// <summary>The flag that scrolls u (4/256 tile per rendered frame).</summary>
    public const byte ScrollUFlag = 0x40;

    /// <summary>The flag that scrolls v (4/256 tile per rendered frame).</summary>
    public const byte ScrollVFlag = 0x80;

    /// <summary>True when the game negates v (flag 0x01).</summary>
    public bool NegatesV => (Flags & NegateVFlag) != 0;

    /// <summary>True when the game negates u and swaps the x-edge wall modes (flag 0x02).</summary>
    public bool NegatesU => (Flags & NegateUFlag) != 0;

    /// <summary>True when the game draws no face with this surface (flag 0x20).</summary>
    public bool IsHidden => (Flags & HiddenFlag) != 0;

    /// <summary>True when the game scrolls the u offset (flag 0x40).</summary>
    public bool ScrollsU => (Flags & ScrollUFlag) != 0;

    /// <summary>True when the game scrolls the v offset (flag 0x80).</summary>
    public bool ScrollsV => (Flags & ScrollVFlag) != 0;

    /// <summary>
    ///     The texture the game draws: byte 7 loaded signed and clamped to [0, 255], so 0x80..0xFF draw texture 0
    ///     (0x1005D7CC, 0x1005DE30..0x1005DE3C; retail maximum 21, so only synthetic data reaches the clamp).
    /// </summary>
    public int DrawnTextureIndex => TextureIndex < 0x80 ? TextureIndex : 0;
}
