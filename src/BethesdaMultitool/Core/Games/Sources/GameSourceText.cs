using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>
///     The visible texts of a <see cref="GameSourceResolution" />: one line naming what was found, or one sentence for
///     an input that opens as no game. Every text is an <c>OpenSource_*</c> resource; the names of games and platforms
///     are resources too (<see cref="GameKey(BethesdaGame)" />, <see cref="PlatformKey" />), and what was looked for stays the
///     engine's own spelling.
/// </summary>
internal static class GameSourceText
{
    /// <summary>
    ///     The one line naming what was found, or null when the kind has none (Plugins, SeveralGames, DiscImage,
    ///     Unknown).
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The line, or null.</returns>
    internal static string? FoundLine(GameSourceResolution resolution, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(catalog);
        var game = catalog.GetString(GameKey(resolution));
        var hasPlatform = resolution.Platform != GameSourcePlatform.Unknown;
        switch (resolution.Kind)
        {
            case GameSourceKind.Install when resolution.InstallRoot is { } root:
                return hasPlatform
                    ? catalog.Format("OpenSource_FoundInstall", game,
                        catalog.GetString(PlatformKey(resolution.Platform)), root)
                    : catalog.Format("OpenSource_FoundInstallNoPlatform", game, root);
            case GameSourceKind.Install:
                return catalog.Format("OpenSource_FoundData", game, resolution.DataDirectory);
            case GameSourceKind.DiscInstall:
                return hasPlatform
                    ? catalog.Format("OpenSource_FoundDisc", game, catalog.GetString(PlatformKey(resolution.Platform)))
                    : catalog.Format("OpenSource_FoundDiscNoPlatform", game);
            default:
                return null;
        }
    }

    /// <summary>
    ///     The one sentence for an input that opens as no game (SeveralGames, DiscImage, Unknown), or null for a placed
    ///     source and for a plain file. An Unknown image that names a game is Disk 1 of the Arena v1.04 floppy set
    ///     whose set did not open (GameSourceResolver.ResolveDiscImage): with what was looked for, the names no floppy
    ///     image beside it holds; without, its images could not be read as the installer.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The sentence, or null.</returns>
    internal static string? Sentence(GameSourceResolution resolution, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(catalog);
        switch (resolution.Kind)
        {
            case GameSourceKind.SeveralGames:
                return catalog.Format("OpenSource_SeveralGames",
                    string.Join(", ", resolution.FoundGames.Select(game => catalog.GetString(GameKey(game)))));
            case GameSourceKind.DiscImage:
                return catalog.Format("OpenSource_DiscNeedsFolder", catalog.GetString(GameKey(resolution.Game)));
            case GameSourceKind.Unknown:
                return resolution.Input switch
                {
                    GameSourceInput.Executable when resolution.LookedFor.Count > 0 =>
                        catalog.Format("OpenSource_NoGameBesideProgram", ProgramName(resolution),
                            string.Join(", ", resolution.LookedFor)),
                    GameSourceInput.Executable =>
                        catalog.Format("OpenSource_NoGameBesideProgramPlain", ProgramName(resolution)),
                    GameSourceInput.Folder => catalog.GetString("OpenSource_NoGameFolder"),
                    GameSourceInput.DiscImage when resolution.LookedFor.Count > 0 =>
                        catalog.Format("OpenSource_FloppySetIncomplete", string.Join(", ", resolution.LookedFor)),
                    GameSourceInput.DiscImage when resolution.Game != BethesdaGame.Unknown =>
                        catalog.GetString("OpenSource_FloppySetUnreadable"),
                    GameSourceInput.DiscImage => catalog.GetString("OpenSource_NoGameImage"),
                    _ => null
                };
            default:
                return null;
        }
    }

    /// <summary>The resource key of a game's display name.</summary>
    /// <param name="game">The game.</param>
    /// <returns><c>OpenSource_Game_</c> and the member's name.</returns>
    internal static string GameKey(BethesdaGame game) => "OpenSource_Game_" + game;

    /// <summary>The display name of the resolved game, including an edition when the source identifies it.</summary>
    internal static string GameKey(GameSourceResolution resolution) => resolution switch
    {
        { Game: BethesdaGame.Oblivion, IsOblivionRemastered: true } => "OpenSource_Game_OblivionRemastered",
        { Game: BethesdaGame.Skyrim, Platform: GameSourcePlatform.Pc, InstallRoot: { } root }
            when SkyrimDisplaySource.UsesSpecialEdition(root, []) => "OpenSource_Game_SkyrimSpecialEdition",
        _ => GameKey(resolution.Game)
    };

    /// <summary>The resource key of a platform's display name.</summary>
    /// <param name="platform">The platform.</param>
    /// <returns><c>OpenSource_Platform_</c> and the member's name.</returns>
    internal static string PlatformKey(GameSourcePlatform platform) => "OpenSource_Platform_" + platform;

    private static string ProgramName(GameSourceResolution resolution)
    {
        return Path.GetFileName(resolution.SourcePath);
    }
}
