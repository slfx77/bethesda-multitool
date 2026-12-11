using System.Numerics;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A MatFX UV transform as the PSP GE applies it to a placed material's texture coordinates:
///     <c>u' = u right.x + v up.x + pos.x</c>, <c>v' = u right.y + v up.y + pos.y</c>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read</b> (2007-1-31; placed-objects verifier VERDICT.txt claim 17 and section 5.7): the MatFX render 0x1C1674
///         dispatches effect 5 (UVTRANSFORM) to 0x1C11F4 -> 0x1C126C, which writes TMAP 0xC0000101 (texture-matrix mapping of
///         the UV input), TMS and twelve TMATRIX words from the MatFX matrix: right.x, right.y, c, up.x, up.y, c, at.x, at.y,
///         c, pos.x, pos.y, c' (c = [0x2EA258] = 0, c' = [0x2EA25C] = 1), draws, and restores TMAP 0xC0000100 (0x1C1354).
///         The (u, v) input convention of the GE's texture-matrix mode is INFERRED. Effect 6 (DUALUVTRANSFORM) draws its
///         first pass the same way; its second pass (0x1C1E60, the matrix at data+0x30) is not drawn (native row).
///     </para>
///     <para>
///         <b>The stated state</b> (<see cref="Rest" />, approximate): 0x1C11F4 draws WITHOUT a texture matrix while the
///         material's MatFX matrix pointer is null (its <c>beqz</c>), which it is until a UV-animation interpolator writes
///         one. BMT's static scene draws every MatFX material at that state, the identity, which is NOT a time of the
///         animation: every 0xA06 callback runs the UV update 0x1561B8 (-> 0x1BFF08) before it draws (0x157D50, 0x157E0C,
///         0x157EE4, 0x157FA0 and the flush's 0x158248), and every retail placed MatFX material slot carries a UV animation
///         (all 47, 948, 1,340, 1,342, 1,342 and 88 in the six builds;
///         <c>TestOutput/psp-placed-objects-20261019/receipts/out/s14_checks.txt</c>).
///     </para>
///     <para>
///         Against the animations' time-0 keyframes (2007-1-31: 315, over every node of the placed RWS dictionaries'
///         animations, all of type 0x1C1; <c>receipts/out/s17_uvanim_t0_detail.txt</c> there): the identity equals 258 of
///         them and none of the other 57. 45 of those differ in their scales and translations only; the other 12 are the
///         <c>Water_drip_planes</c> animation of six Rhalta zones, one node within 1e-7 of the identity and one a quarter
///         turn (theta pi / 2) with scales (-0.316, 1.083) and a translation (0.416, -0.083). The PSP scheme 0x1C1
///         interpolates keyframes at 0x276AC4 and writes the transform at 0x2769DC. The caller passes the resulting
///         matrix pointers to the MatFX setter at 0x1BFF08. BMT continues to use the identity instead of sampling them.
///     </para>
/// </remarks>
/// <param name="Right">The matrix's right row: (right.x, right.y).</param>
/// <param name="Up">The matrix's up row: (up.x, up.y).</param>
/// <param name="Position">The matrix's position row: (pos.x, pos.y).</param>
internal readonly record struct OblivionPspMatFxUvTransform(Vector2 Right, Vector2 Up, Vector2 Position)
{
    /// <summary>The identity transform.</summary>
    public static OblivionPspMatFxUvTransform Identity { get; } = new(Vector2.UnitX, Vector2.UnitY, Vector2.Zero);

    /// <summary>
    ///     The transform BMT's static scene draws every placed MatFX material with (see the type remarks): the identity, the
    ///     state before any UV-animation interpolator writes a matrix, not a time of the animation (approximate).
    /// </summary>
    public static OblivionPspMatFxUvTransform Rest => Identity;

    /// <summary>A texture coordinate transformed (see the type remarks).</summary>
    /// <param name="uv">The stored coordinate.</param>
    /// <returns>The coordinate the GE samples.</returns>
    public Vector2 Apply(Vector2 uv)
    {
        return new Vector2(uv.X * Right.X + uv.Y * Up.X + Position.X, uv.X * Right.Y + uv.Y * Up.Y + Position.Y);
    }
}
