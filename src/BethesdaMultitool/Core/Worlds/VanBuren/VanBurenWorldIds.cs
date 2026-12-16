using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The ids of the Van Buren world catalog.</summary>
internal static class VanBurenWorldIds
{
    /// <summary>What every level's id opens with.</summary>
    public const string LevelPrefix = "van-buren/level/";

    /// <summary>What every placed object's model key opens with.</summary>
    public const string ObjectPrefix = "van-buren/object/";

    /// <summary>The levels of the demo's own journey.</summary>
    public const string LevelGroup = "van-buren/levels";

    /// <summary>The developers' test levels.</summary>
    public const string TestGroup = "van-buren/test-levels";

    /// <summary>Scenes that no map file names.</summary>
    public const string SceneGroup = "van-buren/scenes";

    /// <summary>The id of a level.</summary>
    /// <param name="stem">The name its map, scene and walk grid share, for example <c>03_Tutorial_Junktown</c>.</param>
    /// <returns>The id, in lower case.</returns>
    public static string Level(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return LevelPrefix + stem.ToLowerInvariant();
    }

    /// <summary>
    ///     The key of an object's model in one level; the light of the level is in its colors, and so are the placed
    ///     lights for one that they reach, which therefore has a model of its own.
    /// </summary>
    /// <param name="stem">The level's name.</param>
    /// <param name="model">Its <see cref="VanBurenWorldPlacedModel.Key" />, for example <c>CrittersCow.CRT</c>.</param>
    /// <param name="entity">Its place in the map's list, for one that a placed light reaches.</param>
    /// <returns>The key, in lower case.</returns>
    public static string Object(string stem, string model, int? entity = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var key = ObjectPrefix + stem.ToLowerInvariant() + "/" + model.ToLowerInvariant();
        return entity is { } index ? key + "/" + index.ToString(CultureInfo.InvariantCulture) : key;
    }

    /// <summary>Takes a model key apart.</summary>
    /// <param name="key">The key: a level's id, or one of <see cref="Object" />'s.</param>
    /// <param name="level">The level's id.</param>
    /// <param name="model">The object's key in the install, or null for the level's own geometry.</param>
    /// <param name="entity">The object's place in the map's list, or null for one that no placed light reaches.</param>
    /// <returns>Whether the key has one of the two forms.</returns>
    public static bool TryModelKey(string key, out string level, out string? model, out int? entity)
    {
        ArgumentNullException.ThrowIfNull(key);
        level = key;
        model = null;
        entity = null;
        if (key.StartsWith(LevelPrefix, StringComparison.Ordinal))
        {
            return true;
        }

        var split = key.IndexOf('/', Math.Min(ObjectPrefix.Length, key.Length));
        if (!key.StartsWith(ObjectPrefix, StringComparison.Ordinal) || split < 0)
        {
            return false;
        }

        level = LevelPrefix + key[ObjectPrefix.Length..split];
        model = key[(split + 1)..];
        var place = model.LastIndexOf('/');
        if (place >= 0)
        {
            if (!int.TryParse(model.AsSpan(place + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                return false;
            }

            entity = index;
            model = model[..place];
        }

        return model.Length > 0;
    }
}
