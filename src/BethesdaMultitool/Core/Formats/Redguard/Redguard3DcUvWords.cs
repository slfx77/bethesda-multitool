using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The shared corner-1 and corner-2 UV words of every textured plane of a <see cref="Redguard3DcFile" />, recovered
///     from the gradients the file stores (RG-3DC, 2026-10-28; docs/formats/redguard-rg-exe-3dc-20261028.md).
/// </summary>
/// <remarks>
///     <para>
///         <b>Why they must be recovered (C3a, C3b; Read + Emulated).</b> RG.EXE's 0x348CB0 overwrites a <c>.3DC</c>
///         plane's corner-1 and corner-2 UV slots with P0·N (0x348CE6) and the plane-data pointer (0x348CEA), and
///         0x34817F stores corner 0's UV dword shifted left 4. What the file keeps instead is, per frame and plane, the u
///         and v gradients the builder 0x348363 made from THAT frame's points (P0, P1, P2 of the plane's first corners)
///         and ONE shared pair of words per plane and component: <c>e1 = P1 - P0</c>, <c>L1</c> = bits 8..39 of |e1|²,
///         <c>t = (e1·e2 &lt;&lt; 8) / L1</c> with <c>e2 = P2 - P1</c>, then <c>e2 -= bits 16..47 of (e1 t)</c>,
///         <c>e1n = (e1 &lt;&lt; 25) / L1</c>, <c>e2n = (e2 &lt;&lt; 25) / L2</c>, and
///         <c>G = a e1n + (b - bits 16..47 of (a t)) e2n</c> in 32-bit wrap, a the corner-1 word and b the corner-2 word.
///         <see cref="Basis" /> and <see cref="Gradient" /> restate that arithmetic from the verifier's reading (64-bit
///         products and sums, signed 64-by-32 division truncating toward zero, a quotient outside the int32 range the
///         replica's bail); they are not transliterated.
///     </para>
///     <para>
///         <b>The search (R5, BMT's own; exact reproduction is the acceptance).</b> For each textured plane (texture word
///         at least 0x100, three or more corners) and component, the frames with a basis are V. A candidate pair comes
///         from one frame's stored gradient: its unwrapped value is estimated as the stored value (wide) or
///         stored x 65,536 + 32,768 (narrow), plus k x 2^32 for every k in [-W, W]³ (last component fastest); the 2 x 2
///         least squares of (a, w) over (e1n, e2n) is rounded, a ± 1 and w ± 1 tried (a outer), b = w + bits 16..47 of
///         (a t), and the pairs in int16 range that reproduce the frame kept in order found (<see cref="Candidates" />). A
///         candidate reproduces a frame when its gradient equals the stored value (wide) or its arithmetic &gt;&gt; 16 does
///         (narrow). Stage 1: six seeds <c>V[:: max(1, |V| / 6)]</c> at window 1, every distinct candidate scored on every
///         frame of V, the best (most frames, first found) accepted when it reproduces all of V. Stage 2: every frame of V
///         as a seed at window 8, stopping at the first candidate that reproduces all of V. Stage 3: the best of stages 1
///         and 2, partial. Stage 4: no candidate, (0, 0), unrecovered (also a plane with no basis in any frame).
///     </para>
///     <para>
///         ⚠ The estimate is rounded EXACTLY as the reference that produced the retail pins rounds it (design review D9):
///         Python's <c>round(num / det)</c>, the correctly rounded double of the exact quotient, then round half to even
///         (<see cref="RoundAsPython" />). An exact BigInteger rounding differs only within one double ulp of a
///         half-integer, which could move a candidate's order and so a tie (53 retail planes have two exact pairs).
///     </para>
///     <para>
///         <b>Cost (design review D8).</b> Stage 2 is bounded by <see cref="MaximumWidenedEstimates" /> per file; past it the
///         remaining components take stage 3 or 4 and <see cref="SearchBudgetReached" /> is set (the readers raise a
///         Warning). The bound is above the measured retail worst case: the stage-2 and stage-3 components of each file
///         times its frames times 4,913 estimates, at most 13,284,752 (DRAMA003, 208 components over 13 frames), so it
///         never binds on retail. Recovered words are kept per file content (SHA-256) for the process, at most
///         <see cref="MaximumCachedFiles" /> files, so a file a map and the Assets pane both read is recovered once.
///     </para>
/// </remarks>
internal sealed class Redguard3DcUvWords
{
    /// <summary>The smallest texture word of a textured plane (archives 0 and 1 are solid colors).</summary>
    public const int TexturedWord = 0x100;

