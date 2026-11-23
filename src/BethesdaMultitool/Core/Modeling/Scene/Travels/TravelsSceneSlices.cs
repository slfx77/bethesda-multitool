using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     Cuts a map's quads into slices at most <see cref="SliceUnits" /> long along every horizontal direction, for the
///     game's depth scale (Core/Worlds/Travels/TravelsGameLens): that scale moves vertices, and the GPU spreads a
///     picture between them by the real lens's rule (1 / depth), so a quad a cell deep shows its picture bent at the
///     cell's joins. A slice a sixth of a cell deep shrinks that error by about 36 (it grows with the square of the
///     length; at full strength the pixel stage places the picture exactly and the slices serve the blends between); the cuts fall on the world's grid, so neighbors share their vertices.
/// </summary>
/// <remarks>
///     Positions and texture coordinates are cut bilinearly over the quad's corners A, B, C, D (A to B and D to C one
///     way, A to D and B to C the other); each slice keeps its quad's kind, cell, side and normal, and the corner order,
///     so every slice fronts its cell as the quad did. A vertical edge (a wall's height) is never cut. Used only while
///     the game lens is on: the model drawn with a real lens is unchanged.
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
        return Vector3.Lerp(Vector3.Lerp(a, b, s), Vector3.Lerp(d, c, s), t);
    }

    private static Vector2 At(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float s, float t)
    {
        return Vector2.Lerp(Vector2.Lerp(a, b, s), Vector2.Lerp(d, c, s), t);
    }
}
