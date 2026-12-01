using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     One Morrowind cell's land texturing as Morrowind.exe builds it (the Steam build, SHA-256
///     <c>eac72e1b…f5</c>; docs/formats/reference/morrowind-engine.md, "Morrowind land texture blending"). Every
///     512-unit texture square of the cell's 16 x 16 VTEX grid is its own 5 x 5 vertex mesh (0x412bf0) drawn with two
///     maps: the square's own land texture as the base and at most one partner texture as a decal, weighted at each
///     of its 25 vertices by an alpha of 0, 127 or 255 that 0x4cd460 writes. A square blends only toward its north,
///     west and north-west neighbours, so each texture shows a quarter square east and south of its own square, and
///     where three textures meet only one partner is blended and the other edge stays hard.
///     <para>
///         Squares are numbered <c>sy * 16 + sx</c>, <c>sx</c> west to east and <c>sy</c> south to north (the order
///         of <c>LandVisualData.VtexTextureFormIds</c>). A square's vertex <c>v</c> sits in column <c>v % 5</c> (west
///         to east) and row <c>v / 5</c> (south to north): v0 is the south-west corner, v20 the north-west one.
///         Texture ids are LTEX FormIDs, 0 being the default land texture (<c>_land_default.tga</c>): the engine's
///         default and an unavailable sample are the same value there.
///     </para>
/// </summary>
internal sealed class MorrowindLandTexturing
{
    /// <summary>Texture squares along a cell edge (VTEX is 16 x 16).</summary>
    internal const int SquaresPerEdge = 16;

    /// <summary>Texture squares in a cell.</summary>
    internal const int SquareCount = SquaresPerEdge * SquaresPerEdge;

    /// <summary>Quads along a texture square's edge: 512 units at the 128-unit LAND vertex spacing.</summary>
    internal const int SquareQuads = 4;

    /// <summary>Vertices along a texture square's edge.</summary>
    internal const int SquareVertexEdge = SquareQuads + 1;

    /// <summary>Vertices in one texture square's mesh.</summary>
    internal const int VerticesPerSquare = SquareVertexEdge * SquareVertexEdge;

    /// <summary>The engine's half weight, 0x7f.</summary>
    internal const byte HalfAlpha = 0x7F;

    /// <summary>The engine's full weight, 0xff.</summary>
    internal const byte FullAlpha = 0xFF;

    private readonly byte[] _alpha = new byte[SquareCount * VerticesPerSquare];
    private readonly uint[] _base = new uint[SquareCount];
    private readonly bool[] _hasPartner = new bool[SquareCount];
    private readonly uint[] _partner = new uint[SquareCount];

    private MorrowindLandTexturing()
    {
    }

