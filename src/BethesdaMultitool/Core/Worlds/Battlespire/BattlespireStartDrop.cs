using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     GAME.EXE's start drop: where LoadMap stands the player's feet below the start marker
///     (docs/formats/battlespire-game-exe-walk-20261010.md section 1; read, emulated and verified 2026-10-10).
/// </summary>
/// <remarks>
///     <para>
///         <b>The rule</b> (<c>sub_2ba21</c>, called at 0x236E3 with the marker's truncated x, y, z). A vertical segment
///         from <see cref="WindowAbove" /> above the marker to <see cref="WindowBelow" /> below it (0x2BA4E <c>sub 0x40</c>,
///         0x2BA60 <c>add 0x400</c>; y is DOWN) meets every face of every placed object of type 6 (the OBJD meshes,
///         <c>sub_2cdf9</c>), from either side (the plane test is a sign change, <c>sub_792a0</c> 0x79346); the hit with
///         the SMALLEST y, the topmost surface, is kept when it is below <see cref="Sentinel" /> (the initial best at
///         0x2BA86), truncated toward zero (<c>sub_755a0</c>, <c>frndint</c> under the chop control word 0x0C7F). The marker's
///         own y is returned when nothing beats the sentinel. The feet stand there and the eye 72 above
///         (<see cref="BattlespireWalkMotion.EyeHeight" />).
///     </para>
///     <para>
///         <b>Where BMT queries.</b> Over the composed level the 3D view draws (<see cref="BattlespireWorldSurfaces" />: the
///         scene reader's composition read for inspection, the read the floor plan uses, so the drop costs no second decode
///         when the map was opened first): the placed OBJD meshes, triangulated as the reader draws them; billboards (the
///         drawn flats) and hidden nodes are left out, and markers and lights are not geometry. The query is a vertical
///         line, so no general ray query is needed: each triangle's plane comes from its own corners,
///         (V1 - V0) x (V2 - V0) (GAME.EXE recomputes a plane's normal from its corners at load; the verifier's control with
///         the .3D file's stored normals puts 9 of 707 drops one or two units off), a triangle with no vertical normal
///         component (zero or vertical) is skipped, and containment is tested in plan with the edges included.
///     </para>
///     <para>
///         <b>Precision.</b> BMT works in double precision from the composed float32 positions (exact on every placement
///         turned by quarter turns, which places whole native units) and truncates the EXACT height: a height within
///         <see cref="WholeUnitTolerance" /> of a whole unit counts as that unit. GAME.EXE truncates a float32 value its
///         own chop arithmetic computed, which can land just short of a whole-unit surface: over the 707 start-like FLADs
///         of the 45 levels the exact rule gives the game's feet on 452 and is one unit off on the other 255, always one
///         unit toward zero in the game (this package's <c>scripts/bs_drop_oracle.py</c>); of the seven LoadMap levels, L2
///         (52 against the game's 51) and L8 (-256 against -255). A stated approximation of at most one world unit.
///     </para>
///     <para>
///         <b>Not modeled</b> (none moves any of the seven LoadMap starts; verifier v03): the door sub-levels LoadMap loads
///         with a level, the STRU 0x7A records it removes in single player, the 64 x 64-cell grid, and objects hidden by
///         the mask 0x02 at +0x14. GAME.EXE takes meshes from loose GAMEDATA files first, then 3D.BSA; the scene reader's
///         order differs but resolves every used slot to the same bytes (verifier v02).
///     </para>
/// </remarks>
internal static class BattlespireStartDrop
{
    /// <summary>World units above the marker where the segment starts (0x2BA4E).</summary>
    public const int WindowAbove = 64;

    /// <summary>World units below the marker where the segment ends (0x2BA60).</summary>
    public const int WindowBelow = 1024;

    /// <summary>The initial best y (0x2BA86): a hit at or below it never counts.</summary>
    public const int Sentinel = 10000;

    /// <summary>How close to a whole unit a computed height counts as that unit before truncation.</summary>
    public const double WholeUnitTolerance = 1e-4;