    /// <summary>Stage 1's seed count.</summary>
    public const int SampledSeeds = 6;

    /// <summary>Stage 1's wrap window.</summary>
    public const int SampledWindow = 1;

    /// <summary>Stage 2's wrap window.</summary>
    public const int WidenedWindow = 8;

    /// <summary>The most stage-2 estimates (k vectors at window 8) one file may take: 2^24 (see the type remarks).</summary>
    public const long MaximumWidenedEstimates = 1L << 24;

    /// <summary>The most files whose words the process keeps.</summary>
    public const int MaximumCachedFiles = 512;

    private static readonly ConcurrentDictionary<string, Redguard3DcUvWords> Recovered = new(StringComparer.Ordinal);

    private Redguard3DcUvWords(IReadOnlyList<Redguard3DcPlaneUv?> planes, IReadOnlyList<int> stages,
        long validPlaneFrames, long reproducedPlaneFrames, long bailPlaneFrames, bool budgetReached,
        IReadOnlyList<int> validByFrame, IReadOnlyList<int> reproducedByFrame)
    {
        Planes = planes;
        ValidByFrame = validByFrame;
        ReproducedByFrame = reproducedByFrame;
        ComponentStages = stages;
        ValidPlaneFrames = validPlaneFrames;
        ReproducedPlaneFrames = reproducedPlaneFrames;
        BailPlaneFrames = bailPlaneFrames;
        SearchBudgetReached = budgetReached;
        var corners = new (int U, int V)[]?[planes.Count];
        int textured = 0, exact = 0, partial = 0, unrecovered = 0;
        for (var k = 0; k < corners.Length; k++)
        {
            if (planes[k] is not { } plane)
            {
                continue;
            }

            corners[k] = [(plane.U0, plane.V0), (plane.U1, plane.V1), (plane.U2, plane.V2)];
            textured++;
            var worst = Math.Max((int)plane.UStage, (int)plane.VStage);
            if (worst <= 2)
            {
                exact++;
            }
            else if (worst == 3)
            {
                partial++;
            }
            else
            {
                unrecovered++;
            }
        }

        CornerUvs = corners;
        TexturedPlanes = textured;
        ExactPlanes = exact;
        PartialPlanes = partial;
        UnrecoveredPlanes = unrecovered;
    }

    /// <summary>One entry per plane: the recovered UVs, or null for an untextured plane or one with fewer than 3 corners.</summary>
    public IReadOnlyList<Redguard3DcPlaneUv?> Planes { get; }

    /// <summary>
    ///     Per plane, corners 0, 1 and 2 as (U0, V0), (U1, V1) and (U2, V2), the <c>.3D</c> convention (corner 1 relative
    ///     to corner 0, corner 2 to corner 1), or null for a plane the parse keeps as stored.
    /// </summary>
    public IReadOnlyList<(int U, int V)[]?> CornerUvs { get; }

    /// <summary>Components per stage: index 1 to 4 (index 0 unused).</summary>
    public IReadOnlyList<int> ComponentStages { get; }

    /// <summary>Textured planes with three or more corners.</summary>
    public int TexturedPlanes { get; }

    /// <summary>Planes whose two components reproduce every frame with a basis (stages 1 and 2).</summary>
    public int ExactPlanes { get; }

