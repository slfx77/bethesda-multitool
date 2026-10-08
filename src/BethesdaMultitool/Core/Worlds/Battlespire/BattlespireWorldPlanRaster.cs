using System.Numerics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>A level's floor plan: the raster, the heights its greys span and its resolution.</summary>
/// <param name="Raster">The raster, placed over the map rectangle the level's geometry covers.</param>
/// <param name="LowestHeight">The lowest drawn surface, in world units (the darkest grey).</param>
/// <param name="HighestHeight">The highest drawn surface, in world units (the lightest grey).</param>
/// <param name="UnitsPerPixel">World units per pixel edge.</param>
/// <param name="Triangles">The up-facing triangles drawn.</param>
internal sealed record BattlespireWorldPlan(
    MapRaster Raster,
    double LowestHeight,
    double HighestHeight,
    double UnitsPerPixel,
    int Triangles);

/// <summary>
///     Draws a Battlespire level's floor plan from the geometry its 3D view shows: the <c>ModelDocument</c> the scene reader
///     composes (<c>bmt.battlespire.bs6</c>, read for inspection, which decodes no pixel and builds the same geometry), seen
///     from above in the map's frame (<see cref="BattlespireWorldFrame" />). Battlespire stores no 2D plan; this raster is
///     diagnostic, not the game's art.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is drawn.</b> Every triangle of every render primitive under the composed document's default scene, at
///         its node's world transform, except the billboard nodes (the drawn flats' sprite quads), that faces up: its
///         geometric normal (b - a) x (c - a) in the document frame points up (+Y) within 60 degrees of vertical. The reader
///         keeps every face's stored corner order, counter-clockwise about its authored outward normal under the proper
///         half turn Q (RE-27, cut 1c), so a floor seen from the room faces up and a ceiling faces down (measured on retail,
///         2026-10-08: under each level's start marker the first surface faces up on 44 of 44 levels and the first surface
///         over it faces down on 38 of 38): the plan shows floors, stairs, ledges and the tops of furniture, not the
///         ceilings above them. Where surfaces overlap, the highest wins.
///     </para>
///     <para>
///         <b>Raster.</b> Pixels are square, <see cref="MinimumUnitsPerPixel" /> world unit or more, at most
///         <see cref="MaximumPixels" /> on the longer side (16 MiB of RGBA at most), over the map rectangle of every drawn
///         and undrawn vertex. A pixel is covered when its center lies inside a triangle (edges included); a triangle that
///         covers no pixel center marks the pixel under its centroid, so thin ledges stay visible. Covered pixels are grey,
///         darkest at the lowest surface and lightest at the highest (one mid grey when all are level); uncovered pixels are
///         transparent. Pixel row 0 is the rectangle's top (its smallest map y), as every map raster is placed.
///     </para>
/// </remarks>
internal static class BattlespireWorldPlanRaster
{
    /// <summary>The longest raster side in pixels.</summary>
    public const int MaximumPixels = 2048;

    /// <summary>The finest resolution: one world unit per pixel.</summary>
    public const double MinimumUnitsPerPixel = 1;

    /// <summary>The smallest cosine between an up-facing triangle's normal and up: 60 degrees of slope at most.</summary>
    public const double UpFacingCosine = 0.5;

    /// <summary>The grey of the lowest surface.</summary>
    public const int LowestGrey = 48;

    /// <summary>The grey of the highest surface.</summary>
    public const int HighestGrey = 240;

