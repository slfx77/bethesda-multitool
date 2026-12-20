namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>What a user opened: a file, a folder, a program or a disc image.</summary>
internal enum GameSourceInput
{
    /// <summary>A file that is neither a program nor a disc image (a file inside a classic install).</summary>
    File,

    /// <summary>A folder.</summary>
    Folder,

    /// <summary>A file whose first bytes are a program format (<see cref="ExecutableFormat" />).</summary>
    Executable,

    /// <summary>A disc image.</summary>
    DiscImage
}

/// <summary>What an opened path turned out to be.</summary>
internal enum GameSourceKind
{
    /// <summary>A game install: a classic root, or a plugin game's data folder with its master.</summary>
    Install,

    /// <summary>A disc image that is the install (BoS, Oblivion PSP, the Arena CD), opened as today.</summary>
    DiscInstall,

    /// <summary>A disc image holding a game whose readers need an installed folder.</summary>
    DiscImage,

    /// <summary>Plugins without one recognized master: today's choice (one plugin: it; several: none).</summary>
    Plugins,

    /// <summary>Two or more games where one was expected.</summary>
    SeveralGames,

    /// <summary>Nothing placed; <see cref="GameSourceResolution.LookedFor" /> says what was looked for.</summary>
    Unknown,

    /// <summary>A directly opened save; its game is known after the save reader succeeds.</summary>
    Save
}

/// <summary>
///     The answer for one opened path: what it is, which game and platform, and where the install, data and primary
///     record source are. Field use per kind: Install (classic): <see cref="InstallRoot" /> and
///     <see cref="PrimaryPath" /> are the root; Install (plugin): <see cref="DataDirectory" /> is the master's folder,
///     <see cref="PrimaryPath" /> the master, <see cref="RecordCandidates" /> the folder's plugins and
///     <see cref="InstallRoot" /> the folder holding the program that proves the platform, or null; DiscInstall and
///     DiscImage: <see cref="Game" /> and <see cref="Platform" />; Plugins: <see cref="DataDirectory" />,
///     <see cref="RecordCandidates" /> and the sole plugin as <see cref="PrimaryPath" />, or null; SeveralGames:
///     <see cref="FoundGames" />, with the candidates and their folder when the games were found among plugins;
///     Save: <see cref="PrimaryPath" /> is the file to read; Unknown: <see cref="LookedFor" /> (engine-relative names,
///     never localized).
/// </summary>
/// <param name="Input">What was opened.</param>
/// <param name="Kind">What it turned out to be.</param>
/// <param name="SourcePath">The opened path.</param>
/// <param name="Game">The game, or <see cref="BethesdaGame.Unknown" /> where none applies.</param>
/// <param name="Platform">The confirmed platform or runtime, or <see cref="GameSourcePlatform.Unknown" />.</param>
/// <param name="InstallRoot">The install folder, or null.</param>
/// <param name="DataDirectory">The folder of the plugins, or null.</param>
/// <param name="PrimaryPath">The record source to load first, or null.</param>
/// <param name="RecordCandidates">The plugins beside the primary, sorted.</param>
/// <param name="FoundGames">The games found where one was expected, in table order.</param>
/// <param name="LookedFor">What an unplaced program's data was looked for as.</param>
internal sealed record GameSourceResolution(
    GameSourceInput Input,
    GameSourceKind Kind,
    string SourcePath,
    BethesdaGame Game,
    GameSourcePlatform Platform,
    string? InstallRoot,
    string? DataDirectory,
    string? PrimaryPath,
    IReadOnlyList<string> RecordCandidates,
    IReadOnlyList<BethesdaGame> FoundGames,
    IReadOnlyList<string> LookedFor)
{
    /// <summary>The Remastered save wrapper distinguishes this edition of Oblivion.</summary>
    internal bool IsOblivionRemastered { get; init; }
}
