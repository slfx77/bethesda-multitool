using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>What a floor plan reads besides the grid and its prototypes (<see cref="ShadowkeyZoneFloorPlan.Render" />).</summary>
/// <param name="Surfaces">The zone's <c>.sur</c> rows.</param>
/// <param name="StoredTextures">The <c>.ztx</c> textures' stored index bytes (bottom row first), in bank order.</param>
/// <param name="LightTable">The zone's <c>.zlu</c>.</param>
internal sealed record ShadowkeyFloorPlanInput(
    IReadOnlyList<ShadowkeySurface> Surfaces,
    IReadOnlyList<byte[]> StoredTextures,
    ShadowkeyLightTable LightTable)
{
    /// <summary>
    ///     The stored textures of an inflated <c>.ztx</c> payload, parsed by <see cref="ShadowkeyTextureBank.Parse" /> first
    ///     (so a payload that does not tile throws <see cref="InvalidDataException" />).
    /// </summary>
    public static IReadOnlyList<byte[]> StoredTexturesOf(byte[] inflatedZtx, string name)
    {
        ArgumentNullException.ThrowIfNull(inflatedZtx);
        var bank = ShadowkeyTextureBank.Parse(inflatedZtx, name);
        var textures = new byte[bank.Count][];
        for (var n = 0; n < textures.Length; n++)
        {
            textures[n] = inflatedZtx.AsSpan(ShadowkeyTextureBank.HeaderLength + n * ShadowkeyTextureBank.TextureLength,
                ShadowkeyTextureBank.TextureLength).ToArray();
        }

        return textures;
    }

    /// <summary>
    ///     Reads the three files of a zone (the raw <c>.sur</c>, the compressed <c>.ztx</c> and <c>.zlu</c>), or throws
    ///     <see cref="InvalidDataException" /> naming the first that does not read.
    /// </summary>
    public static ShadowkeyFloorPlanInput Read(IReadOnlyList<ShadowkeySurface> surfaces, byte[] ztx, string ztxName,
        byte[] zlu, string zluName)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        ArgumentNullException.ThrowIfNull(ztx);
        ArgumentNullException.ThrowIfNull(zlu);
        var textures = StoredTexturesOf(ShadowkeyCompressedFile.Inflate(ztx, ztxName), ztxName);
        var lightTable = ShadowkeyLightTable.Parse(ShadowkeyCompressedFile.Inflate(zlu, zluName), zluName);
        return new ShadowkeyFloorPlanInput(surfaces, textures, lightTable);
    }
}

/// <summary>
///     The 2D map of a Shadowkey zone in the game's colors: a lit FLOOR PLAN, every interior cell's floor (an open cell) or
///     ceiling top (a blocked cell) seen from above, textured by the rules the 3D terrain uses and lit per pixel
///     (<see cref="ShadowkeyTileQuads" />, <see cref="ShadowkeyZoneShading" />;
///     <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>).
/// </summary>
/// <remarks>
///     <para>
///         The game has no 2D map, so this is BMT's presentation, built from the game's own face, texture and light rules:
///         it is a floor plan, not the engine's view from above (which would draw open cells' ceiling tops). Picture:
///         <c>S</c> pixels a tile, grid row 0 at the top (as the other Level2D pictures; the world map flips it).
///     </para>
///     <para>
///         <b>Per pixel</b> (column px, row py): the point at the pixel center, x = (px + 0.5) 256 / S and row =
///         (py + 0.5) 256 / S. Its face is the first plan face in the rule's emission order one of whose two game triangles
///         (v0, v1, v2), (v0, v2, v3) contains the point, edges included, with the vertices nudged; a point no drawn plan face
///         covers is black (border cells, holes, undrawn surfaces). Its row is the triangle's barycentric blend of its three
///         vertex lights (the un-nudged corners' cell lights, clamped), <c>floor(L / 256) + k</c>, a per-pixel Gouraud model
///         at zero view distance (the game's own rows depend on the view: a scanline span at one row unless its end lights
///         differ by more than 8 rows). Its color is the mean, per channel rounded half up, of the texels whose centers lie
///         in the pixel's footprint (or the texel under the pixel center on an axis that covers none), each through that
///         <c>.zlu</c> row, nibble x 17. Texel coordinate along an axis: <c>t(w) = (sign (w + offset) 2^s - d) / 256</c>,
///         sign -1 under the axis's negate flag, <c>d = (sign offset 2^s) mod 128</c> the half-texel quantization the
///         rasterizers apply to every vertex (constant on a plan face, whose vertices sit on multiples of 128), with no
///         32-bit wrap (retail shifts are 1..7).
///     </para>
///     <para>
///         <b>Arithmetic</b> (design review M3): exact integers. Every coordinate is scaled by 2S, so pixel centers
///         ((2 px + 1) 256), pixel edges (512 px) and vertices (2S (256 i + dx)) are integers; the barycentric numerators
///         n0, n1, n2 of a triangle of determinant det give the row <c>floor((n0 La + n1 Lb + n2 Lc) / (256 det))</c>. A
///         float64 blend drops a row on 757 retail pixels at S = 8.
///     </para>
///     <para>
///         <b>Structure</b> (design review S5): faces in emission order; per triangle, the pixels of its bounding box (one
///         pixel wider on every side); a claimed-pixel mask (the first face wins); a cancellation check per face. The cost is
///         about one point test per box pixel plus the footprint texels of each claimed pixel (16 at S = 8 on a 32-texel
///         surface, 256 on a 128-texel one).
///     </para>
/// </remarks>
internal static class ShadowkeyZoneFloorPlan
{
    /// <summary>The rule's identity.</summary>
    public const string RuleId = "shadowkey.zone.floor-plan/1";