    /// <summary>Draws the plan of a composed level (see the type remarks).</summary>
    /// <param name="document">The scene reader's composed level.</param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>The plan, or null when the document holds no up-facing surface.</returns>
    public static BattlespireWorldPlan? Build(ModelDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var draws = Draws(document);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (var (world, primitive) in draws)
        {
            foreach (var vertex in primitive.Vertices)
            {
                var point = Vector3.Transform(vertex.Position, world);
                var map = BattlespireWorldFrame.FromDocument(point.X, point.Z);
                minX = Math.Min(minX, map.X);
                minY = Math.Min(minY, map.Y);
                maxX = Math.Max(maxX, map.X);
                maxY = Math.Max(maxY, map.Y);
            }
        }

        if (!double.IsFinite(minX) || !double.IsFinite(maxX) || !double.IsFinite(minY) || !double.IsFinite(maxY))
        {
            return null;
        }

        var unitsPerPixel = Math.Max(MinimumUnitsPerPixel, Math.Max(maxX - minX, maxY - minY) / MaximumPixels);
        var columns = Math.Clamp((int)Math.Ceiling((maxX - minX) / unitsPerPixel), 1, MaximumPixels);
        var rows = Math.Clamp((int)Math.Ceiling((maxY - minY) / unitsPerPixel), 1, MaximumPixels);
        var heights = new double[columns * rows];
        Array.Fill(heights, double.NegativeInfinity);
        var canvas = new Canvas(heights, columns, rows, minX, minY, unitsPerPixel);
        var triangles = 0;
        foreach (var (world, primitive) in draws)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var points = new Vector3[primitive.Vertices.Count];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = Vector3.Transform(primitive.Vertices[i].Position, world);
            }

