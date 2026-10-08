namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     A generated city or wilderness window in the form every existing Arena consumer takes: the
///     planes <see cref="ArenaSceneAssembler.Assemble" /> builds a mesh from (and the 2D level source
///     and the map renderer draw), the world kind that picks the raised-platform tables, and the
///     .INF the game textures it with. A parsed .MIF level reaches the same consumers through
///     <see cref="ArenaLevelPlanes.FromMifLevel" />; nothing about a generated level needs a second
///     path.
/// </summary>
/// <param name="Name">A label (the location name, plus the window for the wilderness).</param>
/// <param name="Kind"><see cref="ArenaMapKind.City" /> or <see cref="ArenaMapKind.Wilderness" />.</param>
/// <param name="Planes">The planes, file convention (FLOR without the frame addend).</param>
/// <param name="InfName">The .INF the game chose for the location's climate and weather (upper case).</param>
internal sealed record ArenaGeneratedLevel(string Name, ArenaMapKind Kind, ArenaLevelPlanes Planes, string InfName)
{
    /// <summary>
    ///     The texture index the level resolves through: the chosen .INF, read through the install's
    ///     library (pass <see cref="InfName" /> as the override, which is how a caller chooses an .INF
    ///     for a parsed level too). Null when the install lacks it.
    /// </summary>
    public ArenaInfVoxelTextures? ResolveTextures(ArenaLevelLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return library.ResolveTextures(null, Kind, InfName, out _);
    }
}
