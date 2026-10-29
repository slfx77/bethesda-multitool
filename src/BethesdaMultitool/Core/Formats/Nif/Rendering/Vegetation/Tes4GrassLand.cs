using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     One exterior LAND as Oblivion.exe 1.2.0416's grass code reads it: the four quadrants TESObjectLAND::Load
///     (0x004C7090) builds, each 17 x 17 vertices, with the per-vertex height, VNML normal, VCLR color and the
///     eight-slot layer opacities, plus the triangle query 0x004C3030, the plane 0x004C44C0 and the color query
///     0x004C4790. Docs: docs/formats/oblivion-grass-creategrass-20261028.md.
///     <para>
///         The load rules are the investigator's read of 0x004C7090 (X1; not a scored claim, stated approximation
///         SA-12): z = round(the VHGT running sum) x 8 (BMT's heights are 8 x that sum, so the rounding is exact on
///         every LAND whose VHGT offset is integral: 30,789 of 30,789 in Oblivion.esm), VNML / 127 then normalized
///         (0x0043F350), VCLR / 255, white without VCLR, an ATXT layer index clamped to 7, a VTXT opacity above 1
///         divided by 100 (18 of 17,091,897 retail entries), an opacity of 0 or less stored as 0, and an LTEX the
///         plugin does not hold stored as no texture. A cell whose heights are TESObjectLAND::CreateLandscape's
///         plane (<see cref="LandHeightmap.IsEngineDefault" />) is read as that land: normals (0, 0, 1) at every
///         vertex, the record's VCLR and layers kept (Inferred from the flat-default-plane read; no Tamriel LAND
///         lacks VHGT, so no retail grass depends on it).
///     </para>
///     <para>
///         Quadrant q is (q &amp; 1) east and (q &gt;&gt; 1) north; vertex i of a quadrant is row (i / 17) north and
///         column (i % 17) east of its south-west corner, which is BMT's 33 x 33 grid (row 0 south) offset by 16 for
///         each set quadrant bit. The stored vertex position is the loader's (col x 128 + (q &amp; 1) x 2048 - 2048,
///         row x 128 + (q &gt;&gt; 1) x 2048 - 2048), relative to the cell center.
///     </para>
/// </summary>
internal sealed class Tes4GrassLand
{
    internal const int QuadrantCount = 4;
    internal const int VerticesPerQuadrant = 289;
    internal const int LayerSlots = 8;
    internal const int QuadrantEdge = 17;
    private const int GridEdge = 33;
    private const int NormalBytes = GridEdge * GridEdge * 3;
    private const double CellUnits = 4096.0;

    private readonly float[] _heights = new float[QuadrantCount * VerticesPerQuadrant];
    private readonly Vector3[] _normals = new Vector3[QuadrantCount * VerticesPerQuadrant];
    private readonly Vector3[] _colors = new Vector3[QuadrantCount * VerticesPerQuadrant];
    private readonly uint[] _baseTextures = new uint[QuadrantCount];
    private readonly uint[] _layerTextures = new uint[QuadrantCount * LayerSlots];
    private readonly float[] _opacities = new float[QuadrantCount * VerticesPerQuadrant * LayerSlots];

    private Tes4GrassLand(int cellX, int cellY)
    {
        CellX = cellX;
        CellY = cellY;
    }

    internal int CellX { get; }

    internal int CellY { get; }

