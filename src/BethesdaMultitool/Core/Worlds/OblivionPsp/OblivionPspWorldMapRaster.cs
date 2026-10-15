using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A zone's top-down picture and the map rectangle it covers.</summary>
/// <param name="Image">The picture, RGBA, row 0 at the map's top (document -Z side).</param>
/// <param name="Bounds">The map rectangle the picture covers: the world's bounds seen from above, to whole pixels.</param>
/// <param name="PixelsPerUnit">Pixels per world unit along both axes.</param>
/// <param name="CoveredPixels">The pixels a surface covers (the rest stay transparent).</param>
internal sealed record OblivionPspWorldPicture(
    DecodedImage Image,
    MapRectangle Bounds,
    double PixelsPerUnit,
    long CoveredPixels);

/// <summary>
///     Draws a zone's render world from above for its 2D map: every upward-facing triangle, the highest surface winning,
///     textured and colored with the world's stored colors.
/// </summary>
/// <remarks>
///     <para>
///         <b>Projection.</b> Orthographic along -Y onto the map plane of <see cref="OblivionPspWorldFrame" />: pixel column
///         x covers map x (document X) and pixel row y covers map y (document Z), so the picture is the right-handed view
///         from above, +X right and +Z down (compass north not established). The picture covers the world's header bounds
///         at <see cref="PixelsPerUnit" /> pixels a unit, chosen so its longer side is at most <see cref="MaximumSide" />
///         pixels and never above <see cref="MaximumPixelsPerUnit" />.
///     </para>
///     <para>
///         <b>Surfaces.</b> A triangle is drawn when its front, <c>(b - a) x (c - a)</c> (counter-clockwise fronts, census
///         section 6), points up; at each pixel center the highest such surface wins, so roofs hide the streets below them,
///         as in the census renders. Its color: the material's texture sampled at the interpolated texture coordinate
///         (nearest texel, wrapped, v = 0 the top row), white without one; times the material color when the world
///         modulates by it (flag 0x40); times the interpolated prelit color when the world is prelit. A texel whose alpha is
///         below half is transparent. A world without prelight is shaded by slope instead (a DIAGNOSTIC 0.35 + 0.65 x the
///         face's up component, so greybox walls and ramps read), which the layer label says. ⚠ These are the STORED
///         colors, not the game's: the GE lighting (<see cref="OblivionPspWorldShading" />: the zone's lights, the material
///         color on every unlit draw) and its alpha modes are baked into the 3D scene's model only.
///     </para>
/// </remarks>
internal static class OblivionPspWorldMapRaster
{
    /// <summary>The longest side of a picture, in pixels.</summary>
    public const int MaximumSide = 2048;

    /// <summary>The most pixels a world unit gets (a 17-unit hub gets 64, 1,128 pixels across).</summary>
    public const double MaximumPixelsPerUnit = 64;

    /// <summary>The smallest up component of a drawn face's unit normal.</summary>
    public const float MinimumUp = 1e-4f;

    /// <summary>How far outside an edge a pixel center may fall and still be drawn, so shared edges leave no crack.</summary>
    public const double EdgeTolerance = 1e-7;

    /// <summary>Draws a zone's picture (see the type remarks).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="cancellationToken">Observed per sector.</param>
    /// <returns>The picture.</returns>
    public static OblivionPspWorldPicture Render(OblivionPspWorldGeometry geometry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var world = geometry.World;
        var bounds = OblivionPspWorldFrame.Footprint(world.Inf, world.Sup);
        var scale = PixelsPerUnit(bounds);
        var width = Pixels(bounds.Width, scale);
        var height = Pixels(bounds.Height, scale);
        var rgba = new byte[width * height * 4];
        var depth = new float[width * height];
        Array.Fill(depth, float.NegativeInfinity);
        var canvas = new Canvas(rgba, depth, width, height, bounds, scale);
        var modulate = (world.Flags & RwWorldFlags.ModulateMaterialColor) != 0;
        foreach (var sector in world.Sectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var triangle in sector.Triangles)
            {
                var material = world.Materials[triangle.Material];
                var tint = modulate
                    ? new Vector4(material.Red, material.Green, material.Blue, 255) / 255f
                    : Vector4.One;
                canvas.Draw(sector, triangle, geometry.Materials[triangle.Material].Texture, tint);
            }
        }