    /// <summary>True when any square of the cell draws something other than the default texture alone.</summary>
    internal bool HasAuthoredTexture
    {
        get
        {
            for (var square = 0; square < SquareCount; square++)
            {
                if (_base[square] != 0 || _hasPartner[square])
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The base texture of <paramref name="square" />: its own VTEX texture, 0 for the default.</summary>
    internal uint BaseOf(int square)
    {
        return _base[square];
    }

    /// <summary>The decal texture <paramref name="square" /> blends toward, when it has one (0 is the default).</summary>
    internal bool TryGetPartner(int square, out uint partner)
    {
        partner = _partner[square];
        return _hasPartner[square];
    }

    /// <summary>The 25 decal alphas of <paramref name="square" />, in vertex order.</summary>
    internal ReadOnlySpan<byte> AlphasOf(int square)
    {
        return _alpha.AsSpan(square * VerticesPerSquare, VerticesPerSquare);
    }

    /// <summary>
    ///     Builds <paramref name="cell" />'s texturing with its west, north and north-west neighbours from
    ///     <paramref name="cells" /> (null for a view that shows one cell: every sample across the border is then the
    ///     default, as in the engine's first pass). The texture grids are <c>LandVisualData.VtexTextureFormIds</c>,
    ///     which the TES3 parser leaves null for a LAND whose DATA has no texture flag (see the array overload).
    /// </summary>
    internal static MorrowindLandTexturing Build(
        (int gx, int gy) key,
        CellRecord cell,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? cells)
    {
        return Build(
            cell.LandVisualData?.VtexTextureFormIds,
            NeighborGrid(cells, key.gx - 1, key.gy),
            NeighborGrid(cells, key.gx, key.gy + 1),
            NeighborGrid(cells, key.gx - 1, key.gy + 1),
            northLandExists: NeighborHasLand(cells, key.gx, key.gy + 1),
            westLandExists: NeighborHasLand(cells, key.gx - 1, key.gy));
    }

    /// <summary>
    ///     Builds a cell's texturing from its own texture grid and its neighbours'.
    ///     <para>
    ///         A grid is null when its land has no texture flag (LAND DATA bit 0x04) or no land at all; a land with the
    ///         flag and no VTEX has a grid of zeros. The engine reads VTEX only under the flag (0x4cac10, at 0x4cad3b)
    ///         and runs neither texture pass on a land without it (0x4cc490 tests it at 0x4cc4d9, 0x4cbf10 on entry):
    ///         such a cell (<paramref name="own" /> null) draws the default texture with no partner anywhere, and its
    ///         neighbours read it as the default.
    ///     </para>
    ///     <para>
    ///         <paramref name="northLandExists" /> and <paramref name="westLandExists" /> say whether those neighbours
    ///         have a LAND at all, textured or not. The exterior pass (0x48e150) hands the north-west land to the blend
    ///         only when both exist; otherwise the corner square's north-west point falls outside the land it is looked
    ///         up in and reads as the default (0x4cd460 routes it at 0x4cd5a8). The north land also decides the corner
    ///         square's first-pass rule (<see cref="CornerKeepsFirstPass" />).
    ///     </para>
    /// </summary>
    internal static MorrowindLandTexturing Build(
        uint[]? own,
        uint[]? west,
        uint[]? north,
        uint[]? northWest,
        bool northLandExists,
        bool westLandExists)
    {
        var texturing = new MorrowindLandTexturing();
        if (own is null)
        {
            return texturing;
        }

        var diagonal = northLandExists && westLandExists ? northWest : null;
        const int last = SquaresPerEdge - 1;
        for (var sy = 0; sy < SquaresPerEdge; sy++)
        {
            for (var sx = 0; sx < SquaresPerEdge; sx++)
            {
                // 0x4cd460 samples P + (0, 512), P + (-512, 0) and P + (-512, 512), P being the square's south-west
                // corner + (1, 1); on the north row and west column those points fall in the neighbouring land.
                var s = At(own, sx, sy);
                var n = sy < last ? At(own, sx, sy + 1) : At(north, sx, 0);
                var w = sx > 0 ? At(own, sx - 1, sy) : At(west, last, sy);
                var nw = (sx > 0, sy < last) switch
                {
                    (true, true) => At(own, sx - 1, sy + 1),
                    (false, true) => At(west, last, sy + 1),
                    (true, false) => At(north, sx - 1, 0),
                    _ => At(diagonal, last, 0)
                };
                if (sx == 0 && sy == last && CornerKeepsFirstPass(northLandExists, n, nw))
                {
                    w = 0;
                }

                var square = sy * SquaresPerEdge + sx;
                texturing._base[square] = s;
                BlendSquare(s, n, w, nw, texturing._alpha.AsSpan(square * VerticesPerSquare, VerticesPerSquare),
                    out texturing._hasPartner[square], out texturing._partner[square]);
            }
        }

        return texturing;
    }

    /// <summary>
    ///     The cell-border pass, 0x4cbf10, re-blends a north-row square only when its N or NW sample across the border
    ///     is not the default, and the north-west corner square is left to that north pass whenever the north land
    ///     exists (its west pass takes the corner only without one). So when the north land exists and both samples
    ///     are the default, the corner keeps the first pass's blend (0x4cc490), which ran with no neighbours: its west
    ///     sample counts as the default too. Every other border square the pass skips would come out the same either
    ///     way.
    /// </summary>
    internal static bool CornerKeepsFirstPass(bool northLandExists, uint north, uint northWest)
    {
        return northLandExists && north == 0 && northWest == 0;
    }

    /// <summary>
    ///     0x4cd460 for one square: <paramref name="s" /> is its own texture and <paramref name="n" />,
    ///     <paramref name="w" /> and <paramref name="nw" /> its neighbours' (0 the default). Writes the 25 decal
    ///     alphas and the partner, the first of N, W and NW that differs from S. Read from the procedure's assembly; the
    ///     branch order is the engine's, quirks included (the corner vertex v16, and the west edge left hard when N and
    ///     W are two different textures).
    /// </summary>
    internal static void BlendSquare(
        uint s, uint n, uint w, uint nw, Span<byte> alpha, out bool hasPartner, out uint partner)
    {
        alpha.Clear();
        hasPartner = false;
        partner = 0;
        if (n == 0 && w == 0 && nw == 0)
        {
            // Case A. Without a texture of its own the square gets no property (it draws the default); otherwise it
            // fades to the default texture along its north and west edges.
            if (s == 0)
            {
                return;
            }

            hasPartner = true;
            Set(alpha, FullAlpha, 20, 21, 22, 23, 24, 15, 16, 0, 5, 10);
            Set(alpha, HalfAlpha, 17, 18, 19, 1, 6, 11);
            return;
        }

        var found = false;
        if (n != s)
        {
            partner = n;
            found = true;
            Set(alpha, FullAlpha, 20, 21, 22, 23, 24);
            Set(alpha, HalfAlpha, 15, 16, 17, 18, 19);
        }

        if (w != s)
        {
            if (!found)
            {
                partner = w;
                found = true;
                Set(alpha, FullAlpha, 0, 5, 10, 15, 20);
                Set(alpha, HalfAlpha, 1, 6, 11, 16, 21);
            }
            else if (n == w)
            {
                Set(alpha, FullAlpha, 0, 5, 10, 15, 20, 21);
                Set(alpha, HalfAlpha, 1, 6, 11, 16);
            }
            else
            {
                // N and W differ from S and from each other: only N is blended, the west edge stays hard.
                alpha[15] = 0;
                alpha[20] = FullAlpha;
                alpha[16] = HalfAlpha;
                alpha[21] = FullAlpha;
            }
        }
        else if (!found && nw != s)
        {
            // Only the north-west neighbour differs: its corner, and the corner step does not run.
            partner = nw;
            hasPartner = true;
            alpha[20] = FullAlpha;
            alpha[21] = HalfAlpha;
            alpha[15] = HalfAlpha;
            alpha[16] = 0;
            return;
        }

        if (!found)
        {
            // N, W and NW all equal S: base only.
            return;
        }

        hasPartner = true;
        BlendCorner(s, n, w, nw, partner, alpha);
    }

    /// <summary>
    ///     The corner step of 0x4cd460: the four vertices nearest the north-west corner (v15, v16, v20, v21), by which
    ///     of N, W and NW the partner equals.
    /// </summary>
    private static void BlendCorner(uint s, uint n, uint w, uint nw, uint partner, Span<byte> alpha)
    {
        var isNw = partner == nw;
        var isW = partner == w;
        var isN = partner == n;
        (byte v20, byte v21, byte v15, byte v16) corner = (isNw, isW, isN) switch
        {
            (true, true, true) => (FullAlpha, FullAlpha, FullAlpha, HalfAlpha),
            (true, true, false) => (FullAlpha, HalfAlpha, FullAlpha, HalfAlpha),
            (true, false, true) => (FullAlpha, FullAlpha, HalfAlpha, HalfAlpha),
            (false, true, true) => (nw == s ? (byte)0 : HalfAlpha, HalfAlpha, HalfAlpha, HalfAlpha),
            (false, true, false) => (0, 0, HalfAlpha, 0),
            (false, false, true) => (0, HalfAlpha, 0, 0),
            _ => (alpha[20], alpha[21], alpha[15], alpha[16])
        };
        alpha[20] = corner.v20;
        alpha[21] = corner.v21;
        alpha[15] = corner.v15;
        alpha[16] = corner.v16;
    }

    /// <summary>
    ///     The decal weight (0..1) inside <paramref name="square" /> at <paramref name="u" />, <paramref name="v" />
    ///     quads east and north of its south-west corner (each 0..4), interpolated across the triangle the engine
    ///     draws there: a quad's diagonal runs south-west to north-east when its column + row is even (the triangle
    ///     table at 0x4ca3c0), so the result is what Gouraud shading of the vertex alphas gives.
    /// </summary>
    internal float SampleAlpha(int square, float u, float v)
    {
        var c = Math.Clamp((int)MathF.Floor(u), 0, SquareQuads - 1);
        var r = Math.Clamp((int)MathF.Floor(v), 0, SquareQuads - 1);
        var fu = Math.Clamp(u - c, 0f, 1f);
        var fv = Math.Clamp(v - r, 0f, 1f);
        var alphas = AlphasOf(square);
        float a00 = alphas[r * SquareVertexEdge + c];
        float a10 = alphas[r * SquareVertexEdge + c + 1];
        float a01 = alphas[(r + 1) * SquareVertexEdge + c];
        float a11 = alphas[(r + 1) * SquareVertexEdge + c + 1];
        float alpha;
        if (((c + r) & 1) == 0)
        {
            alpha = fu >= fv
                ? a00 + fu * (a10 - a00) + fv * (a11 - a10)
                : a00 + fu * (a11 - a01) + fv * (a01 - a00);
        }
        else
        {
            alpha = fu + fv <= 1f
                ? a00 + fu * (a10 - a00) + fv * (a01 - a00)
                : a11 + (1f - fu) * (a01 - a11) + (1f - fv) * (a10 - a11);
        }

        return alpha / FullAlpha;
    }

    private static void Set(Span<byte> alpha, byte value, params ReadOnlySpan<int> vertices)
    {
        foreach (var vertex in vertices)
        {
            alpha[vertex] = value;
        }
    }

    private static uint At(uint[]? grid, int sx, int sy)
    {
        return grid is { Length: >= SquareCount } ? grid[sy * SquaresPerEdge + sx] : 0u;
    }

    private static uint[]? NeighborGrid(IReadOnlyDictionary<(int gx, int gy), CellRecord>? cells, int gx, int gy)
    {
        return cells is not null && cells.TryGetValue((gx, gy), out var neighbor)
            ? neighbor.LandVisualData?.VtexTextureFormIds
            : null;
    }

    /// <summary>
    ///     Whether the neighbour at <paramref name="gx" />, <paramref name="gy" /> has a LAND: heights, or the visual
    ///     data the TES3 parser builds for any LAND with colours or the texture flag.
    /// </summary>
    private static bool NeighborHasLand(IReadOnlyDictionary<(int gx, int gy), CellRecord>? cells, int gx, int gy)
    {
        return cells is not null && cells.TryGetValue((gx, gy), out var neighbor) &&
               (neighbor.Heightmap is not null || neighbor.LandVisualData is not null);
    }
}