    /// <summary>Bytes of one stored <c>.ztx</c> texture.</summary>
    private const int TextureBytes = ShadowkeyTextureBank.TextureLength;

    /// <summary>
    ///     Renders the floor plan (see the type remarks) at <paramref name="pixelsPerTile" /> pixels a tile.
    /// </summary>
    /// <param name="map">The grid.</param>
    /// <param name="prototypes">Its prototypes.</param>
    /// <param name="surfaces">The zone's <c>.sur</c> rows.</param>
    /// <param name="storedTextures">The <c>.ztx</c> textures' stored index bytes (bottom row first), in bank order.</param>
    /// <param name="lightTable">The zone's <c>.zlu</c>.</param>
    /// <param name="pixelsPerTile">Pixels per tile edge, 1 or more.</param>
    /// <param name="cancellationToken">Checked once per face.</param>
    /// <returns>The picture, grid row 0 at the top, alpha 255 everywhere.</returns>
    /// <exception cref="InvalidDataException">
    ///     A cell names a missing prototype, a prototype a missing surface, or a surface a missing texture.
    /// </exception>
    public static Level2DRender Render(
        ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes,
        IReadOnlyList<ShadowkeySurface> surfaces,
        IReadOnlyList<byte[]> storedTextures,
        ShadowkeyLightTable lightTable,
        int pixelsPerTile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(surfaces);
        ArgumentNullException.ThrowIfNull(storedTextures);
        ArgumentNullException.ThrowIfNull(lightTable);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerTile);
        for (var t = 0; t < storedTextures.Count; t++)
        {
            if (storedTextures[t] is not { Length: TextureBytes })
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{map.Name}': texture {t} holds {storedTextures[t]?.Length ?? 0} bytes, not the {TextureBytes} of a .ztx texture."));
            }
        }

        var width = checked(map.Width * pixelsPerTile);
        var height = checked(map.Height * pixelsPerTile);
        var rgba = new byte[checked(width * height * 4)];
        for (var i = 3; i < rgba.Length; i += 4)
        {
            rgba[i] = 255;
        }

        var painter = new Painter(map, prototypes, storedTextures, lightTable, pixelsPerTile, width, height, rgba);
        foreach (var quad in ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var blocked = map.Cell(quad.X, quad.Y).IsBlocked;
            if (quad.Kind == ShadowkeyTileQuadKind.Floor || (quad.Kind == ShadowkeyTileQuadKind.Top && blocked))
            {
                painter.Face(quad, surfaces[quad.Surface]);
            }
        }

        return new Level2DRender(width, height, rgba);
    }

    /// <summary>The floor of a division with a positive divisor.</summary>
    private static long FloorDivide(long value, long divisor)
    {
        var quotient = value / divisor;
        return value % divisor < 0 ? quotient - 1 : quotient;
    }

    /// <summary>The ceiling of a division with a positive divisor.</summary>
    private static long CeilingDivide(long value, long divisor)
    {
        return -FloorDivide(-value, divisor);
    }

    /// <summary>One axis of a face's texel mapping in scaled units: <c>t = (sign (Q + 2S offset) 2^s - 2S d) / (512 S)</c>.</summary>
    private readonly record struct Axis(long Sign, long Multiplier, long ScaledOffset, long ScaledDelta)
    {
        public static Axis Of(bool negate, byte shift, short offset, long scale2)
        {
            var sign = negate ? -1L : 1L;
            var multiplier = shift >= 32 ? 0L : 1L << shift;
            var delta = (sign * offset * multiplier % 128 + 128) % 128;
            return new Axis(sign, multiplier, scale2 * offset, scale2 * delta);
        }

        /// <summary>The numerator N of t = N / (512 S) at a scaled coordinate.</summary>
        public long Numerator(long scaled)
        {
            return Sign * (scaled + ScaledOffset) * Multiplier - ScaledDelta;
        }
    }

    /// <summary>Paints the faces of one zone into one picture.</summary>
    private sealed class Painter
    {
        private readonly int _height;
        private readonly ShadowkeyLightTable _lightTable;
        private readonly int[] _lights = new int[4];
        private readonly ShadowkeyZoneMap _map;
        private readonly ShadowkeyCellPrototypes _prototypes;
        private readonly byte[] _rgba;
        private readonly byte[]?[] _rows = new byte[ShadowkeyLightTable.RowCount][];
        private readonly long[] _rs = new long[4];
        private readonly int _scale;
        private readonly long _scale2;
        private readonly IReadOnlyList<byte[]> _storedTextures;
        private readonly bool[] _taken;
        private readonly int _width;
        private readonly long[] _xs = new long[4];

        public Painter(ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes, IReadOnlyList<byte[]> storedTextures,
            ShadowkeyLightTable lightTable, int scale, int width, int height, byte[] rgba)
        {
            _map = map;
            _prototypes = prototypes;
            _storedTextures = storedTextures;
            _lightTable = lightTable;
            _scale = scale;
            _scale2 = 2L * scale;
            _width = width;
            _height = height;
            _rgba = rgba;
            _taken = new bool[width * height];
        }

        /// <summary>One plan face: its corners in scaled units, then its two game triangles.</summary>
        public void Face(ShadowkeyTileQuad quad, ShadowkeySurface surface)
        {
            // The floor-plan footprint model assumes no 32-bit UV wrap and at most 128 texels per tile.
            // Larger nonzero shifts would make one pixel traverse billions of texels before cancellation.
            // Keep the 3D ARM-shift rule separate; callers report this refusal and retain the height ramp.
            if (surface.Log2U is > 7 and < 32 || surface.Log2V is > 7 and < 32)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{_map.Name}': floor-plan texture shifts {surface.Log2U}, {surface.Log2V} exceed the supported nonzero range 0..7."));
            }

            var texture = surface.DrawnTextureIndex;
            if (texture >= _storedTextures.Count)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{_map.Name}': a surface draws texture {texture}, but the .ztx holds {_storedTextures.Count}."));
            }

            for (var c = 0; c < 4; c++)
            {
                var corner = quad.Corner(c);
                var point = ShadowkeyZoneShading.Vertex(_map, _prototypes, corner);
                _xs[c] = point.X * _scale2;
                _rs[c] = point.Row * _scale2;
                _lights[c] = ShadowkeyZoneShading.CornerLight(_map, corner.X, corner.Y);
            }

            var u = Axis.Of(surface.NegatesU, surface.Log2U, surface.OffsetU, _scale2);
            var v = Axis.Of(surface.NegatesV, surface.Log2V, surface.OffsetV, _scale2);
            var k = _map.Cell(quad.X, quad.Y).LightRowOffset;
            var pixels = _storedTextures[texture];
            Triangle(0, 1, 2, k, u, v, pixels);
            Triangle(0, 2, 3, k, u, v, pixels);
        }

        private void Triangle(int i0, int i1, int i2, int k, Axis u, Axis v, byte[] pixels)
        {
            long ax = _xs[i0], ar = _rs[i0], bx = _xs[i1], br = _rs[i1], cx = _xs[i2], cr = _rs[i2];
            var det = (br - cr) * (ax - cx) + (cx - bx) * (ar - cr);
            if (det == 0)
            {
                return;
            }

            var x0 = (int)Math.Max(0, FloorDivide(Math.Min(ax, Math.Min(bx, cx)), 512) - 1);
            var x1 = (int)Math.Min(_width - 1, FloorDivide(Math.Max(ax, Math.Max(bx, cx)), 512) + 1);
            var y0 = (int)Math.Max(0, FloorDivide(Math.Min(ar, Math.Min(br, cr)), 512) - 1);
            var y1 = (int)Math.Min(_height - 1, FloorDivide(Math.Max(ar, Math.Max(br, cr)), 512) + 1);
            for (var py = y0; py <= y1; py++)
            {
                for (var px = x0; px <= x1; px++)
                {
                    var pixel = py * _width + px;
                    if (_taken[pixel])
                    {
                        continue;
                    }

                    var centerX = (2L * px + 1) * 256;
                    var centerR = (2L * py + 1) * 256;
                    var n0 = (br - cr) * (centerX - cx) + (cx - bx) * (centerR - cr);
                    var n1 = (cr - ar) * (centerX - cx) + (ax - cx) * (centerR - cr);
                    var d = det;
                    if (d < 0)
                    {
                        n0 = -n0;
                        n1 = -n1;
                        d = -d;
                    }

                    var n2 = d - n0 - n1;
                    if (n0 < 0 || n1 < 0 || n2 < 0)
                    {
                        continue;
                    }

                    _taken[pixel] = true;
                    var light = n0 * _lights[i0] + n1 * _lights[i1] + n2 * _lights[i2];
                    var row = (int)Math.Min(FloorDivide(light, 256 * d) + k, ShadowkeyLightTable.RowCount - 1);
                    Paint(pixel, px, py, row, u, v, pixels);
                }
            }
        }

        /// <summary>The mean of the footprint's texels through the row (see the type remarks).</summary>
        private void Paint(int pixel, int px, int py, int row, Axis u, Axis v, byte[] pixels)
        {
            var denominator = 512L * _scale;
            var (u0, u1) = Span(u, 512L * px, 512L * (px + 1), (2L * px + 1) * 256, denominator);
            var (v0, v1) = Span(v, 512L * py, 512L * (py + 1), (2L * py + 1) * 256, denominator);
            var palette = _rows[row] ??= _lightTable.RowPaletteRgb(row);
            long red = 0, green = 0, blue = 0;
            for (var tv = v0; tv < v1; tv++)
            {
                var stored = (int)(tv & 127) * ShadowkeyTextureBank.TextureWidth;
                for (var tu = u0; tu < u1; tu++)
                {
                    var index = pixels[stored + (int)(tu & 127)] * 3;
                    red += palette[index];
                    green += palette[index + 1];
                    blue += palette[index + 2];
                }
            }

            var count = (v1 - v0) * (u1 - u0);
            var offset = pixel * 4;
            _rgba[offset] = (byte)((red + count / 2) / count);
            _rgba[offset + 1] = (byte)((green + count / 2) / count);
            _rgba[offset + 2] = (byte)((blue + count / 2) / count);
        }

        /// <summary>
        ///     The texels [first, end) whose centers lie in the footprint [low, high) of one axis, or the one under the pixel
        ///     center when none does.
        /// </summary>
        private static (long First, long End) Span(Axis axis, long edgeA, long edgeB, long center, long denominator)
        {
            var a = axis.Numerator(edgeA);
            var b = axis.Numerator(edgeB);
            var low = Math.Min(a, b);
            var high = Math.Max(a, b);
            var first = CeilingDivide(2 * low - denominator, 2 * denominator);
            var end = CeilingDivide(2 * high - denominator, 2 * denominator);
            if (end > first)
            {
                return (first, end);
            }

            var under = FloorDivide(axis.Numerator(center), denominator);
            return (under, under + 1);
        }
    }
}
