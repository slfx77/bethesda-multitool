using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>Where a swept circle first meets a blocking ground sample (<see cref="BosGroundSweep.Sweep" />).</summary>
/// <param name="Fraction">The fraction of the move allowed before the contact, 0 to below 1.</param>
/// <param name="Normal">
///     The contact's ground-plane normal, unit length, world x and y: from the blocking sample's corner toward the circle's
///     centre at the contact.
/// </param>
/// <param name="Record">The index of the ground record holding the sample.</param>
/// <param name="Column">The sample's column in the record's frame (sample units, before the patch's X0).</param>
/// <param name="Row">The sample's row in the record's frame (sample units, before the patch's Y0).</param>
internal readonly record struct BosGroundSweepContact(float Fraction, Vector2 Normal, int Record, int Column, int Row);

/// <summary>
///     The engine's swept-circle wall test over the ground samples (SLUS_205.39 0x001A9F38, called by the player's wall
///     sweep 0x00182840 at 0x001828AC with mask 1 and 4-unit steps; the walk reverse engineering of 2026-10-13 and its
///     independent verifier): how far a vertical circle of a given radius moves along a straight path before a blocking
///     sample corner stops it. Only ground samples block a move: no drawn geometry takes part (the physics' one element
///     query is the water test, 0x001AED10), and there is no ceiling.
/// </summary>
/// <remarks>
///     <para>
///         The records are those <see cref="BosGroundFloorSearch.Gather" /> returns for the box of the path's two ends
///         widened by r (cap 256, so at most <see cref="RecordLimit" />). In sample units: rs = r/4, the path's length
///         L = |(dx/4, dy/4)| and its unit direction, dz per unit length dz/L, k = ceil(rs), and the reference floor
///         floor(min(z, z + dz)). In each record's frame (<see cref="BosGroundQuery.Local" />'s rotation, the direction
///         rotated alike) the rows and columns from the start's and the end's sample, widened by k on the low side and
///         k + 1 on the high side, are scanned inside the patch. A sample corner (column, row) blocks when all of these hold
///         [read at 0x001AA350..0x001AA44C]: its height h, 32,000 when it carries a masked bit (bit 0 for the player) and
///         (s &gt;&gt; 4) + base otherwise, is at least the reference floor + <see cref="RiseLimit" /> (0x001AA370); it lies
///         within rs + 0.01 of the path's line and not behind the start (along &gt;= 0); and z + along x dz/L + 12 &lt;= h
///         (0x001AA438). Its contact is t = along - sqrt(rs^2 - perp^2) (0 when the root's argument is not positive), and
///         the first contact with 0 &lt;= t &lt; L wins; the move is allowed to the fraction t / L.
///     </para>
///     <para>
///         The normal is the circle's centre at the contact minus the corner, mapped back from the record's frame and
///         normalized (Assumed: the routine returns a wall normal, but neither report records its formula; the response
///         0x0013EB10, 0x00184C58 removes the velocity along it, so the player slides).
///     </para>
///     <para>
///         Controls (the walk verifier): this reading agrees with the shipped code on 350 of 350 random retail moves, 82 of
///         them blocked; measuring to the sample's centre agrees on 264. On synthetic bands through the shipped code a
///         contact stops the circle at exactly 40 - r from a band at 40 (24, 17.32 and 16 for r = 16, 22.68 and 24); a rise
///         of 11 passes, 12 and 13 block, a bit-0 band blocks at any height, a bit-1 band does not, and the same holds with
///         the world raised 50. Arithmetic: IEEE float32 rounding to nearest, as <see cref="BosGroundFloorSearch" />.
///     </para>
/// </remarks>
internal static class BosGroundSweep
{
    /// <summary>A sample at least this far above the reference floor blocks (0x001AA370): a rise of 11 passes, 12 blocks.</summary>
    public const int RiseLimit = 12;

