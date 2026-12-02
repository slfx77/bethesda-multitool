using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     The Terrain Textures layer's pixels for a Morrowind cell, as the 3D view draws it
///     (<see cref="MorrowindLandSquareMesh" />): each sample takes its 512-unit texture square's base texture and, where
///     the square has a partner, blends toward it by the decal alpha Morrowind.exe gives that point
///     (<see cref="MorrowindLandTexturing.SampleAlpha" />, the vertex alphas across the triangle drawn there), then the
///     65-grid vertex colour and the map's light on the same triangles (<see cref="DrawnGroundSampling" />). A texture
///     repeats once per square, as the square mesh's 0-to-1 UVs do.
/// </summary>
internal static class WorldMapMorrowindSquareBlitter
{
    /// <summary>
    ///     The grid lookup a Morrowind single-cell view blends with: the engine never draws a cell without its loaded
    ///     neighbours, so the detail view takes the same north, west and north-west neighbours the overview does.
    ///     Null for every other game (<see cref="TerrainSurfaceTopology.ForGame" /> of the cache's game), whose detail
    ///     view keeps its single-cell render.
    /// </summary>
    internal static IReadOnlyDictionary<(int gx, int gy), CellRecord>? NeighbourIndex(
        WorldRenderCache? cache, IEnumerable<CellRecord> cells)
    {
        if (TerrainSurfaceTopology.ForGame(cache?.Game ?? BethesdaGame.Unknown) !=
            TerrainTriangleTopology.MorrowindTextureSquares)
        {
            return null;
        }

        var index = new Dictionary<(int gx, int gy), CellRecord>();
        foreach (var cell in cells)
        {
            if (cell.GridX is int gx && cell.GridY is int gy)
            {
                index[(gx, gy)] = cell; // the last cell of a grid, as the overview's index keeps
            }
        }

        return index;
    }

    /// <summary>
    ///     Fills <paramref name="rgba" /> (<paramref name="pixelsPerCell" /> squared, row 0 north, premultiplied) for the
    ///     cell whose south-west corner is at <paramref name="cellOriginX" />, <paramref name="cellOriginY" />, sampling at
    ///     pixel centres on <paramref name="surface" /> (the 65 grid), k x k samples a pixel below 64 pixels a cell
    ///     (anti-aliasing). A square whose texture does not resolve is left transparent and reported.
    /// </summary>
    internal static void Blit(
        byte[] rgba,
        int pixelsPerCell,
        MorrowindLandTexturing texturing,
        LandscapeTexturePalette palette,
        DrawnTerrainSurface surface,
        in DrawnTerrainHeights heights,
        float cellOriginX,
        float cellOriginY,
        bool vertexColors,
        MapGroundLight? light,
        Action<uint>? reportUnresolved)
    {
        var albedo = new SquareAlbedo(texturing, palette, surface.CellWorldSize);
        DrawnGroundSampling.Fill(rgba, pixelsPerCell, surface, heights, cellOriginX, cellOriginY, vertexColors, light,
            ref albedo, reportUnresolved);
    }

    /// <summary>
    ///     One sample's diffuse: <c>lerp(base, decal, alpha)</c>, the colour Morrowind's land draw takes before the lit
    ///     vertex colour multiplies it (morrowind-engine.md, "Morrowind land texture blending", 0x418779, 0x6bb200).
    /// </summary>
    private readonly struct SquareAlbedo : IDrawnGroundAlbedo
    {
        private readonly LandscapeTexturePalette _palette;
        private readonly float _quadUnits;
        private readonly float _squareUnits;
        private readonly MorrowindLandTexturing _texturing;

        internal SquareAlbedo(MorrowindLandTexturing texturing, LandscapeTexturePalette palette, float cellWorldSize)
        {
            _texturing = texturing;
            _palette = palette;
            _squareUnits = cellWorldSize / MorrowindLandTexturing.SquaresPerEdge;
            _quadUnits = _squareUnits / MorrowindLandTexturing.SquareQuads;
        }

        public bool TryAlbedo(float localX, float localY, float tileU, float tileV, int mipLevel, out Vector3 albedo,
            out uint? unresolvedFormId)
        {
            const int last = MorrowindLandTexturing.SquaresPerEdge - 1;
            albedo = Vector3.Zero;
            var sx = Math.Clamp((int)(localX / _squareUnits), 0, last);
            var sy = Math.Clamp((int)(localY / _squareUnits), 0, last);
            var square = sy * MorrowindLandTexturing.SquaresPerEdge + sx;
            var baseId = _texturing.BaseOf(square);
            if (WorldMapTextureBlitter.SampleLayer(_palette, baseId, tileU, tileV, mipLevel) is not { } baseColor)
            {
                unresolvedFormId = baseId;
                return false;
            }

            albedo = WorldMapTextureBlitter.ToVector(baseColor);
            unresolvedFormId = null;
            if (!_texturing.TryGetPartner(square, out var partner))
            {
                return true;
            }

            var u = (localX - sx * _squareUnits) / _quadUnits;
            var v = (localY - sy * _squareUnits) / _quadUnits;
            var alpha = _texturing.SampleAlpha(square, u, v);
            if (alpha <= 0f)
            {
                return true;
            }

            if (WorldMapTextureBlitter.SampleLayer(_palette, partner, tileU, tileV, mipLevel) is not { } decal)
            {
                albedo = Vector3.Zero;
                unresolvedFormId = partner;
                return false;
            }

            albedo = Vector3.Lerp(albedo, WorldMapTextureBlitter.ToVector(decal), alpha);
            return true;
        }
    }
}