    /// <summary>
    ///     Reads the cell's LAND as 0x004C7090 loads it (see the class remarks). Null without a grid position or a
    ///     whole 33 x 33 height grid.
    /// </summary>
    internal static Tes4GrassLand? TryCreate(
        CellRecord cell,
        float[] heights,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(heights);
        ArgumentNullException.ThrowIfNull(landTextures);
        if (cell.GridX is not int gridX || cell.GridY is not int gridY || heights.Length != GridEdge * GridEdge)
        {
            return null;
        }

        var land = new Tes4GrassLand(gridX, gridY);
        var visual = cell.LandVisualData;
        var normals = cell.Heightmap is { IsEngineDefault: true } ? null : visual?.VertexNormals;
        if (normals is { Length: not NormalBytes })
        {
            normals = null;
        }

        var colors = visual?.VertexColors;
        if (colors is { Length: not NormalBytes })
        {
            colors = null;
        }

        for (var quadrant = 0; quadrant < QuadrantCount; quadrant++)
        {
            for (var vertex = 0; vertex < VerticesPerQuadrant; vertex++)
            {
                var row = vertex / QuadrantEdge + (quadrant >> 1) * 16;
                var column = vertex % QuadrantEdge + (quadrant & 1) * 16;
                var grid = row * GridEdge + column;
                var slot = quadrant * VerticesPerQuadrant + vertex;
                // The loader rounds the VHGT running sum to an integer and scales it by 8; BMT holds 8 x that sum.
                land._heights[slot] = (float)(Math.Round(heights[grid] / 8.0, MidpointRounding.ToEven) * 8.0);
                var bytes = grid * 3;
                land._normals[slot] = normals is null
                    ? Vector3.UnitZ
                    : Normalize3(new Vector3(
                        (float)(unchecked((sbyte)normals[bytes]) / 127.0),
                        (float)(unchecked((sbyte)normals[bytes + 1]) / 127.0),
                        (float)(unchecked((sbyte)normals[bytes + 2]) / 127.0)));
                land._colors[slot] = colors is null
                    ? Vector3.One
                    : new Vector3(
                        (float)(colors[bytes] / 255.0),
                        (float)(colors[bytes + 1] / 255.0),
                        (float)(colors[bytes + 2] / 255.0));
            }
        }

        if (visual is not null)
        {
            land.ReadLayers(visual.TextureLayers, landTextures);
        }

        return land;
    }

    /// <summary>The loaded vertex height (z) of a quadrant vertex.</summary>
    internal float Height(int quadrant, int vertex)
    {
        return _heights[quadrant * VerticesPerQuadrant + vertex];
    }

    /// <summary>The loaded (normalized) VNML normal of a quadrant vertex.</summary>
    internal Vector3 Normal(int quadrant, int vertex)
    {
        return _normals[quadrant * VerticesPerQuadrant + vertex];
    }

    /// <summary>The loaded VCLR color (RGB in [0, 1]) of a quadrant vertex.</summary>
    internal Vector3 Color(int quadrant, int vertex)
    {
        return _colors[quadrant * VerticesPerQuadrant + vertex];
    }

    /// <summary>The quadrant's BTXT texture, 0 when none resolved.</summary>
    internal uint BaseTexture(int quadrant)
    {
        return _baseTextures[quadrant];
    }

    /// <summary>The quadrant's ATXT texture in a layer slot, 0 when none resolved.</summary>
    internal uint LayerTexture(int quadrant, int slot)
    {
        return _layerTextures[quadrant * LayerSlots + slot];
    }

    /// <summary>The stored VTXT opacity of a layer slot at a quadrant vertex.</summary>
    internal float Opacity(int quadrant, int vertex, int slot)
    {
        return _opacities[(quadrant * VerticesPerQuadrant + vertex) * LayerSlots + slot];
    }

    /// <summary>
    ///     0x004BF160: the base texture's weight, 1 - f32(the sum of the eight layer opacities). The sum runs in
    ///     double (the x87 at control word 0x027F) and is stored as a float before the subtraction.
    /// </summary>
    internal double BaseRemaining(int quadrant, int vertex)
    {
        var sum = 0.0;
        var start = (quadrant * VerticesPerQuadrant + vertex) * LayerSlots;
        for (var slot = 0; slot < LayerSlots; slot++)
        {
            sum += _opacities[start + slot];
        }

        return 1.0 - (float)sum;
    }

    /// <summary>
    ///     0x004C0530: a quadrant vertex's world position, f32(f32(cell x 4096) + (q &amp; 1) x 2048 + col x 128)
    ///     and likewise north.
    /// </summary>
    internal Vector2 VertexWorldXY(int quadrant, int vertex)
    {
        var x = (float)((double)(float)(CellX * CellUnits) + ((quadrant & 1) << 11) + ((vertex % QuadrantEdge) << 7));
        var y = (float)((double)(float)(CellY * CellUnits) + ((quadrant & 2) << 10) + ((vertex / QuadrantEdge) << 7));
        return new Vector2(x, y);
    }