        // The picture covers whole pixels, so its rectangle reaches the last pixel's far edge.
        var covered = new MapRectangle(bounds.X, bounds.Y, width / scale, height / scale);
        return new OblivionPspWorldPicture(new DecodedImage(width, height, rgba), covered, scale, canvas.Covered);
    }

    /// <summary>The pixels a unit gets for a footprint (see the type remarks).</summary>
    /// <param name="bounds">The footprint.</param>
    /// <returns>The scale.</returns>
    public static double PixelsPerUnit(MapRectangle bounds)
    {
        return Math.Min(MaximumPixelsPerUnit, MaximumSide / Math.Max(bounds.Width, bounds.Height));
    }

    /// <summary>The pixels a side takes: its length in pixels rounded up, after rounding away float noise.</summary>
    /// <param name="length">The side in units.</param>
    /// <param name="scale">Pixels per unit.</param>
    /// <returns>At least one pixel.</returns>
    public static int Pixels(double length, double scale)
    {
        return Math.Max(1, (int)Math.Ceiling(Math.Round(length * scale, 6)));
    }

    /// <summary>The raster being drawn: color, the height of the surface that colored each pixel, and the frame.</summary>
    private sealed class Canvas(byte[] rgba, float[] depth, int width, int height, MapRectangle bounds, double scale)
    {
        public long Covered { get; private set; }

        public void Draw(RwWorldSector sector, RwWorldTriangle triangle, OblivionPspDecodedTexture? texture,
            Vector4 tint)
        {
            var a = sector.Positions[triangle.A];
            var b = sector.Positions[triangle.B];
            var c = sector.Positions[triangle.C];
            var normal = Vector3.Cross(b - a, c - a);
            var length = normal.Length();
            if (!float.IsFinite(length) || length <= 0 || normal.Y < MinimumUp * length)
            {
                return;
            }

            // Pixel space: x = (X - left) * scale, y = (Z - top) * scale.
            var pa = Pixel(a);
            var pb = Pixel(b);
            var pc = Pixel(c);
            var area = Edge(pa, pb, pc);
            if (Math.Abs(area) < 1e-12)
            {
                return;
            }

            var minX = Math.Max(0, (int)Math.Floor(Math.Min(pa.X, Math.Min(pb.X, pc.X))));
            var maxX = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(pa.X, Math.Max(pb.X, pc.X))));
            var minY = Math.Max(0, (int)Math.Floor(Math.Min(pa.Y, Math.Min(pb.Y, pc.Y))));
            var maxY = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(pa.Y, Math.Max(pb.Y, pc.Y))));
            var slope = sector.Prelit is null ? 0.35f + 0.65f * (normal.Y / length) : 1f;
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var wa = Edge(pb, pc, p) / area;
                    var wb = Edge(pc, pa, p) / area;
                    var wc = 1 - wa - wb;
                    if (wa < -EdgeTolerance || wb < -EdgeTolerance || wc < -EdgeTolerance)
                    {
                        continue;
                    }

                    var index = y * width + x;
                    var surface = (float)(wa * a.Y + wb * b.Y + wc * c.Y);
                    if (surface <= depth[index])
                    {
                        continue;
                    }

                    var color = Shade(sector, triangle, texture, tint, (float)wa, (float)wb, (float)wc);
                    if (color.W < 0.5f)
                    {
                        continue;
                    }

                    depth[index] = surface;
                    var target = index * 4;
                    if (rgba[target + 3] == 0)
                    {
                        Covered++;
                    }

                    rgba[target] = Byte(color.X * slope);
                    rgba[target + 1] = Byte(color.Y * slope);
                    rgba[target + 2] = Byte(color.Z * slope);
                    rgba[target + 3] = 255;
                }
            }
        }

        private static Vector4 Shade(RwWorldSector sector, RwWorldTriangle triangle, OblivionPspDecodedTexture? texture,
            Vector4 tint, float wa, float wb, float wc)
        {
            var color = tint;
            if (texture is not null && sector.TexCoords.Count > 0)
            {
                var uvs = sector.TexCoords[0];
                var uv = uvs[triangle.A] * wa + uvs[triangle.B] * wb + uvs[triangle.C] * wc;
                color *= Texel(texture, uv);
            }

            if (sector.Prelit is { } prelit)
            {
                color *= (Prelit(prelit, triangle.A) * wa + Prelit(prelit, triangle.B) * wb +
                          Prelit(prelit, triangle.C) * wc) with { W = 1 };
            }

            return color;
        }

        private static Vector4 Texel(OblivionPspDecodedTexture texture, Vector2 uv)
        {
            var u = uv.X - MathF.Floor(uv.X);
            var v = uv.Y - MathF.Floor(uv.Y);
            if (!float.IsFinite(u) || !float.IsFinite(v))
            {
                return Vector4.One;
            }

            var x = Math.Clamp((int)(u * texture.Width), 0, texture.Width - 1);
            var y = Math.Clamp((int)(v * texture.Height), 0, texture.Height - 1);
            var offset = (y * texture.Width + x) * 4;
            return new Vector4(texture.Rgba[offset], texture.Rgba[offset + 1], texture.Rgba[offset + 2],
                texture.Rgba[offset + 3]) / 255f;
        }

        private static Vector4 Prelit(byte[] prelit, int vertex)
        {
            var offset = vertex * 4;
            return new Vector4(prelit[offset], prelit[offset + 1], prelit[offset + 2], prelit[offset + 3]) / 255f;
        }

        private Vector2 Pixel(Vector3 point)
        {
            return new Vector2((float)((point.X - bounds.X) * scale), (float)((point.Z - bounds.Y) * scale));
        }

        private static double Edge(Vector2 from, Vector2 to, Vector2 point)
        {
            return ((double)to.X - from.X) * ((double)point.Y - from.Y) - ((double)to.Y - from.Y) * ((double)point.X - from.X);
        }

        private static byte Byte(float value)
        {
            return (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
        }
    }
}
