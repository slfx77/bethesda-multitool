using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     Cuts a map's quads into slices at most <see cref="SliceUnits" /> long along every horizontal direction, for the
///     game's depth scale (Core/Worlds/Travels/TravelsGameLens): that scale moves vertices, and the GPU spreads a
///     picture between them by the real lens's rule (1 / depth), so a quad a cell deep shows its picture bent at the
///     cell's joins. A slice a sixth of a cell deep shrinks that error by about 36 (it grows with the square of the
///     length; at full strength the pixel stage places the picture exactly and the slices serve the blends between).
///     Every cell edge is cut at the same sixths, so neighbors share their vertices.
/// </summary>
/// <remarks>
///     Positions and texture coordinates are cut bilinearly over the quad's corners A, B, C, D (A to B and D to C one
///     way, A to D and B to C the other); each slice keeps its quad's kind, cell, side and normal, and the corner order,
///     so every slice fronts its cell as the quad did. A vertical edge (a wall's height) is never cut. Used only while
///     the game lens is on: the model drawn with a real lens is unchanged.
///     <para>
///         A cut point is a + (b - a) x s, which keeps a coordinate the corners share EXACT: a wall's slices stay in its
///         plane. The blended form (1 - s) x a + s x b (Vector3.Lerp) does not: at s = 2/6 it moved a wall at Z 4,032
///         to 4,031.9998, the slice turned a hair across the view, and the lens's pixel stage, which maps its side art
///         onto any face whose depth changes across the screen, drew that art on Stormhold's end walls as thin black
///         lines.
///     </para>
/// </remarks>
internal static class TravelsSceneSlices
{
    /// <summary>The longest horizontal extent of a slice: a sixth of a cell, 24 units.</summary>
    public const float SliceUnits = TravelsSceneUnits.CellUnits / 6f;

    /// <summary>The most slices along one edge: a cell edge needs six; a longer edge is refused.</summary>
    public const int MaximumSlicesAnEdge = 64;

    /// <summary>Every kind of a map's quads, sliced.</summary>
    /// <param name="faces">The faces.</param>
    /// <returns>The sliced faces, in the same order, each quad's slices in place of it.</returns>
    /// <exception cref="ArgumentNullException">The faces are null.</exception>
    /// <exception cref="ArgumentException">An edge needs more than <see cref="MaximumSlicesAnEdge" /> slices.</exception>
    public static TravelsSceneFaces Slice(TravelsSceneFaces faces)
    {
        ArgumentNullException.ThrowIfNull(faces);
        return new TravelsSceneFaces(Slice(faces.Walls), Slice(faces.Closings), Slice(faces.Gates),
            Slice(faces.Floors), Slice(faces.Ceilings));
    }

    /// <summary>One list of quads, sliced.</summary>
    /// <param name="quads">The quads.</param>
    /// <returns>The slices.</returns>
    public static List<TravelsSceneQuad> Slice(IReadOnlyList<TravelsSceneQuad> quads)
    {
        ArgumentNullException.ThrowIfNull(quads);
        var slices = new List<TravelsSceneQuad>(quads.Count * 4);
        foreach (var quad in quads)
        {
            var across = Count(quad.A, quad.B);
            var down = Count(quad.A, quad.D);
            for (var i = 0; i < across; i++)
            {
                var s0 = (float)i / across;
                var s1 = (float)(i + 1) / across;
                for (var j = 0; j < down; j++)
                {
                    var t0 = (float)j / down;
                    var t1 = (float)(j + 1) / down;
                    slices.Add(quad with
                    {
                        A = At(quad.A, quad.B, quad.C, quad.D, s0, t0),
                        B = At(quad.A, quad.B, quad.C, quad.D, s1, t0),
                        C = At(quad.A, quad.B, quad.C, quad.D, s1, t1),
                        D = At(quad.A, quad.B, quad.C, quad.D, s0, t1),
                        UvA = At(quad.UvA, quad.UvB, quad.UvC, quad.UvD, s0, t0),
                        UvB = At(quad.UvA, quad.UvB, quad.UvC, quad.UvD, s1, t0),
                        UvC = At(quad.UvA, quad.UvB, quad.UvC, quad.UvD, s1, t1),
                        UvD = At(quad.UvA, quad.UvB, quad.UvC, quad.UvD, s0, t1)
                    });
                }
            }
        }

        return slices;
    }

    /// <summary>How many slices an edge takes: its horizontal extent over <see cref="SliceUnits" />, at least one.</summary>
    private static int Count(Vector3 from, Vector3 to)
    {
        var horizontal = MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Z - from.Z));
        var count = Math.Max(1, (int)MathF.Ceiling(horizontal / SliceUnits - 1e-4f));
        if (count > MaximumSlicesAnEdge)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A quad edge of {horizontal} units needs more than {MaximumSlicesAnEdge} slices."), nameof(to));
        }

        return count;
    }

    private static Vector3 At(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float s, float t)
    {
        var near = Cut(a, b, s);
        var far = Cut(d, c, s);
        return new Vector3(Cut(near.X, far.X, t), Cut(near.Y, far.Y, t), Cut(near.Z, far.Z, t));
    }

    private static Vector3 Cut(Vector3 from, Vector3 to, float s)
    {
        return new Vector3(Cut(from.X, to.X, s), Cut(from.Y, to.Y, s), Cut(from.Z, to.Z, s));
    }

    private static Vector2 At(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float s, float t)
    {
        var near = new Vector2(Cut(a.X, b.X, s), Cut(a.Y, b.Y, s));
        var far = new Vector2(Cut(d.X, c.X, s), Cut(d.Y, c.Y, s));
        return new Vector2(Cut(near.X, far.X, t), Cut(near.Y, far.Y, t));
    }

    /// <summary>
    ///     The point a fraction <paramref name="s" /> of the way from one value to another: exactly
    ///     <paramref name="from" /> at 0 and wherever the two are equal, exactly <paramref name="to" /> at 1.
    /// </summary>
    private static float Cut(float from, float to, float s)
    {
        return s >= 1f ? to : from + (to - from) * s;
    }
}