    /// <summary>
    ///     0x004C3030: the triangle under a world position, or null outside this land. Read at 0x004C3030..0x004C34A8
    ///     and verified (C10, corrections K1 and K2, PARTIAL C12 with K4):
    ///     <list type="bullet">
    ///         <item>
    ///             The bounds are inclusive: x from the cell origin to f32(origin + 4096), so x = origin + 4096 is
    ///             in (K2: quadrant 1, square 15, fx 128) and origin + 4096.5 is out.
    ///         </item>
    ///         <item>
    ///             A LATTICE LINE goes to the PREVIOUS quadrant and square (K1): the index is trunc(v / size), less
    ///             one when trunc(v) is a non-zero multiple of the size (quadrant mask 0x7FF, square mask 0x7F). So
    ///             local 768 is square 5 with fx 128, and 768.4375 is square 5 with fx 128.4375.
    ///         </item>
    ///         <item>
    ///             An even square ((col + row) &amp; 1 == 0) is split SW-NE (v00, v11) with apex v01 when fx &lt;= fy,
    ///             else v10; an odd one SE-NW (v10, v01) with apex v00 when fx + fy &lt;= 128 (the sum unrounded, as
    ///             the x87 compares it), else v11.
    ///         </item>
    ///         <item>
    ///             The key vertex is the lattice vertex (trunc(ly) / 128) x 17 + trunc(lx) / 128 over the
    ///             quadrant-local values when the truncated world x and y are both multiples of 128 (K4); otherwise
    ///             the nearest of (apex, diag0, diag1) by f32(sqrt(f32(dx^2 + dy^2))), strict &lt; (the first of a tie
    ///             is kept). The distance form is read in the listing at 0x004C3446..0x004C3471.
    ///         </item>
    ///     </list>
    /// </summary>
    internal Tes4LandTriangle? FindTriangle(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            return null;
        }

        var originX = (float)(CellX * CellUnits);
        var originY = (float)(CellY * CellUnits);
        if (x < originX || x > (float)(originX + CellUnits) || y < originY || y > (float)(originY + CellUnits))
        {
            return null;
        }

        var localX = (float)((double)x - originX);
        var localY = (float)((double)y - originY);
        var quadrantX = LatticeIndex(localX, 2048);
        var quadrantY = LatticeIndex(localY, 2048);
        var quadrant = quadrantX + quadrantY * 2;
        var quadrantOriginX = (float)((double)originX + (quadrantX << 11));
        var quadrantOriginY = (float)((double)originY + (quadrantY << 11));
        var relativeX = (float)((double)x - quadrantOriginX);
        var relativeY = (float)((double)y - quadrantOriginY);
        var squareX = LatticeIndex(relativeX, 128);
        var squareY = LatticeIndex(relativeY, 128);
        var fx = (float)((double)x - (float)((double)(squareX << 7) + quadrantOriginX));
        var fy = (float)((double)y - (float)((double)(squareY << 7) + quadrantOriginY));
        var index = squareY * QuadrantEdge + squareX;
        var odd = ((squareX + squareY) & 1) == 1;
        int apex;
        int diag0;
        int diag1;
        bool upper;
        if (!odd)
        {
            diag0 = index;
            diag1 = index + QuadrantEdge + 1;
            upper = fy >= fx;
            apex = upper ? index + QuadrantEdge : index + 1;
        }
        else
        {
            diag0 = index + 1;
            diag1 = index + QuadrantEdge;
            upper = (double)fx + fy > 128.0;
            apex = upper ? index + QuadrantEdge + 1 : index;
        }

        int key;
        var latticeKey = (int)x % 128 == 0 && (int)y % 128 == 0;
        if (latticeKey)
        {
            key = (int)relativeY / 128 * QuadrantEdge + (int)relativeX / 128;
        }
        else
        {
            key = NearestVertex(quadrant, x, y, apex, diag0, diag1);
        }

