using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>
///     The images the Arena 2D map colors average (<see cref="ArenaMapTextureColors" />), as RGBA after their palette: the
///     image a voxel-texture slot draws with and frame 0 of a chasm surface. The production source is
///     <see cref="ArenaLibraryMapTextures" />, an install's <see cref="ArenaLevelLibrary" />; a test passes images of known
///     colors.
/// </summary>
internal interface IArenaMapTextureSource
{
    /// <summary>The image a voxel-texture slot draws with in the 3D view.</summary>
    /// <param name="slot">The slot: a file and, for a .SET, its tile.</param>
    /// <returns>The RGBA image, or null when the slot does not resolve.</returns>
    DecodedTexture? ResolveSlot(ArenaVoxelTextureSlot slot);

    /// <summary>
    ///     Frame 0 of a chasm surface (<see cref="ArenaMapTextureColors.WaterSurfaceName" />,
    ///     <see cref="ArenaMapTextureColors.LavaSurfaceName" />).
    /// </summary>
    /// <param name="fileName">The surface file.</param>
    /// <returns>The RGBA frame, or null when the file does not resolve.</returns>
    DecodedTexture? ResolveSurface(string fileName);
}
