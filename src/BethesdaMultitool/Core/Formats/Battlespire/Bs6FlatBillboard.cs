using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     What a flat billboard needs from its sprite: the bound image's pixel size and its BHDR +22 draw scale
///     (<see cref="BsiImage.DrawScale" />; one texel spans <c>DrawScale / 256</c> world units).
/// </summary>
/// <param name="Width">The image's width in texels (BHDR +4).</param>
/// <param name="Height">The image's height in texels (BHDR +6).</param>
/// <param name="DrawScale">BHDR +22.</param>
internal readonly record struct Bs6FlatSpriteSize(int Width, int Height, int DrawScale);

/// <summary>
///     Builds the quad that stands in for one Battlespire <c>FLAT</c> GAME.EXE draws: since 2026-10-07
///     only the character sprites and the fires (90 retail FLADs), the other 2,182 being markers the
///     game never draws (<see cref="Bs6FlatRules" />).
///     <para>
///         ⛔⛔
///         <b>
///             Flats were recorded as blocked on the undecoded mesh textures. That was assumed,
///             never checked, and it is wrong (2026-09-06).
///         </b>
///         The mesh blocker is an UNNAMED <c>u16</c>
///         texture reference; a flat names its sprite outright in <c>FILN</c>, and named
///         <c>BSI</c> images already decode. Measured over the 47 <c>BS6.BSA</c> entries: 27 of 28
///         distinct names resolve to a BSI entry, covering <b>2,272 of 2,319</b> references — and
///         2,272 is exactly the retail flat count. The 47 that miss are all the name
///         <c>structs</c>, which is not a flat.
///     </para>
///     <para>
///         ⚠ <b><c>SCAL</c> is NOT the size.</b> It is 0 on 2,262 of the 2,272 retail flats (seven
///         distinct values in all; the outliers are 56 four times, 30 twice, and one each of 23, 25,
///         43 and 219). Scaling by it makes almost every flat vanish. The quad is sized from the
///         SPRITE's own pixel dimensions instead.
///     </para>
///     <para>
///         <b>Size, traced 2026-10-07</b> (static trace plus full-chain emulation on the retail bytes,
///         verified independently; TestOutput/battlespire-flat-size-re-20261007/REPORT.md and its
///         -verify sibling): GAME.EXE draws a texel <c>s16[record +0x16] / 256</c> world units across on
///         both axes (0x8B747..0x8B76A) and adds a constant 0 for a FLAT (0x3DBBE), and record +0x16 is
///         BHDR +22 copied verbatim from the bound image (see <see cref="Bs6FlatRules" />). So a W x H
///         sprite is <c>W x DrawScale / 256</c> by <c>H x DrawScale / 256</c> world units. Retail: 256
///         (one world unit per texel) on the three fire sprites, 66 to 125 on the 15 character sprites'
///         28 flats, which the former assumption of one world unit per texel drew two to four times too
///         large. Only the 90 FLADs GAME.EXE draws get a billboard; the 2,182 markers do not
///         (<see cref="Bs6SceneAssembler.AssembleFlats" />).
///     </para>
///     <para>
///         <b>Anchor</b> (RE-28 B1, 2026-10-07, read from GAME.EXE and emulated, verified): every BS6
///         FLAT (object type 0x21) is submitted with the constant flags 1 (0x3DBC0), which selects the
///         CENTERED corner handler <c>sub_8B840</c>, and the loader adds nothing after POSI
///         (0x253F2..0x25407), so the quad is centered on its position. The retail control agrees: the
///         fire sprites stand on the fire pits, torches and fireplaces below them for 55 of 62
///         placements when centered and for 0 of 62 when standing on their base, this class's former
///         reading.
///     </para>
///     <para>
///         ⚠ A billboard faces the camera at runtime; a GLB is static. The quad is emitted TWICE
///         with opposite winding and normals so it is visible from either side whatever the viewer
///         culls. That is a presentation choice for a static export, not a claim about the engine
///         (which never shows a flat's back).
///     </para>
///     <para>
///         Each copy is wound counter-clockwise about its own normal by the right-hand rule, because
///         GAME.EXE displays the native frame right-handed (RE-27, 2026-10-06) and the GLB exporter
///         maps it by a rotation that keeps the winding. Until then the two copies carried the
///         opposite relation, which made each one's winding front face away from its normal.
///         The texture's u runs along +X, the camera's right, and v down, as GAME.EXE draws a flat
///         (RE-28 U7 and U8, read, emulated and verified: the texture origin is the (-h, top) corner,
///         0x8B7DC..0x8B803, and u runs along column 0 of the flat matrix, 0x89F6C..0x89FF7); a FLAT
///         is never mirrored (the only mirror, flag bit 0x20, is set for actors alone).
///     </para>
/// </summary>
internal static class Bs6FlatBillboard
{
    /// <summary>
    ///     Texture archive number reserved for flat sprites, so a flat's material cannot collide
    ///     with a mesh's real (archive, record) reference in the same scene. ⚠ A Battlespire mesh
    ///     material's "archive" is the HIGH WORD of its 32-bit texture key (any value 0..0xFFFF, the
    ///     retail maximum being 0xC842 for names starting with "ww"), so the sentinel sits ABOVE
    ///     the 16-bit range — 0x7FFF, the earlier value, was a legal high word.
    /// </summary>
    public const int FlatTextureArchive = 0x10000;