    /// <summary>Planes whose worse component is partial (stage 3).</summary>
    public int PartialPlanes { get; }

    /// <summary>Planes whose worse component is unrecovered (stage 4).</summary>
    public int UnrecoveredPlanes { get; }

    /// <summary>Plane-frames whose builder basis exists.</summary>
    public long ValidPlaneFrames { get; }

    /// <summary>Plane-frames, of <see cref="ValidPlaneFrames" />, whose two components the recovered words reproduce.</summary>
    public long ReproducedPlaneFrames { get; }

    /// <summary>Plane-frames whose builder basis bails (L1 or L2 zero, or a quotient outside int32): Open O-2.</summary>
    public long BailPlaneFrames { get; }

    /// <summary>Whether stage 2 stopped at <see cref="MaximumWidenedEstimates" /> (never on retail).</summary>
    public bool SearchBudgetReached { get; }

    /// <summary>Per frame, the textured planes whose builder basis exists in it.</summary>
    public IReadOnlyList<int> ValidByFrame { get; }

    /// <summary>Per frame, of <see cref="ValidByFrame" />, the planes whose two components the words reproduce in it.</summary>
    public IReadOnlyList<int> ReproducedByFrame { get; }

    /// <summary>
    ///     Recovers every textured plane's words (see the type remarks), observing cancellation during each bounded search batch. A canceled or
    ///     failed recovery is not kept.
    /// </summary>
    /// <param name="file">The parsed stack.</param>
    /// <param name="cancellationToken">Cancels between planes and during UV-word search.</param>
    /// <returns>The words.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Redguard3DcUvWords Recover(Redguard3DcFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var key = Convert.ToHexStringLower(SHA256.HashData(file.Bytes.Span));
        if (Recovered.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var words = Solve(file, cancellationToken);
        if (Recovered.Count < MaximumCachedFiles)
        {
            Recovered.TryAdd(key, words);
        }

        return words;
    }

    /// <summary>
    ///     The builder's basis on one frame's (P0, P1, P2) (C3b, 0x348363), or null where the builder bails: L1 or L2 is 0,
    ///     or a quotient leaves the int32 range (the game's handling of that frame is Open, O-2).
    /// </summary>
    public static Redguard3DcBasis? Basis(XnGineMeshPoint p0, XnGineMeshPoint p1, XnGineMeshPoint p2)
    {
        unchecked
        {
            var e1x = p1.X - p0.X;
            var e1y = p1.Y - p0.Y;
            var e1z = p1.Z - p0.Z;
            var l1 = Bits8To39((long)e1x * e1x + (long)e1y * e1y + (long)e1z * e1z);
            if (l1 == 0)
            {
                return null;
            }

            var e2x = p2.X - p1.X;
            var e2y = p2.Y - p1.Y;
            var e2z = p2.Z - p1.Z;
            var dot = (long)e1x * e2x + (long)e1y * e2y + (long)e1z * e2z;
            if (!Divide(dot << 8, l1, out var t))
            {
                return null;
            }

            e2x -= Bits16To47((long)e1x * t);
            e2y -= Bits16To47((long)e1y * t);
            e2z -= Bits16To47((long)e1z * t);
            if (!Divide((long)e1x << 25, l1, out var e1nx) || !Divide((long)e1y << 25, l1, out var e1ny) ||
                !Divide((long)e1z << 25, l1, out var e1nz))
            {
                return null;
            }

            var l2 = Bits8To39((long)e2x * e2x + (long)e2y * e2y + (long)e2z * e2z);
            if (l2 == 0)
            {
                return null;
            }

            if (!Divide((long)e2x << 25, l2, out var e2nx) || !Divide((long)e2y << 25, l2, out var e2ny) ||
                !Divide((long)e2z << 25, l2, out var e2nz))
            {
                return null;
            }

            return new Redguard3DcBasis(e1nx, e1ny, e1nz, e2nx, e2ny, e2nz, t);
        }
    }