    /// <summary>The height a sample carrying a masked bit stands for (0x001AA350..0x001AA370): always a wall.</summary>
    public const int MaskedHeight = 32_000;

    /// <summary>The records the sweep keeps at most (its gather cap 0x100, minus one).</summary>
    public const int RecordLimit = 255;

    /// <summary>The slack the path test allows beyond rs, sample units (0x001AA438).</summary>
    public const float PathTolerance = 0.01f;

    /// <summary>Sweeps a circle along a move and returns its first contact (see the type remarks).</summary>
    /// <param name="world">The world.</param>
    /// <param name="radius">The circle's radius, world units (<see cref="BosGroundFloorSearch.PlayerRadius" />).</param>
    /// <param name="start">The circle's start: world x, y and the z its rise test measures from.</param>
    /// <param name="move">The move: world dx, dy and the dz the rise test follows along the path.</param>
    /// <param name="mask">The sample bits that make a wall at any height (<see cref="BosGroundQuery.ObstructionBit" />).</param>
    /// <returns>The first contact, or null when the whole move is allowed (or nothing can be swept: a zero move, a coordinate not finite or out of reach).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The radius is not finite, not positive or above the maximum.</exception>
    public static BosGroundSweepContact? Sweep(BosWorldFile world, float radius, Vector3 start, Vector3 move,
        int mask = BosGroundQuery.ObstructionBit)
    {
        ArgumentNullException.ThrowIfNull(world);
        BosGroundFloorSearch.RequireRadius(radius);
        var endX = start.X + move.X;
        var endY = start.Y + move.Y;
        if (!BosGroundFloorSearch.InDomain(start.X) || !BosGroundFloorSearch.InDomain(start.Y) ||
            !BosGroundFloorSearch.InDomain(endX) || !BosGroundFloorSearch.InDomain(endY) ||
            !float.IsFinite(start.Z) || !float.IsFinite(move.Z))
        {
            return null;
        }

        var stepX = move.X * 0.25f;
        var stepY = move.Y * 0.25f;
        var length = MathF.Sqrt(stepX * stepX + stepY * stepY);
        if (length == 0)
        {
            return null;
        }

        var inverse = 1f / length;
        var path = new SweepPath(stepX * inverse, stepY * inverse, move.Z * inverse, length, start.Z,
            FloorOf(MathF.Min(start.Z, start.Z + move.Z)), radius * 0.25f);
        Candidate? best = null;
        var records = BosGroundFloorSearch.Gather(world, MathF.Min(start.X, endX) - radius,
            MathF.Min(start.Y, endY) - radius, MathF.Max(start.X, endX) + radius, MathF.Max(start.Y, endY) + radius,
            RecordLimit);
        foreach (var record in records)
        {
            best = Scan(world.Ground.PatchAt(record.PatchOffset), record, start, path, mask, best);
        }

        return best is { } contact ? Contact(contact, path, inverse) : null;
    }

    /// <summary>floor(z) as an integer, clamped far outside any ground height so the conversion cannot overflow.</summary>
    private static int FloorOf(float z)
    {
        return (int)Math.Clamp(Math.Floor(z), -1_000_000_000d, 1_000_000_000d);
    }

