namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>
///     One place a game keeps its program and its data, as seen from a folder a user opens: the program's path from
///     that folder, its format, and either the game's master (plugin games) or its classic data root.
/// </summary>
/// <param name="Game">The game the layout belongs to.</param>
/// <param name="Platform">The platform the program proves.</param>
/// <param name="ExecutablePath">The program's engine-relative path (<c>\</c>-separated) from the opened folder.</param>
/// <param name="Format">The program's format magic.</param>
/// <param name="RootPath">A classic game's data root from the opened folder; "" for the folder itself.</param>
/// <param name="MasterPath">A plugin game's master from the opened folder; null for a classic game.</param>
internal sealed record GameLayout(
    BethesdaGame Game,
    GameSourcePlatform Platform,
    string ExecutablePath,
    ExecutableFormat Format,
    string RootPath,
    string? MasterPath)
{
    /// <summary>True for a classic game: its data root is confirmed by the profile's install markers.</summary>
    internal bool IsClassic => MasterPath is null;

    /// <summary>The program's file name (the last segment of <see cref="ExecutablePath" />).</summary>
    internal string ExecutableName => ExecutablePath[(ExecutablePath.LastIndexOf('\\') + 1)..];
}
