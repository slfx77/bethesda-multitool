using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     How a Shadowkey mesh record is shown so it reads as <c>6r51.app</c> draws it: the record's x negated and each face's
///     corners reversed (docs/formats/shadowkey-6r51-entity-composite-20261027.md).
/// </summary>
/// <remarks>
///     <para>
///         Read and emulated (2026-10-27, investigator and binding verifier): the mesh drawer composes a placed record
///         through E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1) (0x10073A70, called at 0x100571FC) under a proper zone
///         camera (0x10073760). In BMT's zone frame (x, row, height) that map is the proper mesh-to-zone map with the
///         record's x mirrored (36 of 36 yaws emulated); 375 of 380 thin door leaves hang in their doorways under it, 19
///         without the mirror. The drawer culls by screen winding before every rasterizer (0x100566D0, unconditional), so
///         reversing each face's corner order together with the mirror keeps the face set the game draws.
///     </para>
///     <para>
///         The rule lives here, in the reader, so every Shadowkey mesh document (Standalone, Placement and Sky shapes) and
///         the Assets preview show the game's handedness and every placement matrix stays a proper rotation. A record is
///         drawn by the game only placed; that its standalone picture is the placed one is Inferred.
///     </para>
/// </remarks>
internal static class ShadowkeyRecordHandedness
{
    /// <summary>The evidence a document states for the mirror (the mesh header row's <c>handedness</c>).</summary>
    public const string Evidence =
        "the record's x is negated and each face's corners reversed so the record shows as 6r51.app draws it: the " +
        "placed composite E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1) (0x10073A70, called at 0x100571FC) is the " +
        "reader's proper map with the record's x mirrored (36 of 36 yaws emulated), under a proper zone camera " +
        "(0x10073760); 375 of 380 thin doors hang in their doorways under it, 19 without the mirror; reversing the " +
        "corners keeps the face set the drawer's unconditional screen-winding cull (0x100566D0) draws";

    /// <summary>The position a stored record vertex is shown at: (-x, y, z).</summary>
    /// <param name="stored">The record vertex as stored.</param>
    /// <returns>The shown position.</returns>
    /// <remarks>
    ///     The game negates an integer, which has no negative zero, so x is written <c>0f - x</c>: a stored 0 shows as
    ///     +0.0, as the oracle's digests and gate 2's bitwise float compare expect. Unary minus would give -0.0 (sign bit
    ///     set) and move every digest over a record with an x = 0 vertex.
    /// </remarks>
    public static Vector3 Drawn(Vector3 stored)
    {
        return new Vector3(0f - stored.X, stored.Y, stored.Z);
    }

    /// <summary>A face's corners in shown order: (a, c, b), the stored order reversed after its first corner.</summary>
    /// <param name="a">The stored first corner.</param>
    /// <param name="b">The stored second corner.</param>
    /// <param name="c">The stored third corner.</param>
    /// <returns>The shown corners.</returns>
    public static (int A, int B, int C) DrawnCorners(int a, int b, int c)
    {
        return (a, c, b);
    }
}