    /// <summary>
    ///     Builds the billboard for one sprite, <c>pixelWidth x drawScale / 256</c> by <c>pixelHeight x drawScale / 256</c>
    ///     world units (see the type remarks).
    ///     <para>
    ///         ⚠ Built in the game's own <b>Y-DOWN</b> space, the space
    ///         <see cref="Bs6SceneAssembler.Placement" /> works in, so "up" is -Y, and CENTERED on the
    ///         placement position as GAME.EXE draws a FLAT: the quad spans
    ///         <c>y in [-height / 2, height / 2]</c>. The former base anchor (<c>y in [-height, 0]</c>)
    ///         floated every fire above its fire pit.
    ///     </para>
    /// </summary>
    /// <param name="textureRecord">Record index this sprite was registered under.</param>
    /// <param name="pixelWidth">Sprite width in pixels.</param>
    /// <param name="pixelHeight">Sprite height in pixels.</param>
    /// <param name="drawScale">
    ///     The bound image's BHDR +22 (<see cref="BsiImage.DrawScale" />): 256 draws one texel one world unit across.
    ///     Must be positive; no retail flat sprite carries anything else.
    /// </param>
    public static XnGineTriangleMesh Build(int textureRecord, int pixelWidth, int pixelHeight, int drawScale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(drawScale);

        var unitsPerTexel = Bs6FlatRules.WorldUnitsPerTexel(drawScale);
        var width = pixelWidth * unitsPerTexel;
        var height = pixelHeight * unitsPerTexel;
        var halfWidth = width / 2f;
        var halfHeight = height / 2f;

        // UVs are in TEXELS, not normalized (XnGineVertex.TexelUv, as the mesh decoder produces); the origin is the
        // top-left corner (-halfWidth, -halfHeight in Y-down space), u along +X and v down, as GAME.EXE draws a flat.
        var front = new[]
        {
            new XnGineVertex(new Vector3(-halfWidth, -halfHeight, 0), -Vector3.UnitZ, new Vector2(0, 0)),
            new XnGineVertex(new Vector3(halfWidth, -halfHeight, 0), -Vector3.UnitZ, new Vector2(pixelWidth, 0)),
            new XnGineVertex(new Vector3(halfWidth, halfHeight, 0), -Vector3.UnitZ, new Vector2(pixelWidth, pixelHeight)),
            new XnGineVertex(new Vector3(-halfWidth, halfHeight, 0), -Vector3.UnitZ, new Vector2(0, pixelHeight))
        };

        // The same quad facing the other way, so back-face culling cannot make a flat disappear.
        var back = new[]
        {
            new XnGineVertex(front[0].Position, Vector3.UnitZ, front[0].TexelUv),
            new XnGineVertex(front[1].Position, Vector3.UnitZ, front[1].TexelUv),
            new XnGineVertex(front[2].Position, Vector3.UnitZ, front[2].TexelUv),
            new XnGineVertex(front[3].Position, Vector3.UnitZ, front[3].TexelUv)
        };

        var vertices = new List<XnGineVertex>(8);
        vertices.AddRange(front);
        vertices.AddRange(back);

        // Front: counter-clockwise about -Z (toward the zero-angle camera). Back: about +Z.
        var indices = new[]
        {
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7
        };

        var radius = MathF.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight);
        return new XnGineTriangleMesh(
            0,
            radius,
            new Vector3(width, height, 0),
            [new XnGineSubMesh(FlatTextureArchive, textureRecord, vertices, indices)]);
    }
}