        return new Tes4LandTriangle(quadrant, squareX, squareY, fx, fy, apex, diag0, diag1, odd, upper, key,
            latticeKey);
    }

    /// <summary>
    ///     0x004C44C0: the height on the triangle's plane, with the plane weights f32(f32(dz) x 0.0078125) as the
    ///     executable forms them (C11, emulated through the binary on every pinned instance).
    /// </summary>
    internal float Height(Tes4LandTriangle triangle)
    {
        var start = triangle.Quadrant * VerticesPerQuadrant;
        double apex = _heights[start + triangle.Apex];
        double diag0 = _heights[start + triangle.Diag0];
        double diag1 = _heights[start + triangle.Diag1];
        double fx = triangle.Fx;
        double fy = triangle.Fy;
        if (triangle.OddParity)
        {
            if (triangle.UpperHalf)
            {
                var towardDiag1 = (double)(float)((float)(apex - diag1) * 0.0078125) * (float)(128.0 - fx);
                var towardDiag0 = (double)(float)((float)(apex - diag0) * 0.0078125) * (float)(128.0 - fy);
                return (float)(apex - (towardDiag1 + towardDiag0));
            }

            return (float)((double)(float)((float)(diag1 - apex) * 0.0078125) * fy +
                           (double)(float)((float)(diag0 - apex) * 0.0078125) * fx + apex);
        }

        double s = (float)((float)(apex - diag0) * 0.0078125);
        double t = (float)((float)(diag1 - apex) * 0.0078125);
        return triangle.UpperHalf
            ? (float)(fx * t + fy * s + diag0)
            : (float)(fy * t + fx * s + diag0);
    }

    /// <summary>The key vertex's stored normal (C12: CreateGrass's normal is ALWAYS this; 0x004C3540's other branch is dead).</summary>
    internal Vector3 KeyNormal(Tes4LandTriangle triangle)
    {
        return _normals[triangle.Quadrant * VerticesPerQuadrant + triangle.Key];
    }

    /// <summary>The key vertex's stored color (0x004C4B70 then 0x004C2000: the own-land color, C14).</summary>
    internal Vector3 KeyColor(Tes4LandTriangle triangle)
    {
        return _colors[triangle.Quadrant * VerticesPerQuadrant + triangle.Key];
    }

    /// <summary>
    ///     0x004C4790, the color TES answers for a position outside the asking cell's land (C14): the triangle of
    ///     <see cref="FindTriangle" /> (K1), fractions f32(f32(fmod(world, 128)) x 0.0078125) (C fmod: negative for
    ///     a negative coordinate), and (T3 + T2) x w + T1 in float with the branch's weights. Null outside this land.
    /// </summary>
    internal Vector3? InterpolatedColor(float x, float y)
    {
        if (FindTriangle(x, y) is not { } triangle)
        {
            return null;
        }

        // C# % on double is C's fmod (the result takes the dividend's sign); Math.IEEERemainder is not.
        var fx = (float)((float)((double)x % 128.0) * 0.0078125);
        var fy = (float)((float)((double)y % 128.0) * 0.0078125);
        var start = triangle.Quadrant * VerticesPerQuadrant;
        var apex = _colors[start + triangle.Apex];
        var diag0 = _colors[start + triangle.Diag0];
        var diag1 = _colors[start + triangle.Diag1];
        Vector3 t1;
        Vector3 t2;
        Vector3 t3;
        float weight;
        if (!triangle.OddParity && !triangle.UpperHalf)
        {
            t1 = Scale(diag1, fy);
            t2 = Scale(apex, fx);
            t3 = Scale(diag0, (float)(1.0 - fx));
            weight = (float)(1.0 - fy);
        }
        else if (!triangle.OddParity)
        {
            t1 = Scale(diag0, (float)(1.0 - fy));
            t2 = Scale(diag1, fx);
            t3 = Scale(apex, (float)(1.0 - fx));
            weight = fy;
        }
        else if (!triangle.UpperHalf)
        {
            t1 = Scale(diag1, fy);
            t2 = Scale(diag0, fx);
            t3 = Scale(apex, (float)(1.0 - fx));
            weight = (float)(1.0 - fy);
        }
        else
        {
            t1 = Scale(diag0, (float)(1.0 - fy));
            t2 = Scale(apex, fx);
            t3 = Scale(diag1, (float)(1.0 - fx));
            weight = fy;
        }

        return Add(Scale(Add(t3, t2), weight), t1);
    }

    /// <summary>
    ///     0x0043F350: length = f32(sqrt(x^2 + y^2 + z^2)); above 1e-6 every component becomes f32(f32(1 / length) x c),
    ///     else the zero vector.
    /// </summary>
    internal static Vector3 Normalize3(Vector3 value)
    {
        var length = (float)Math.Sqrt((double)value.X * value.X + (double)value.Y * value.Y +
                                      (double)value.Z * value.Z);
        if (!(length > 1e-6))
        {
            return Vector3.Zero;
        }

        var inverse = (double)(float)(1.0 / length);
        return new Vector3((float)(inverse * value.X), (float)(inverse * value.Y), (float)(inverse * value.Z));
    }

    /// <summary>
    ///     The index 0x004C3030 gives a local coordinate on a lattice of <paramref name="size" />: trunc(v / size),
    ///     less one when trunc(v) is a non-zero multiple of the size (K1).
    /// </summary>
    internal static int LatticeIndex(float local, int size)
    {
        var index = (int)(local * (1.0 / size));
        var whole = (int)local;
        if (whole != 0 && whole % size == 0)
        {
            index--;
        }

        return index;
    }

    private void ReadLayers(List<LandTextureLayer> layers, IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures)
    {
        foreach (var layer in layers)
        {
            if (layer.Quadrant >= QuadrantCount)
            {
                continue;
            }

            var quadrant = layer.Quadrant;
            var texture = layer.TextureFormId != 0 && landTextures.ContainsKey(layer.TextureFormId)
                ? layer.TextureFormId
                : 0u;
            if (layer.Kind == LandTextureLayerKind.Base)
            {
                _baseTextures[quadrant] = texture;
                continue;
            }

            var slot = Math.Min((int)layer.Layer, LayerSlots - 1);
            _layerTextures[quadrant * LayerSlots + slot] = texture;
            foreach (var entry in layer.EnumerateVtxt17Entries())
            {
                if (entry.Position >= VerticesPerQuadrant)
                {
                    continue;
                }

                var opacity = entry.Opacity;
                if (opacity > 1f)
                {
                    opacity = (float)(opacity / 100.0);
                }

                _opacities[(quadrant * VerticesPerQuadrant + entry.Position) * LayerSlots + slot] =
                    opacity > 0f ? opacity : 0f;
            }
        }
    }

    private int NearestVertex(int quadrant, float x, float y, int apex, int diag0, int diag1)
    {
        // The apex is always taken first; a later vertex replaces it only when strictly nearer.
        var best = apex;
        var bestDistance = VertexDistance(quadrant, apex, x, y);
        var distance0 = VertexDistance(quadrant, diag0, x, y);
        if (distance0 < bestDistance)
        {
            best = diag0;
            bestDistance = distance0;
        }

        var distance1 = VertexDistance(quadrant, diag1, x, y);
        if (distance1 < bestDistance)
        {
            best = diag1;
        }

        return best;
    }

    /// <summary>f32(sqrt(f32(dx^2 + dy^2))) from the stored vertex, placed at f32(f32(cell x 4096) + 2048) + stored.</summary>
    private float VertexDistance(int quadrant, int vertex, float x, float y)
    {
        var centerX = (float)((double)(float)(CellX * CellUnits) + 2048.0);
        var centerY = (float)((double)(float)(CellY * CellUnits) + 2048.0);
        var storedX = vertex % QuadrantEdge * 128 + (quadrant & 1) * 2048 - 2048;
        var storedY = vertex / QuadrantEdge * 128 + (quadrant >> 1) * 2048 - 2048;
        var worldX = (float)((double)centerX + storedX);
        var worldY = (float)((double)centerY + storedY);
        double dx = (float)((double)worldX - x);
        double dy = (float)((double)worldY - y);
        return (float)Math.Sqrt((float)(dx * dx + dy * dy));
    }

    private static Vector3 Scale(Vector3 value, float weight)
    {
        return new Vector3(
            (float)((double)weight * value.X),
            (float)((double)weight * value.Y),
            (float)((double)weight * value.Z));
    }

    private static Vector3 Add(Vector3 left, Vector3 right)
    {
        return new Vector3(
            (float)((double)left.X + right.X),
            (float)((double)left.Y + right.Y),
            (float)((double)left.Z + right.Z));
    }
}

/// <summary>
///     The triangle 0x004C3030 picks: its quadrant, square, the fractions inside the square (fx, fy may reach
///     128 + 1 on a lattice line, K1), the three vertex indices in the executable's order (+0x40 apex, +0x44 and
///     +0x48 the diagonal), the parity, the half, and the key vertex (+0x3C).
/// </summary>
internal readonly record struct Tes4LandTriangle(
    int Quadrant,
    int SquareX,
    int SquareY,
    float Fx,
    float Fy,
    int Apex,
    int Diag0,
    int Diag1,
    bool OddParity,
    bool UpperHalf,
    int Key,
    bool LatticeKey);