    /// <summary>Scans one record's samples along the path and returns the earliest contact so far.</summary>
    private static Candidate? Scan(BosGroundPatch patch, BosGroundRecord record, Vector3 start, SweepPath path,
        int mask, Candidate? best)
    {
        var dx = start.X - record.OriginX;
        var dy = start.Y - record.OriginY;
        var c = record.Cosine * BosGroundQuery.TrigScale;
        var s = record.Sine * BosGroundQuery.TrigScale;
        var mirrored = (record.Flags & BosGroundRecord.MirroredFlag) != 0;
        var u = (dx * c + dy * s) * 0.25f;
        var du = path.X * c + path.Y * s;
        var v = (mirrored ? dx * s - dy * c : -dx * s + dy * c) * 0.25f;
        var dv = mirrored ? path.X * s - path.Y * c : -path.X * s + path.Y * c;
        var startColumn = (long)MathF.Floor(u);
        var startRow = (long)MathF.Floor(v);
        var endColumn = (long)MathF.Floor(u + du * path.Length);
        var endRow = (long)MathF.Floor(v + dv * path.Length);
        var reach = (int)MathF.Ceiling(path.Quarter);
        var firstRow = Math.Max(Math.Min(startRow, endRow) - reach, patch.Y0);
        var lastRow = Math.Min(Math.Max(startRow, endRow) + reach + 1, patch.Y0 + (long)patch.Height - 1);
        var firstColumn = Math.Max(Math.Min(startColumn, endColumn) - reach, patch.X0);
        var lastColumn = Math.Min(Math.Max(startColumn, endColumn) + reach + 1, patch.X0 + (long)patch.Width - 1);
        var limit = best?.T ?? path.Length;
        for (var row = firstRow; row <= lastRow; row++)
        {
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var sample = BosGroundQuery.Sample(patch, (int)(column - patch.X0), (int)(row - patch.Y0));
                var height = (sample & mask) != 0
                    ? MaskedHeight
                    : BosGroundQuery.SampleHeight(sample) + record.BaseHeight;
                if (height < path.Reference + RiseLimit)
                {
                    continue;
                }

                var pu = column - u;
                var pv = row - v;
                var perpendicular = pu * dv - pv * du;
                var along = pu * du + pv * dv;
                if (MathF.Abs(perpendicular) > path.Quarter + PathTolerance || along < 0 ||
                    !(path.Z + along * path.Rise + RiseLimit <= height))
                {
                    continue;
                }

                var root = path.Quarter * path.Quarter - perpendicular * perpendicular;
                var t = along - (root > 0 ? MathF.Sqrt(root) : 0f);
                if (t >= 0 && t < limit)
                {
                    limit = t;
                    best = new Candidate(t, record, column, row, u + du * t, v + dv * t);
                }
            }
        }

        return best;
    }

    /// <summary>The contact of the earliest candidate: its fraction and its normal mapped back to the world.</summary>
    private static BosGroundSweepContact Contact(Candidate candidate, SweepPath path, float inverse)
    {
        var record = candidate.Record;
        var c = record.Cosine * BosGroundQuery.TrigScale;
        var s = record.Sine * BosGroundQuery.TrigScale;
        var nu = candidate.CenterU - candidate.Column;
        var nv = candidate.CenterV - candidate.Row;
        var normal = (record.Flags & BosGroundRecord.MirroredFlag) != 0
            ? new Vector2(c * nu + s * nv, s * nu - c * nv)
            : new Vector2(c * nu - s * nv, s * nu + c * nv);
        var size = normal.Length();
        normal = size > 0 && float.IsFinite(size)
            ? normal / size
            : -Vector2.Normalize(new Vector2(path.X, path.Y));
        return new BosGroundSweepContact(MathF.Max(candidate.T * inverse, 0f), normal, record.Index,
            (int)candidate.Column, (int)candidate.Row);
    }

    /// <summary>The swept path in sample units.</summary>
    /// <param name="X">The unit direction's x.</param>
    /// <param name="Y">The unit direction's y.</param>
    /// <param name="Rise">dz per unit length.</param>
    /// <param name="Length">The path's length.</param>
    /// <param name="Z">The start's z.</param>
    /// <param name="Reference">floor(min(z, z + dz)), the floor the rise test measures from.</param>
    /// <param name="Quarter">rs, the radius in sample units.</param>
    private readonly record struct SweepPath(
        float X,
        float Y,
        float Rise,
        float Length,
        float Z,
        int Reference,
        float Quarter);

    /// <summary>A blocking corner, its contact distance and where the circle's centre stands when it touches it.</summary>
    private readonly record struct Candidate(
        float T,
        BosGroundRecord Record,
        long Column,
        long Row,
        float CenterU,
        float CenterV);
}
