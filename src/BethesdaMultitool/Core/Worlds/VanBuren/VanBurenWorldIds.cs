namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The ids of the Van Buren world catalog.</summary>
internal static class VanBurenWorldIds
{
    /// <summary>What every level's id opens with.</summary>
    public const string LevelPrefix = "van-buren/level/";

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
}
