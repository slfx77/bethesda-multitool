using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The diffuse colour of one ground sample before its vertex colour and light: the texture or textures the game
///     binds at that point, sampled at a tile position and pyramid level <see cref="DrawnGroundSampling" /> chose.
/// </summary>
internal interface IDrawnGroundAlbedo
{
    /// <summary>
    ///     The albedo (0 to 1 per channel) at a cell-local point. False when a texture weighted there does not resolve,
    ///     its FormID in <paramref name="unresolvedFormId" /> (0 for the engine-default land texture), or with a null
    ///     FormID when the point has no drawn triangle.
    /// </summary>
    bool TryAlbedo(float localX, float localY, float tileU, float tileV, int mipLevel, out Vector3 albedo,
        out uint? unresolvedFormId);
}

/// <summary>
///     The 2D map's Terrain textures layer, one pixel at a time: each sample lies on the triangle the game draws at its
///     native grid (<see cref="DrawnTerrainSurface" />), takes the layer weights of that triangle's three vertices from a
///     table built at the same grid (as the 3D view's TerrainCellCpuBuilder builds it), multiplies the vertex colour and
///     the light there (<see cref="MapGroundLight" />), and the samples of a pixel are averaged. Samples sit at pixel
///     centres. Below one pixel per vertex interval a pixel takes k x k samples (anti-aliasing: the same picture at a
///     coarser resolution, no new look), k = ceil((Edge - 1) / pixels per cell) up to <see cref="MaxSamplesPerSide" />.
///     A pixel whose samples do not all resolve keeps the resolved share as premultiplied coverage, the rest left
///     transparent (missing).
/// </summary>
internal static class DrawnGroundSampling
{
    /// <summary>
    ///     The most samples a pixel takes along each side (16 a pixel): the cap keeps a whole-world overview's build time
    ///     bounded. Below it every vertex interval gets a sample; above (the 129 grids at under 32 pixels a cell) the
    ///     samples are spaced wider than the vertices.
    /// </summary>
    internal const int MaxSamplesPerSide = 4;

    /// <summary>
    ///     Texture repeats per cell for every game but Morrowind, as the 3D view tiles them
    ///     (TerrainRenderer12.DiffuseTileRepeatsPerCell, 8: 512 units on the 4096-unit cells, the New Vegas
    ///     fLandTextureTilingMult default of 2 that LandscapeTexturePalette.WorldUnitsPerTile cites; owner call O-6 /
    ///     SA-1 for the other games, their land UV use not read).
    /// </summary>
    internal const float TextureRepeatsPerCell = 8f;