    /// <summary>
    ///     The builder's gradient for one component (C3b): <c>a e1n + (b - bits 16..47 of (a t)) e2n</c> per axis, in
    ///     32-bit wrap; a is the corner-1 word, b the corner-2 word.
    /// </summary>
    public static (int X, int Y, int Z) Gradient(Redguard3DcBasis basis, int a, int b)
    {
        unchecked
        {
            var w = b - Bits16To47((long)a * basis.T);
            return (a * basis.E1X + w * basis.E2X, a * basis.E1Y + w * basis.E2Y, a * basis.E1Z + w * basis.E2Z);
        }
    }

    /// <summary>Whether a gradient reproduces three stored values: equal (wide), or equal after an arithmetic &gt;&gt; 16 (narrow).</summary>
    public static bool Reproduces((int X, int Y, int Z) gradient, ReadOnlySpan<int> stored, bool narrow)
    {
        return narrow
            ? gradient.X >> 16 == stored[0] && gradient.Y >> 16 == stored[1] && gradient.Z >> 16 == stored[2]
            : gradient.X == stored[0] && gradient.Y == stored[1] && gradient.Z == stored[2];
    }

    /// <summary>
    ///     The candidate pairs one frame's stored component yields at a wrap window (see the type remarks), in the order
    ///     found, each reproducing that frame; empty when the least-squares determinant is 0.
    /// </summary>
    /// <param name="basis">The frame's basis.</param>
    /// <param name="stored">The frame's three stored values of the component (narrow: the int16s; wide: the int32s).</param>
    /// <param name="narrow">Whether the stack is narrow.</param>
    /// <param name="window">The wrap window W: k runs over [-W, W]³.</param>
    /// <param name="cancellationToken">Cancels before search and at most every 64 estimates.</param>
    /// <returns>The pairs (corner-1 word, corner-2 word).</returns>
    public static IReadOnlyList<(int A, int B)> Candidates(Redguard3DcBasis basis, ReadOnlySpan<int> stored,
        bool narrow, int window, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(window);
        cancellationToken.ThrowIfCancellationRequested();
        if (stored.Length != 3)
        {
            throw new ArgumentException("A component has three stored values.", nameof(stored));
        }

        BigInteger e1X = basis.E1X, e1Y = basis.E1Y, e1Z = basis.E1Z;
        BigInteger e2X = basis.E2X, e2Y = basis.E2Y, e2Z = basis.E2Z;
        var a11 = e1X * e1X + e1Y * e1Y + e1Z * e1Z;
        var a22 = e2X * e2X + e2Y * e2Y + e2Z * e2Z;
        var a12 = e1X * e2X + e1Y * e2Y + e1Z * e2Z;
        var det = a11 * a22 - a12 * a12;
        var found = new List<(int A, int B)>();
        if (det.IsZero)
        {
            return found;
        }

        Span<long> estimate = stackalloc long[3];
        for (var c = 0; c < 3; c++)
        {
            estimate[c] = narrow ? stored[c] * 65536L + 32768L : stored[c];
        }

        var wanted = stored.ToArray();
        const long turn = 1L << 32;
        var estimates = 0;
        for (var k0 = -window; k0 <= window; k0++)
        {
            for (var k1 = -window; k1 <= window; k1++)
            {
                for (var k2 = -window; k2 <= window; k2++)
                {
                    if ((estimates++ & 63) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    BigInteger gx = estimate[0] + k0 * turn;
                    BigInteger gy = estimate[1] + k1 * turn;
                    BigInteger gz = estimate[2] + k2 * turn;
                    var r1 = gx * e1X + gy * e1Y + gz * e1Z;
                    var r2 = gx * e2X + gy * e2Y + gz * e2Z;
                    var a = RoundAsPython(r1 * a22 - r2 * a12, det);
                    var w = RoundAsPython(r2 * a11 - r1 * a12, det);
                    for (var da = -1; da <= 1; da++)
                    {
                        var candidateA = a + da;
                        if (candidateA < short.MinValue || candidateA > short.MaxValue)
                        {
                            continue;
                        }

                        var aa = (int)candidateA;
                        var shifted = Bits16To47((long)aa * basis.T);
                        for (var dw = -1; dw <= 1; dw++)
                        {
                            var candidateB = w + dw + shifted;
                            if (candidateB < short.MinValue || candidateB > short.MaxValue)
                            {
                                continue;
                            }

                            var pair = (aa, (int)candidateB);
                            if (Reproduces(Gradient(basis, pair.Item1, pair.Item2), wanted, narrow) &&
                                !found.Contains(pair))
                            {
                                found.Add(pair);
                            }
                        }
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    ///     Python's <c>round(numerator / denominator)</c> on two integers, exactly: the correctly rounded double of the
    ///     exact quotient (CPython's integer true division), then rounded to the nearest integer, ties to even.
    /// </summary>
    /// <exception cref="DivideByZeroException">The denominator is 0.</exception>
    public static BigInteger RoundAsPython(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }

        if (numerator.IsZero)
        {
            return BigInteger.Zero;
        }

        var negative = numerator.Sign != denominator.Sign;
        var n = BigInteger.Abs(numerator);
        var d = BigInteger.Abs(denominator);

        // q has 55 or 56 bits: n / d lies in [2^(a - b - 1), 2^(a - b + 1)) for bit lengths a and b.
        var shift = 55 - (int)(n.GetBitLength() - d.GetBitLength());
        BigInteger q;
        BigInteger remainder;
        if (shift >= 0)
        {
            q = BigInteger.DivRem(n << shift, d, out remainder);
        }
        else
        {
            q = BigInteger.DivRem(n, d << -shift, out remainder);
        }

        var drop = (int)q.GetBitLength() - 53;
        var significand = q >> drop;
        var rest = q - (significand << drop);
        var half = BigInteger.One << (drop - 1);
        if (rest > half || (rest == half && (!remainder.IsZero || !significand.IsEven)))
        {
            significand += 1;
        }

        // The double is significand x 2^exponent; round it half to even.
        var exponent = drop - shift;
        BigInteger result;
        if (exponent >= 0)
        {
            result = significand << exponent;
        }
        else
        {
            var scale = -exponent;
            var whole = significand >> scale;
            var fraction = significand - (whole << scale);
            var halfUnit = BigInteger.One << (scale - 1);
            if (fraction > halfUnit || (fraction == halfUnit && !whole.IsEven))
            {
                whole += 1;
            }

            result = whole;
        }

        return negative ? -result : result;
    }

    private static Redguard3DcUvWords Solve(Redguard3DcFile file, CancellationToken cancellationToken)
    {
        var mesh = file.StoredMesh;
        var frameCount = file.FrameCount;
        var narrow = !file.WideFrames;
        var poses = new IReadOnlyList<XnGineMeshPoint>[frameCount];
        var stored = new int[frameCount][];
        for (var f = 0; f < frameCount; f++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            poses[f] = file.Pose(f);
            stored[f] = file.StoredPlaneDataValues(f);
        }

        var planes = new Redguard3DcPlaneUv?[mesh.Planes.Count];
        var stages = new int[5];
        var validByFrame = new int[frameCount];
        var reproducedByFrame = new int[frameCount];
        long valid = 0, reproduced = 0, bails = 0;
        var budget = new SearchBudget(MaximumWidenedEstimates);
        for (var k = 0; k < planes.Length; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var plane = mesh.Planes[k];
            if (plane.TextureBits < TexturedWord || plane.Points.Count < 3)
            {
                continue;
            }

            var bases = new Redguard3DcBasis?[frameCount];
            var frames = new List<int>(frameCount);
            for (var f = 0; f < frameCount; f++)
            {
                if ((f & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var pose = poses[f];
                bases[f] = Basis(pose[plane.Points[0].PointIndex], pose[plane.Points[1].PointIndex],
                    pose[plane.Points[2].PointIndex]);
                if (bases[f] is not null)
                {
                    frames.Add(f);
                }
            }

            bails += frameCount - frames.Count;
            var (u1, u2, uStage) = SolveComponent(bases, frames, stored, k, 0, narrow, budget, cancellationToken);
            var (v1, v2, vStage) = SolveComponent(bases, frames, stored, k, 1, narrow, budget, cancellationToken);
            stages[(int)uStage]++;
            stages[(int)vStage]++;
            var hits = 0;
            foreach (var f in frames)
            {
                var basis = bases[f]!.Value;
                validByFrame[f]++;
                if (Reproduces(Gradient(basis, u1, u2), stored[f].AsSpan(6 * k, 3), narrow) &&
                    Reproduces(Gradient(basis, v1, v2), stored[f].AsSpan(6 * k + 3, 3), narrow))
                {
                    hits++;
                    reproducedByFrame[f]++;
                }
            }

            valid += frames.Count;
            reproduced += hits;
            var (u0, v0) = Redguard3DcFile.DecodeCornerZero(plane.Points[0].U, plane.Points[0].V);
            planes[k] = new Redguard3DcPlaneUv(k, u0, v0, u1, u2, v1, v2, uStage, vStage, frames.Count, hits);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new Redguard3DcUvWords(planes, stages, valid, reproduced, bails, budget.Reached, validByFrame,
            reproducedByFrame);
    }

    /// <summary>One component's stages 1 to 4 (see the type remarks).</summary>
    private static (int A, int B, Redguard3DcUvStage Stage) SolveComponent(Redguard3DcBasis?[] bases,
        List<int> frames, int[][] stored, int plane, int component, bool narrow, SearchBudget budget,
        CancellationToken cancellationToken)
    {
        var offset = 6 * plane + 3 * component;
        (int Score, (int A, int B) Pair)? best = null;
        var seen = new HashSet<(int A, int B)>();

        int Score((int A, int B) pair)
        {
            var score = 0;
            var checkedFrames = 0;
            foreach (var f in frames)
            {
                if ((checkedFrames++ & 63) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (Reproduces(Gradient(bases[f]!.Value, pair.A, pair.B), stored[f].AsSpan(offset, 3), narrow))
                {
                    score++;
                }
            }

            return score;
        }

        var step = Math.Max(1, frames.Count / SampledSeeds);
        for (var i = 0; i < frames.Count && i / step < SampledSeeds; i += step)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var seed = frames[i];
            foreach (var pair in Candidates(bases[seed]!.Value, stored[seed].AsSpan(offset, 3), narrow, SampledWindow,
                         cancellationToken))
            {
                if (!seen.Add(pair))
                {
                    continue;
                }

                var score = Score(pair);
                if (best is null || score > best.Value.Score)
                {
                    best = (score, pair);
                }
            }
        }

        if (best is { } sampled && sampled.Score == frames.Count && frames.Count > 0)
        {
            return (sampled.Pair.A, sampled.Pair.B, Redguard3DcUvStage.Sampled);
        }

        const long widenedEstimates = (2 * WidenedWindow + 1) * (2 * WidenedWindow + 1) * (2 * WidenedWindow + 1);
        foreach (var seed in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!budget.TryTake(widenedEstimates))
            {
                break;
            }

            foreach (var pair in Candidates(bases[seed]!.Value, stored[seed].AsSpan(offset, 3), narrow, WidenedWindow,
                         cancellationToken))
            {
                if (!seen.Add(pair))
                {
                    continue;
                }

                var score = Score(pair);
                if (best is null || score > best.Value.Score)
                {
                    best = (score, pair);
                }

                if (score == frames.Count)
                {
                    break;
                }
            }

            if (best is { } widened && widened.Score == frames.Count)
            {
                return (widened.Pair.A, widened.Pair.B, Redguard3DcUvStage.Widened);
            }
        }

        return best is { } partial
            ? (partial.Pair.A, partial.Pair.B, Redguard3DcUvStage.Partial)
            : (0, 0, Redguard3DcUvStage.Unrecovered);
    }

    /// <summary>Bits 8..39 of a 64-bit value: the builder's <c>shld edx, eax, 0x18</c>.</summary>
    private static int Bits8To39(long value)
    {
        return unchecked((int)(value >> 8));
    }

    /// <summary>Bits 16..47 of a 64-bit value.</summary>
    private static int Bits16To47(long value)
    {
        return unchecked((int)(value >> 16));
    }

    /// <summary>The builder's signed 64-by-32 division, truncating toward zero; false where it bails (zero or overflow).</summary>
    private static bool Divide(long dividend, int divisor, out int quotient)
    {
        quotient = 0;
        if (divisor == 0 || (dividend == long.MinValue && divisor == -1))
        {
            return false;
        }

        var result = dividend / divisor;
        if (result is > int.MaxValue or < int.MinValue)
        {
            return false;
        }

        quotient = (int)result;
        return true;
    }

    /// <summary>The per-file stage-2 estimate budget.</summary>
    private sealed class SearchBudget(long maximum)
    {
        private long _remaining = maximum;

        /// <summary>Whether a call was refused.</summary>
        public bool Reached { get; private set; }

        /// <summary>Takes <paramref name="estimates" /> from the budget, or refuses (and records it) when too few remain.</summary>
        public bool TryTake(long estimates)
        {
            if (_remaining < estimates)
            {
                Reached = true;
                return false;
            }

            _remaining -= estimates;
            return true;
        }
    }
}

/// <summary>The builder 0x348363's basis on one frame (C3b): e1n, e2n and t.</summary>
/// <param name="E1X">e1n's x.</param>
/// <param name="E1Y">e1n's y.</param>
/// <param name="E1Z">e1n's z.</param>
/// <param name="E2X">e2n's x.</param>
/// <param name="E2Y">e2n's y.</param>
/// <param name="E2Z">e2n's z.</param>
/// <param name="T">t.</param>
internal readonly record struct Redguard3DcBasis(int E1X, int E1Y, int E1Z, int E2X, int E2Y, int E2Z, int T);

/// <summary>Which stage of the search settled a component (R5).</summary>
internal enum Redguard3DcUvStage
{
    /// <summary>Stage 1: a candidate from the six sampled seeds at window 1 reproduces every frame with a basis.</summary>
    Sampled = 1,

    /// <summary>Stage 2: a candidate from every frame at window 8 reproduces every frame with a basis.</summary>
    Widened = 2,

    /// <summary>Stage 3: no candidate reproduces every frame; the best one is kept.</summary>
    Partial = 3,

    /// <summary>Stage 4: no candidate at all; the words are (0, 0).</summary>
    Unrecovered = 4
}

/// <summary>One textured plane's recovered UVs (R4, R5).</summary>
/// <param name="Plane">The plane's ordinal.</param>
/// <param name="U0">Corner 0's u, decoded from its slot (&gt;&gt; 4).</param>
/// <param name="V0">Corner 0's v.</param>
/// <param name="U1">The u component's corner-1 word.</param>
/// <param name="U2">The u component's corner-2 word.</param>
/// <param name="V1">The v component's corner-1 word.</param>
/// <param name="V2">The v component's corner-2 word.</param>
/// <param name="UStage">The stage that settled u.</param>
/// <param name="VStage">The stage that settled v.</param>
/// <param name="ValidFrames">Frames whose builder basis exists.</param>
/// <param name="ReproducedFrames">Of those, the frames whose two components the words reproduce.</param>
internal sealed record Redguard3DcPlaneUv(
    int Plane,
    int U0,
    int V0,
    int U1,
    int U2,
    int V1,
    int V2,
    Redguard3DcUvStage UStage,
    Redguard3DcUvStage VStage,
    int ValidFrames,
    int ReproducedFrames);
