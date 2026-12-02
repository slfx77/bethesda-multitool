using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     Morrowind's exterior sea as the 2D map draws it (map-3.md section 5; owner decisions of December 2). The game
///     draws one plane at the world's sea height (Z -1, 0x51ba20) after the land with LESSEQUAL, so the sea shows
///     wherever the drawn ground is at or below it, and it reads no CELL or LAND record, so it continues past the last
///     cells (morrowind-engine.md, "Morrowind exterior sea"). Its colour is frame 00 of the water animation
///     (<c>textures\water\water00</c>, the texture 0x51e240 loads first with "%s00.TGA"; which frame the flip
///     controller shows first is not read; the map is a still, so it shows that one) at the tile
///     lattice's texture coordinate (<see cref="MorrowindSeaLattice" />, 0x51e240) with BMT's fixed map anchor, cell
///     (0, 0) (<see cref="MorrowindSeaLattice.MapAnchorCellX" />: the game anchors at the player's cell, which a static
///     map has none of, and a fixed anchor keeps the pattern still while panning), times the plane's light, blended at
///     Morrowind.ini [Water] World Alpha (0x421100; owner decision 1). The game builds the 3 x 3 cells around the
///     player; drawing the sea across the whole map is the draw-distance increase BMT allows. Where no land is drawn
///     the game shows its frame clear through the sea (the fog colour, not read): the map's own background stands in.
///     <para>
///         Not applied, as in the 3D view: the ini's SurfaceTexture and SurfaceFrameCount (BMT loads water00 by its
///         shipped name). The game's texture filter is not read: a sample reads the frame bilinearly at the mip level
///         its footprint calls for, as a GPU's mip selection does, which is anti-aliasing and not a look of its own.
///     </para>
/// </summary>
internal sealed class MorrowindSeaSurface
{
    /// <summary>Vertices along a Morrowind LAND edge (65): the native grid the sea's shoreline is sampled against.</summary>
    internal const int LandEdge = Tes3LandDraft.Size;

    private readonly DecodedTexture _frame;

    private MorrowindSeaSurface(MorrowindSeaLattice lattice, DecodedTexture frame, float seaHeight, float worldAlpha)
    {
        Lattice = lattice;
        _frame = frame;
        SeaHeight = seaHeight;
        WorldAlpha = worldAlpha;
    }

    /// <summary>The tile lattice the frame is laid on (1228 world units a repeat with the shipped ini).</summary>
    internal MorrowindSeaLattice Lattice { get; }

    /// <summary>The sea plane's height (the world's <see cref="WorldWaterSelection.SeaHeight" />, -1).</summary>
    internal float SeaHeight { get; }

    /// <summary>Morrowind.ini [Water] World Alpha (0.75 shipped), the material alpha the sea blends at.</summary>
    internal float WorldAlpha { get; }

    /// <summary>
    ///     The sea of a world from the install's [Water] settings, the decoded frame 00 and the world's sea height; null
    ///     with <paramref name="reason" /> when one is missing or the settings build no tile.
    /// </summary>
    internal static MorrowindSeaSurface? TryCreate(MorrowindWaterSettings? settings, DecodedTexture? frame,
        float? seaHeight, out string? reason)
    {
        if (settings is null)
        {
            reason = "Morrowind sea not drawn: no Morrowind.ini [Water] settings were read.";
            return null;
        }

        if (seaHeight is not { } height || !float.IsFinite(height))
        {
            reason = "Morrowind sea not drawn: this worldspace has no exterior sea.";
            return null;
        }

        if (frame is null || frame.MipLevels.Count == 0 || !HasPixels(frame.MipLevels[0]))
        {
            reason = $"Morrowind sea not drawn: {LegacyWaterAnimation.FramePath(0)} was not found in the loaded " +
                     "archives.";
            return null;
        }

        if (MorrowindSeaLattice.TryCreate(settings, frame.Width) is not { } lattice)
        {
            reason = "Morrowind sea not drawn: the [Water] SurfaceTileCount and TileTextureDivisor build no sea tile.";
            return null;
        }

        reason = null;
        return new MorrowindSeaSurface(lattice, frame, height, settings.WorldAlpha);
    }

    /// <summary>
    ///     The frame's texel (RGB and alpha, 0 to 1) at <paramref name="world" /> for a sample spanning
    ///     <paramref name="unitsPerSample" /> world units: the lattice UV with the map anchor, wrap addressing, texel
    ///     centres at (i + 0.5) / size, bilinear at the footprint's mip level.
    /// </summary>
    internal Vector4 TexelAt(Vector2 world, float unitsPerSample)
    {
        var uv = Lattice.Uv(world, MorrowindSeaLattice.MapAnchorCellX, MorrowindSeaLattice.MapAnchorCellY);
        return SampleWrapped(_frame.MipLevels[MipLevelFor(unitsPerSample)], uv.X, uv.Y);
    }

    /// <summary>
    ///     The sea over one sample: <see cref="ZenithWater.Morrowind" /> with the frame texel at
    ///     <paramref name="world" />, the plane's light (<see cref="ZenithWater.MorrowindPlaneLight" />) and
    ///     <see cref="WorldAlpha" />.
    /// </summary>
    internal ZenithWaterPixel Shade(Vector2 world, float unitsPerSample, Vector3 planeLight)
    {
        var texel = TexelAt(world, unitsPerSample);
        return ZenithWater.Morrowind(new Vector3(texel.X, texel.Y, texel.Z), texel.W, planeLight, WorldAlpha);
    }

    // The largest stored level whose texel is no wider than the sample: floor(log2(mip-0 texels a sample spans)).
    private int MipLevelFor(float unitsPerSample)
    {
        var texels = unitsPerSample / Lattice.TexturePeriod * _frame.Width;
        var level = texels > 1f && float.IsFinite(texels) ? (int)MathF.Floor(MathF.Log2(texels)) : 0;
        for (var candidate = Math.Min(level, _frame.MipLevels.Count - 1); candidate > 0; candidate--)
        {
            if (HasPixels(_frame.MipLevels[candidate]))
            {
                return candidate;
            }
        }

        return 0;
    }

    private static Vector4 SampleWrapped(DecodedTextureMipLevel mip, float u, float v)
    {
        // v = 0 addresses the first stored row, as the tile quad (0x51d470) hands the coordinate to the texture unit.
        var x = u * mip.Width - 0.5f;
        var y = v * mip.Height - 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var south = Vector4.Lerp(Texel(mip, x0, y0), Texel(mip, x0 + 1, y0), fx);
        var north = Vector4.Lerp(Texel(mip, x0, y0 + 1), Texel(mip, x0 + 1, y0 + 1), fx);
        return Vector4.Lerp(south, north, fy);
    }

    private static Vector4 Texel(DecodedTextureMipLevel mip, int x, int y)
    {
        var column = Wrap(x, mip.Width);
        var row = Wrap(y, mip.Height);
        var offset = (row * mip.Width + column) * 4;
        var pixels = mip.Pixels;
        return new Vector4(pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]) / 255f;
    }

    private static int Wrap(int value, int size)
    {
        var wrapped = value % size;
        return wrapped < 0 ? wrapped + size : wrapped;
    }

    private static bool HasPixels(DecodedTextureMipLevel mip)
    {
        return mip.Width > 0 && mip.Height > 0 && mip.Pixels.Length >= mip.Width * mip.Height * 4;
    }
}