    /// <summary>
    ///     Samples per pixel side for a grid of <paramref name="edge" /> vertices drawn at the given pixels a cell.
    /// </summary>
    internal static int SamplesPerSide(int edge, int pixelsPerCell)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        var intervals = Math.Max(1, edge - 1);
        return Math.Clamp((intervals + pixelsPerCell - 1) / pixelsPerCell, 1, MaxSamplesPerSide);
    }

    /// <summary>
    ///     World units per texture repeat: Morrowind once per 512-unit texture square, 16 a cell (its square mesh's 0-to-1
    ///     UVs, 0x4ca3c0), every other game <see cref="TextureRepeatsPerCell" /> a cell, so Starfield's 100-unit cell
    ///     repeats as often as a 4096-unit one, as in the 3D view.
    /// </summary>
    internal static float UnitsPerTextureRepeat(TerrainTriangleTopology topology, float cellWorldSize)
    {
        var repeats = topology == TerrainTriangleTopology.MorrowindTextureSquares
            ? MorrowindLandTexturing.SquaresPerEdge
            : TextureRepeatsPerCell;
        return cellWorldSize / repeats;
    }

    /// <summary>A world coordinate's position inside its texture repeat, in [0, 1), negative coordinates wrapped.</summary>
    internal static float TileFraction(float world, float unitsPerRepeat)
    {
        var repeats = world / unitsPerRepeat;
        var fraction = repeats - MathF.Floor(repeats);
        return fraction is >= 0f and < 1f ? fraction : 0f;
    }

    /// <summary>
    ///     The cell-local X (east of the south-west corner) of sample <paramref name="sub" /> of pixel column
    ///     <paramref name="px" />: <c>(px + (sub + 0.5) / k) * unitsPerPixel</c>, the centre of its share of the pixel.
    /// </summary>
    internal static float SampleX(int px, int sub, int samplesPerSide, float unitsPerPixel)
    {
        return (px + (sub + 0.5f) / samplesPerSide) * unitsPerPixel;
    }

    /// <summary>
    ///     The cell-local Y (north of the south-west corner) of sample <paramref name="sub" /> of pixel row
    ///     <paramref name="py" />, row 0 the north edge.
    /// </summary>
    internal static float SampleY(int py, int sub, int samplesPerSide, float unitsPerPixel, float cellWorldSize)
    {
        return cellWorldSize - (py + (sub + 0.5f) / samplesPerSide) * unitsPerPixel;
    }

    /// <summary>
    ///     The texture pyramid level for one sample's footprint
    ///     (<see cref="LandscapeTexturePalette.MipLevelForFootprint" />).
    /// </summary>
    internal static int MipLevel(float unitsPerSample, float unitsPerRepeat)
    {
        return LandscapeTexturePalette.MipLevelForFootprint(
            unitsPerSample / unitsPerRepeat * LandscapeTexturePalette.TileSize);
    }

    /// <summary>
    ///     Merges the layer weights of a drawn triangle's three vertices (south-origin indices from
    ///     <see cref="DrawnTerrainSurface.TryLocate" />) into <paramref name="combined" />, each vertex's weights times its
    ///     barycentric weight, one entry per FormID; returns the entry count. <paramref name="table" /> holds
    ///     <see cref="DrawnTerrainSurface.Edge" /> squared vertices, row 0 the north edge
    ///     (<see cref="DrawnTerrainSurface.NorthOriginIndex" />). Entries past the array's length are dropped.
    /// </summary>
    internal static int AccumulateLayerWeights(CellLayerWeightTable table, DrawnTerrainSurface surface,
        int i0, int i1, int i2, float b0, float b1, float b2, LayerWeight[] combined)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(surface);
        if (table.GridSize != surface.Edge)
        {
            throw new ArgumentException(
                $"The weight table's grid ({table.GridSize}) is not the drawn grid ({surface.Edge}).", nameof(table));
        }

        var count = 0;
        AccumulateVertex(ref table.Vertices[surface.NorthOriginIndex(i0)], b0, combined, ref count);
        AccumulateVertex(ref table.Vertices[surface.NorthOriginIndex(i1)], b1, combined, ref count);
        AccumulateVertex(ref table.Vertices[surface.NorthOriginIndex(i2)], b2, combined, ref count);
        return count;
    }

    /// <summary>
    ///     One sample's colour: <paramref name="albedo" /> times the vertex colour on the drawn triangle (when
    ///     <paramref name="vertexColors" /> and the record has VCLR at the drawn grid) times
    ///     <paramref name="light" />'s factor for the drawn normal (none when null), clamped to [0, 1] for the 8-bit tile.
    ///     False where the drawn heights give no normal (a non-finite vertex).
    /// </summary>
    internal static bool TryShade(Vector3 albedo, DrawnTerrainSurface surface, in DrawnTerrainHeights heights,
        float localX, float localY, bool vertexColors, MapGroundLight? light, out Vector3 rgb)
    {
        rgb = Vector3.Zero;
        var color = albedo;
        if (vertexColors && surface.TryVertexColorAt(localX, localY, out var vertexColor))
        {
            color *= vertexColor;
        }

        if (light is not null)
        {
            if (!heights.TryNormalAt(localX, localY, out var normal))
            {
                return false;
            }

            color *= light.ShadeAt(normal);
        }

        rgb = Vector3.Clamp(color, Vector3.Zero, Vector3.One);
        return true;
    }

    /// <summary>
    ///     Fills <paramref name="rgba" /> (<paramref name="pixelsPerCell" /> squared, row 0 north, premultiplied) with
    ///     the cell's ground: per pixel the mean of its samples, each <paramref name="albedo" /> then
    ///     <see cref="TryShade" />; unresolved samples count as transparent and are passed to
    ///     <paramref name="reportUnresolved" />. <paramref name="cellOriginX" />, <paramref name="cellOriginY" /> are the
    ///     cell's south-west corner in world units, for the texture's world-space tiling.
    /// </summary>
    internal static void Fill<TAlbedo>(Span<byte> rgba, int pixelsPerCell, DrawnTerrainSurface surface,
        in DrawnTerrainHeights heights, float cellOriginX, float cellOriginY, bool vertexColors,
        MapGroundLight? light, ref TAlbedo albedo, Action<uint>? reportUnresolved)
        where TAlbedo : struct, IDrawnGroundAlbedo
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (rgba.Length < pixelsPerCell * pixelsPerCell * 4)
        {
            throw new ArgumentException("The tile is smaller than pixelsPerCell squared.", nameof(rgba));
        }

        var k = SamplesPerSide(surface.Edge, pixelsPerCell);
        var cellWorldSize = surface.CellWorldSize;
        var unitsPerPixel = cellWorldSize / pixelsPerCell;
        var unitsPerRepeat = UnitsPerTextureRepeat(surface.Topology, cellWorldSize);
        var mipLevel = MipLevel(unitsPerPixel / k, unitsPerRepeat);
        var inverseSamples = 1f / (k * k);
        for (var py = 0; py < pixelsPerCell; py++)
        {
            for (var px = 0; px < pixelsPerCell; px++)
            {
                var sum = Vector3.Zero;
                var resolved = 0;
                for (var sy = 0; sy < k; sy++)
                {
                    var y = SampleY(py, sy, k, unitsPerPixel, cellWorldSize);
                    var tileV = TileFraction(cellOriginY + y, unitsPerRepeat);
                    for (var sx = 0; sx < k; sx++)
                    {
                        var x = SampleX(px, sx, k, unitsPerPixel);
                        var tileU = TileFraction(cellOriginX + x, unitsPerRepeat);
                        if (!albedo.TryAlbedo(x, y, tileU, tileV, mipLevel, out var sampleAlbedo, out var unresolved))
                        {
                            if (unresolved is { } formId)
                            {
                                reportUnresolved?.Invoke(formId);
                            }

                            continue;
                        }

                        if (TryShade(sampleAlbedo, surface, heights, x, y, vertexColors, light, out var rgb))
                        {
                            sum += rgb;
                            resolved++;
                        }
                    }
                }

                var mean = sum * inverseSamples;
                var offset = (py * pixelsPerCell + px) * 4;
                rgba[offset] = ToByte(mean.X);
                rgba[offset + 1] = ToByte(mean.Y);
                rgba[offset + 2] = ToByte(mean.Z);
                rgba[offset + 3] = ToByte(resolved * inverseSamples);
            }
        }
    }

    private static void AccumulateVertex(ref VertexWeights vertex, float barycentric, LayerWeight[] combined,
        ref int count)
    {
        if (barycentric <= 0f || vertex.Count == 0)
        {
            return;
        }

        var entries = vertex.Count;
        AccumulateOne(vertex.E0, barycentric, combined, ref count);
        if (entries > 1)
        {
            AccumulateOne(vertex.E1, barycentric, combined, ref count);
        }

        if (entries > 2)
        {
            AccumulateOne(vertex.E2, barycentric, combined, ref count);
        }

        if (entries > 3)
        {
            AccumulateOne(vertex.E3, barycentric, combined, ref count);
        }

        if (entries > 4 && vertex.Overflow is { } overflow)
        {
            var extra = Math.Min(entries - 4, overflow.Length);
            for (var i = 0; i < extra; i++)
            {
                AccumulateOne(overflow[i], barycentric, combined, ref count);
            }
        }
    }

    private static void AccumulateOne(LayerWeight entry, float barycentric, LayerWeight[] combined, ref int count)
    {
        var weight = entry.Weight * barycentric;
        if (weight <= 0f)
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            if (combined[i].FormId == entry.FormId)
            {
                combined[i] = new LayerWeight(entry.FormId, combined[i].Weight + weight);
                return;
            }
        }

        if (count < combined.Length)
        {
            combined[count++] = new LayerWeight(entry.FormId, weight);
        }
    }

    private static byte ToByte(float value01)
    {
        return (byte)Math.Clamp(MathF.Round(value01 * 255f), 0f, 255f);
    }
}
