using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     Resolves each .INF a scene's levels name once, through the scene's companion store: the name a level resolves
///     through is <see cref="ArenaLevelLibrary.InfFileName" />'s (the level's INFO, else the world's default), the rule the
///     3D pane and <c>classic level export</c> apply; the bytes are deciphered by content (<see cref="ArenaSceneInf.CipherRule" />)
///     and parsed by <see cref="ArenaInfFile" /> into the index <see cref="ArenaInfVoxelTextures" /> builds.
/// </summary>
internal sealed class ArenaSceneInfs
{
    private readonly Dictionary<string, ArenaSceneInf> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ArenaSceneInf> _order = [];
    private readonly XnGineCompanionFiles _store;

    /// <summary>Creates the resolver over the scene's companion store.</summary>
    /// <param name="store">The scene's store.</param>
    public ArenaSceneInfs(XnGineCompanionFiles store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>Every .INF asked for so far, in first-use order.</summary>
    public IReadOnlyList<ArenaSceneInf> Resolved => _order;

    /// <summary>Resolves the .INF a level is textured through, once per name.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The resolution.</returns>
    public ArenaSceneInf Resolve(ArenaSceneLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var name = ArenaLevelLibrary.InfFileName(level.InfoName, level.Kind, null);
        if (!_byName.TryGetValue(name, out var inf))
        {
            inf = Load(name);
            _byName.Add(name, inf);
            _order.Add(inf);
        }

        return inf;
    }

    private ArenaSceneInf Load(string name)
    {
        var file = _store.TryRead(name, out var reason);
        if (file is null)
        {
            return new ArenaSceneInf(name, null, null, ArenaSceneInf.EmptyTextures(), null, reason);
        }

        var encrypted = ArenaInfFile.IsProbablyEncrypted(file.Bytes);
        try
        {
            var inf = ArenaInfFile.Parse(file.Bytes, name, encrypted);
            return new ArenaSceneInf(name, file, inf, ArenaInfVoxelTextures.FromInf(inf), encrypted, null);
        }
        catch (InvalidDataException error)
        {
            return new ArenaSceneInf(name, file, null, ArenaSceneInf.EmptyTextures(), encrypted,
                string.Create(CultureInfo.InvariantCulture, $"{file.FileName} does not parse as an .INF: {error.Message}"));
        }
    }
}