            var indices = primitive.Indices;
            for (var i = 0; i + 2 < indices.Count; i += 3)
            {
                if ((uint)indices[i] >= (uint)points.Length || (uint)indices[i + 1] >= (uint)points.Length ||
                    (uint)indices[i + 2] >= (uint)points.Length)
                {
                    continue;
                }

                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                if (FacesUp(a, b, c))
                {
                    canvas.Fill(a, b, c);
                    triangles++;
                }
            }
        }

        if (triangles == 0)
        {
            return null;
        }

        var (lowest, highest) = Range(heights);
        if (!double.IsFinite(lowest) || !double.IsFinite(highest))
        {
            return null;
        }

        var pixels = new byte[columns * rows * 4];
        for (var p = 0; p < heights.Length; p++)
        {
            if (double.IsNegativeInfinity(heights[p]))
            {
                continue;
            }

            var t = highest > lowest ? (heights[p] - lowest) / (highest - lowest) : 0.5;
            var grey = (byte)Math.Round(LowestGrey + t * (HighestGrey - LowestGrey));
            pixels[p * 4] = grey;
            pixels[p * 4 + 1] = grey;
            pixels[p * 4 + 2] = grey;
            pixels[p * 4 + 3] = 255;
        }

        var bounds = new MapRectangle(minX, minY, columns * unitsPerPixel, rows * unitsPerPixel);
        return new BattlespireWorldPlan(new MapRaster(new DecodedImage(columns, rows, pixels), bounds), lowest, highest,
            unitsPerPixel, triangles);
    }

    /// <summary>
    ///     Whether a document-frame triangle faces up within 60 degrees of vertical: its normal (b - a) x (c - a) has a
    ///     positive Y at least <see cref="UpFacingCosine" /> of its length.
    /// </summary>
    /// <param name="a">The first corner.</param>
    /// <param name="b">The second corner.</param>
    /// <param name="c">The third corner.</param>
    /// <returns>True for an up-facing triangle.</returns>
    public static bool FacesUp(Vector3 a, Vector3 b, Vector3 c)
    {
        double ux = b.X - (double)a.X, uy = b.Y - (double)a.Y, uz = b.Z - (double)a.Z;
        double vx = c.X - (double)a.X, vy = c.Y - (double)a.Y, vz = c.Z - (double)a.Z;
        var nx = uy * vz - uz * vy;
        var ny = uz * vx - ux * vz;
        var nz = ux * vy - uy * vx;
        var lengthSquared = nx * nx + ny * ny + nz * nz;
        return ny > 0 && ny * ny >= UpFacingCosine * UpFacingCosine * lengthSquared;
    }

    /// <summary>
    ///     Every render primitive under the default scene (or, without one, under every node no node lists as a child), with
    ///     its node's world transform, skipping billboard nodes' meshes and hidden nodes' meshes; each node is visited once.
    /// </summary>
    private static List<(Matrix4x4 World, ScenePrimitive Primitive)> Draws(ModelDocument document)
    {
        var draws = new List<(Matrix4x4 World, ScenePrimitive Primitive)>();
        var visited = new bool[document.Nodes.Count];
        var stack = new Stack<(int Node, Matrix4x4 Parent)>();
        foreach (var root in Roots(document).Reverse())
        {
            stack.Push((root, Matrix4x4.Identity));
        }

        while (stack.Count > 0)
        {
            var (index, parent) = stack.Pop();
            if (index < 0 || index >= visited.Length || visited[index])
            {
                continue;
            }

            visited[index] = true;
            var node = document.Nodes[index];
            var world = node.LocalTransform * parent;
            if (node.Billboard is null && node.Visible && node.MeshIndex is { } mesh && mesh >= 0 &&
                mesh < document.Meshes.Count)
            {
                foreach (var primitive in document.Meshes[mesh].Primitives)
                {
                    if (primitive.Purpose == ScenePrimitivePurpose.Render)
                    {
                        draws.Add((world, primitive));
                    }
                }
            }

            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                stack.Push((node.Children[i], world));
            }
        }

        return draws;
    }

    private static IReadOnlyList<int> Roots(ModelDocument document)
    {
        if (document.DefaultSceneIndex >= 0 && document.DefaultSceneIndex < document.Scenes.Count)
        {
            return document.Scenes[document.DefaultSceneIndex].RootNodeIndices;
        }

        var children = new HashSet<int>(document.Nodes.SelectMany(static node => node.Children));
        return Enumerable.Range(0, document.Nodes.Count).Where(index => !children.Contains(index)).ToList();
    }

    private static (double Lowest, double Highest) Range(double[] heights)
    {
        double lowest = double.PositiveInfinity, highest = double.NegativeInfinity;
        foreach (var height in heights)
        {
            if (!double.IsNegativeInfinity(height))
            {
                lowest = Math.Min(lowest, height);
                highest = Math.Max(highest, height);
            }
        }

        return (lowest, highest);
    }

    /// <summary>The height buffer and the map-to-pixel mapping triangles are filled through.</summary>
    private sealed class Canvas(double[] heights, int columns, int rows, double minX, double minY, double unitsPerPixel)
    {
        /// <summary>Raises every covered pixel to the triangle's height there (see the type remarks of the raster).</summary>
        public void Fill(Vector3 a, Vector3 b, Vector3 c)
        {
            var (ax, ay, ah) = Pixel(a);
            var (bx, by, bh) = Pixel(b);
            var (cx, cy, ch) = Pixel(c);
            var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (Math.Abs(area) < 1e-12)
            {
                return;
            }

            var x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))));
            var x1 = Math.Min(columns - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx))));
            var y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy))));
            var y1 = Math.Min(rows - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy))));
            var covered = false;
            for (var y = y0; y <= y1; y++)
            {
                var py = y + 0.5;
                for (var x = x0; x <= x1; x++)
                {
                    var px = x + 0.5;
                    var wa = ((cx - bx) * (py - by) - (cy - by) * (px - bx)) / area;
                    var wb = ((ax - cx) * (py - cy) - (ay - cy) * (px - cx)) / area;
                    var wc = ((bx - ax) * (py - ay) - (by - ay) * (px - ax)) / area;
                    if (wa < -1e-9 || wb < -1e-9 || wc < -1e-9)
                    {
                        continue;
                    }

                    Raise(x, y, wa * ah + wb * bh + wc * ch);
                    covered = true;
                }
            }

            if (!covered)
            {
                var gx = (int)Math.Floor((ax + bx + cx) / 3);
                var gy = (int)Math.Floor((ay + by + cy) / 3);
                if (gx >= 0 && gx < columns && gy >= 0 && gy < rows)
                {
                    Raise(gx, gy, (ah + bh + ch) / 3);
                }
            }
        }

        /// <summary>A document point's pixel coordinates and height in world units.</summary>
        private (double X, double Y, double Height) Pixel(Vector3 point)
        {
            var map = BattlespireWorldFrame.FromDocument(point.X, point.Z);
            return ((map.X - minX) / unitsPerPixel, (map.Y - minY) / unitsPerPixel,
                point.Y / BattlespireWorldFrame.NativeUnitsPerWorldUnit);
        }

        private void Raise(int x, int y, double height)
        {
            var index = y * columns + x;
            if (height > heights[index])
            {
                heights[index] = height;
            }
        }
    }
}
