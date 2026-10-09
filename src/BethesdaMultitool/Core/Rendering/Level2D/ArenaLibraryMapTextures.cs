using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>
///     The production <see cref="IArenaMapTextureSource" />: an install's <see cref="ArenaLevelLibrary" />, loose files first
///     and then GLOBAL.BSA, the slot images through <see cref="ArenaLevelLibrary.ResolveDecoded" /> (the decode the 3D pane
///     and the scene readers draw with: PAL.COL, or the file's own embedded palette) and the chasm surfaces through
///     <see cref="ArenaLevelLibrary.ResolveRawFrame" />. A file that fails to read or decode resolves to nothing, so one
///     damaged image costs its voxels their texture color, not the map.
/// </summary>
internal sealed class ArenaLibraryMapTextures : IArenaMapTextureSource
{
    private readonly ArenaLevelLibrary _library;

    /// <summary>Wraps a library, which the caller keeps open while the map is drawn and then disposes.</summary>
    /// <param name="library">The install's library.</param>
    public ArenaLibraryMapTextures(ArenaLevelLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
    }

    /// <inheritdoc />
    public DecodedTexture? ResolveSlot(ArenaVoxelTextureSlot slot)
    {
        try
        {
            return _library.ResolveDecoded(slot.FileName, slot.SetIndex);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public DecodedTexture? ResolveSurface(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        try
        {
            return _library.ResolveRawFrame(fileName, ArenaMapTextureColors.SurfaceFrameWidth,
                ArenaMapTextureColors.SurfaceFrameHeight, 0);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return null;
        }
    }
}