    /// <summary>The drop at a marker over a composed level (see the type remarks).</summary>
    /// <param name="composed">The scene reader's composed level, in the document frame.</param>
    /// <param name="marker">The marker's POSI (world units, y down).</param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>Where the feet stand.</returns>
    public static BattlespireStartDropResult Drop(ModelDocument composed, Bs6Vector marker,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(composed);
        var state = new Search(marker);
        foreach (var (world, primitive) in BattlespireWorldSurfaces.Draws(composed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var points = BattlespireWorldSurfaces.WorldPositions(world, primitive);
            var indices = primitive.Indices;
            for (var i = 0; i + 2 < indices.Count; i += 3)
            {
                if ((uint)indices[i] >= (uint)points.Length || (uint)indices[i + 1] >= (uint)points.Length ||
                    (uint)indices[i + 2] >= (uint)points.Length)
                {
                    continue;
                }

                state.Test(Native(points[indices[i]]), Native(points[indices[i + 1]]), Native(points[indices[i + 2]]));
            }
        }

        return state.Result();
    }

    /// <summary>The drop at a marker over triangles given in GAME.EXE's frame (see the type remarks).</summary>
    /// <param name="triangles">Triangles in world units, y down, each with its corners in stored order.</param>
    /// <param name="marker">The marker's POSI (world units, y down).</param>
    /// <returns>Where the feet stand.</returns>
    public static BattlespireStartDropResult Drop(IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> triangles,
        Bs6Vector marker)
    {
        ArgumentNullException.ThrowIfNull(triangles);
        var state = new Search(marker);
        foreach (var (a, b, c) in triangles)
        {
            state.Test(a, b, c);
        }

        return state.Result();
    }

    /// <summary>
    ///     A surface's y as the feet's y: the nearest whole unit when the height lies within
    ///     <see cref="WholeUnitTolerance" /> of it, then truncated toward zero (see the type remarks).
    /// </summary>
    /// <param name="surface">The surface's y (world units, y down).</param>
    /// <returns>The feet's y.</returns>
    public static int Feet(double surface)
    {
        var whole = Math.Round(surface);
        var exact = Math.Abs(surface - whole) <= WholeUnitTolerance ? whole : surface;
        return (int)Math.Truncate(exact);
    }

    /// <summary>A document-frame point (native units, Q-turned) in GAME.EXE's frame (world units, y down).</summary>
    private static Vector3 Native(Vector3 document)
    {
        return new Vector3(document.X / BattlespireWorldFrame.NativeUnitsPerWorldUnit,
            -document.Y / BattlespireWorldFrame.NativeUnitsPerWorldUnit,
            -document.Z / BattlespireWorldFrame.NativeUnitsPerWorldUnit);
    }

    /// <summary>The vertical line's running best (see the type remarks).</summary>
    private sealed class Search(Bs6Vector marker)
    {
        private readonly double _x = marker.X;
        private readonly double _y = marker.Y;
        private readonly double _z = marker.Z;
        private double? _best;
        private int _hits;

        /// <summary>Tests one triangle given in GAME.EXE's frame.</summary>
        public void Test(Vector3 a, Vector3 b, Vector3 c)
        {
            double ax = a.X, ay = a.Y, az = a.Z;
            double ux = b.X - ax, uy = b.Y - ay, uz = b.Z - az;
            double vx = c.X - ax, vy = c.Y - ay, vz = c.Z - az;
            var nx = uy * vz - uz * vy;
            var ny = uz * vx - ux * vz;
            var nz = ux * vy - uy * vx;
#pragma warning disable S1244 // exact zero: no vertical normal component (a zero or vertical face), which the line never crosses
            if (ny == 0 || !double.IsFinite(nx) || !double.IsFinite(ny) || !double.IsFinite(nz))
#pragma warning restore S1244
            {
                return;
            }

            // Containment in plan (x, z), edges included: the three edge cross products never take both signs.
            var d0 = ux * (_z - az) - uz * (_x - ax);
            var d1 = (c.X - (double)b.X) * (_z - b.Z) - (c.Z - (double)b.Z) * (_x - b.X);
            var d2 = (ax - c.X) * (_z - c.Z) - (az - c.Z) * (_x - c.X);
            if ((d0 < 0 || d1 < 0 || d2 < 0) && (d0 > 0 || d1 > 0 || d2 > 0))
            {
                return;
            }

            // Strictly inside the window (a surface exactly 64 above is ignored, as GAME.EXE ignores BARCKIN's) and above
            // the sentinel.
            var height = ay - (nx * (_x - ax) + nz * (_z - az)) / ny;
            if (double.IsNaN(height) || height <= _y - WindowAbove || height >= _y + WindowBelow || height >= Sentinel)
            {
                return;
            }

            _hits++;
            if (_best is null || height < _best.Value)
            {
                _best = height;
            }
        }

        /// <summary>The feet: the best surface's, or the marker's own y.</summary>
        public BattlespireStartDropResult Result()
        {
            return _best is { } surface
                ? new BattlespireStartDropResult(Feet(surface), surface, _hits)
                : new BattlespireStartDropResult((int)_y, null, 0);
        }
    }
}
