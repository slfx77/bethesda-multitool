using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The frame and units of an Arena scene document: native units of 128 per voxel, +X east, +Y up, +Z south (north -Z),
///     the frame A.EXE draws, read from the executable on 2026-10-07 (docs/formats/arena-orientation-20261007.md; evidence
///     TestOutput/arena-orientation-re-20261007).
/// </summary>
/// <remarks>
///     <para>
///         The frame (<see cref="FrameEvidence" />): MIF column = x &gt;&gt; 7 and row = z &gt;&gt; 7 in A.EXE's own
///         position words (x west, y down, z south), neither reversed; north is -row, so row 0 is the north edge and column
///         0 the east edge, and the game's 3D view is proper. Voxel (c, r) therefore spans X from 128 (W - 1 - c) to
///         128 (W - c) and Z from 128 r to 128 (r + 1), which is exactly where <see cref="ArenaSceneAssembler" /> puts it
///         (in voxels) before its Y-down storage. A native point (x, y, z) is the document point (128 W - x, -y, z): the
///         map diag(-1, -1, 1) plus a translation, a half turn about Z, so the document is a proper image of the game. The
///         XnGine readers' half turn about X would only turn the scene 180 degrees about +Y.
///     </para>
///     <para>
///         The basis (<see cref="Basis" />) states the triple the XnGine readers state, read for Arena: forward is the side
///         of the world that faces the zero-heading camera and right is that camera's screen right. A.EXE's heading 0
///         looks south (+Z) and turns clockwise, so forward is north (-Z) and right is west (-X), right x up = forward as in
///         <c>XnGineModelBasis</c>. Up is +Y, so the GLB writer applies no rotation.
///     </para>
///     <para>
///         Units (<see cref="Units" />): 128 native units per voxel, the positional unit A.EXE's position words and every
///         Arena table use; 2 m per voxel is the design's weak row (section 4.1, RE-5), not a measurement.
///     </para>
/// </remarks>
internal static class ArenaSceneUnits
{
    /// <summary>Native units per voxel: Arena's positional unit (<see cref="ArenaSceneAssembler.ArenaUnitsPerVoxel" />).</summary>
    public const float NativeUnitsPerVoxel = ArenaSceneAssembler.ArenaUnitsPerVoxel;

    /// <summary>Meters per native unit: 2 m per voxel over 128 units, 1/64 (exact in binary; Assumed, weak, RE-5).</summary>
    public const double MetersPerUnit = 2.0 / 128;

    /// <summary>The frame rule every Arena document follows.</summary>
    public const string FrameRuleId = "bmt.arena.frame/1";

    /// <summary>Why the document frame is proper and where north is.</summary>
    public const string FrameEvidence =
        "read from A.EXE (v1.07 ACD.EXE, v1.06 and v1.04, 2026-10-07; docs/formats/arena-orientation-20261007.md, " +
        "TestOutput/arena-orientation-re-20261007): position words C3D0 = x, C3D2 = eye height (y down), C3D4 = z; MIF " +
        "column = x >> 7 and row = z >> 7, neither reversed (map lookup 0000:F697 and the cell word 2294:01D7 use " +
        "row * 256 + col * 2; the plane copy 0000:EB53 keeps rows; the loader 0000:E8C9 puts MHDR start x into C3D0 and " +
        "start y into C3D4); heading 0 looks south and turns clockwise (movement 0000:F8E1, compass 0000:4D7C); north is " +
        "-row (direction words 2DA2:0470, automap 0000:2F6D with N up and E right), so row 0 is the north edge and column " +
        "0 the east edge; the 3D view is proper (projection 0000:ADD4/0000:E032: facing north, east is on the right; " +
        "400/400 random points, the mirrored view 0/400); edge-wall orientation 0x00/0x40/0x80/0xC0 is the voxel's " +
        "N/W/S/E side (0000:CD4C). The document maps a native point (x, y, z) to (128 W - x, -y, z): +X east, +Y up, " +
        "+Z south, a half turn about Z, proper; voxel (c, r) spans X 128 (W - 1 - c) to 128 (W - c), Z 128 r to " +
        "128 (r + 1), as ArenaSceneAssembler builds it";

    /// <summary>The unit evidence every Arena document carries.</summary>
    public const string UnitEvidence =
        "128 native units per voxel, Arena's positional unit (A.EXE's position words: MIF column = x >> 7; *CEILING and " +
        "the raised-platform tables in the same unit; ArenaSceneAssembler.ArenaUnitsPerVoxel), and about 2 m per voxel " +
        "(the design's Arena row: 2.0/128 per unit, door textures filling a voxel face, recalled; weak), so 1/64 m per " +
        "native unit, Assumed; RE-5 (A.EXE voxel and eye constants) pending";

    /// <summary>The document's units: 1/64 m per native unit, Assumed.</summary>
    public static SceneUnits Units { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>
    ///     The document's basis: up +Y, forward -Z (north, the side facing the zero-heading camera), right -X (west, that
    ///     camera's screen right), right-handed, normalized by the reader, ReverseEngineered (see the type remarks).
    /// </summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitY, -Vector3.UnitZ, SceneHandedness.RightHanded,
        normalizedByReader: true, SceneValueProvenance.ReverseEngineered,
        "+X east, +Y up, +Z south, north -Z (" + FrameRuleId + "); A.EXE's heading 0 looks south (+Z) and turns " +
        "clockwise, so the side facing that camera is north (forward -Z) and its screen right is west (right -X), the " +
        "triple XnGineModelBasis states for the XnGine engines; docs/formats/arena-orientation-20261007.md",
        right: -Vector3.UnitX);

    /// <summary>
    ///     Maps one vertex of the voxel assembly's Y-down storage into the document: the assembly built the level in its
    ///     glTF Y-up voxel frame and negated Y alone to store it, so negating Y again returns that frame, and the scale
    ///     to native units is exact (every coordinate is a multiple of 1/128 voxel).
    /// </summary>
    /// <param name="stored">A vertex position as <see cref="ArenaSceneAssembler" /> stores it (voxels, Y down).</param>
    /// <returns>The document position (native units, Y up).</returns>
    public static Vector3 FromAssembly(Vector3 stored)
    {
        return new Vector3(stored.X * NativeUnitsPerVoxel, -stored.Y * NativeUnitsPerVoxel,
            stored.Z * NativeUnitsPerVoxel);
    }

    /// <summary>The document position of a native A.EXE point: (128 W - x, -y, z).</summary>
    /// <param name="width">The map's width in voxels.</param>
    /// <param name="x">The native x (west).</param>
    /// <param name="y">The native y (down; 0 is the floor).</param>
    /// <param name="z">The native z (south).</param>
    /// <returns>The document position.</returns>
    public static Vector3 FromNative(int width, int x, int y, int z)
    {
        return new Vector3(NativeUnitsPerVoxel * width - x, -y, z);
    }

    /// <summary>The document position of a voxel's floor center: X 128 (W - c - 1/2), Y 0, Z 128 (r + 1/2).</summary>
    /// <param name="width">The map's width in voxels.</param>
    /// <param name="column">The voxel column (0 is the east edge).</param>
    /// <param name="row">The voxel row (0 is the north edge).</param>
    /// <returns>The document position.</returns>
    public static Vector3 VoxelCenter(int width, int column, int row)
    {
        return new Vector3(NativeUnitsPerVoxel * (width - column - 0.5f), 0f, NativeUnitsPerVoxel * (row + 0.5f));
    }
}
