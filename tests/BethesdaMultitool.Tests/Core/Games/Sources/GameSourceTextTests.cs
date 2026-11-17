using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     Which text a resolution shows, through a catalog that renders <c>key|arg0|arg1...</c> and a nested name as
///     <c>key~</c>. The near misses: a sentence shown for a placed source, a found line shown for nothing, the wrong
///     key for a missing platform or root, and a game or platform name the resource hunk does not carry.
/// </summary>
public sealed class GameSourceTextTests
{
    private const string Root = @"C:\Games\Fallout New Vegas";
    private const string Data = @"C:\Games\Fallout New Vegas\Data";

    /// <summary>An install with a platform and a root names both.</summary>
    [Fact]
    public void InstallWithPlatformAndRoot_UsesFoundInstall()
    {
        var resolution = Install(GameSourcePlatform.Pc, Root);

        Assert.Equal("OpenSource_FoundInstall|OpenSource_Game_FalloutNewVegas~|OpenSource_Platform_Pc~|" + Root,
            GameSourceText.FoundLine(resolution, new KeyCatalog()));
        Assert.Null(GameSourceText.Sentence(resolution, new KeyCatalog()));
    }

    /// <summary>An install with no proving program names no platform; one with no root names its data folder.</summary>
    [Fact]
    public void InstallWithoutPlatformOrRoot_UsesTheNarrowerLines()
    {
        Assert.Equal("OpenSource_FoundInstallNoPlatform|OpenSource_Game_FalloutNewVegas~|" + Root,
            GameSourceText.FoundLine(Install(GameSourcePlatform.Unknown, Root), new KeyCatalog()));
        Assert.Equal("OpenSource_FoundData|OpenSource_Game_FalloutNewVegas~|" + Data,
            GameSourceText.FoundLine(Install(GameSourcePlatform.Unknown, null), new KeyCatalog()));
    }

    /// <summary>A disc that is the install names its game, and its platform when one is known.</summary>
    [Fact]
    public void DiscInstall_UsesFoundDisc()
    {
        Assert.Equal("OpenSource_FoundDisc|OpenSource_Game_FalloutBrotherhoodOfSteel~|OpenSource_Platform_Xbox~",
            GameSourceText.FoundLine(Disc(GameSourceKind.DiscInstall, BethesdaGame.FalloutBrotherhoodOfSteel,
                GameSourcePlatform.Xbox), new KeyCatalog()));
        Assert.Equal("OpenSource_FoundDiscNoPlatform|OpenSource_Game_FalloutBrotherhoodOfSteel~",
            GameSourceText.FoundLine(Disc(GameSourceKind.DiscInstall, BethesdaGame.FalloutBrotherhoodOfSteel,
                GameSourcePlatform.Unknown), new KeyCatalog()));
    }

    /// <summary>Plugins without a recognized master are today's choice: no line and no sentence.</summary>
    [Fact]
    public void Plugins_ShowNeitherLineNorSentence()
    {
        var plugins = new GameSourceResolution(GameSourceInput.Folder, GameSourceKind.Plugins, Root,
            BethesdaGame.Unknown, GameSourcePlatform.Unknown, null, Root, null, [], [], []);

        Assert.Null(GameSourceText.FoundLine(plugins, new KeyCatalog()));
        Assert.Null(GameSourceText.Sentence(plugins, new KeyCatalog()));
    }

    /// <summary>A program no data confirms names what was looked for, joined by commas, or only itself.</summary>
    [Fact]
    public void UnknownProgram_SaysWhatWasLookedFor()
    {
        var fall = Unknown(GameSourceInput.Executable, Path.Combine("x", "FALL.EXE"),
            [@"ARENA2\ARCH3D.BSA", @"ARENA2\PACKED.DAT", @"ARENA2\MAPS.BSA"]);
        var notes = Unknown(GameSourceInput.Executable, Path.Combine("x", "notes.exe"), []);

        Assert.Equal(@"OpenSource_NoGameBesideProgram|FALL.EXE|ARENA2\ARCH3D.BSA, ARENA2\PACKED.DAT, ARENA2\MAPS.BSA",
            GameSourceText.Sentence(fall, new KeyCatalog()));
        Assert.Equal("OpenSource_NoGameBesideProgramPlain|notes.exe", GameSourceText.Sentence(notes, new KeyCatalog()));
        Assert.Null(GameSourceText.FoundLine(fall, new KeyCatalog()));
    }

    /// <summary>A folder, an image and a plain file that place nothing: two sentences, and none for the file.</summary>
    [Fact]
    public void UnknownFolderImageAndFile_UseTheirOwnSentence()
    {
        Assert.Equal("OpenSource_NoGameFolder~",
            GameSourceText.Sentence(Unknown(GameSourceInput.Folder, Root, []), new KeyCatalog()));
        Assert.Equal("OpenSource_NoGameImage~",
            GameSourceText.Sentence(Unknown(GameSourceInput.DiscImage, @"C:\x\a.iso", []), new KeyCatalog()));
        Assert.Null(GameSourceText.Sentence(Unknown(GameSourceInput.File, @"C:\x\a.bin", []), new KeyCatalog()));
    }

    /// <summary>Several games are listed by name; a disc whose readers need a folder names its game.</summary>
    [Fact]
    public void SeveralGamesAndDiscImage_NameTheGames()
    {
        var several = new GameSourceResolution(GameSourceInput.Folder, GameSourceKind.SeveralGames, Root,
            BethesdaGame.Unknown, GameSourcePlatform.Unknown, null, Data, null, [],
            [BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas], []);

        Assert.Equal("OpenSource_SeveralGames|OpenSource_Game_Fallout3~, OpenSource_Game_FalloutNewVegas~",
            GameSourceText.Sentence(several, new KeyCatalog()));
        Assert.Equal("OpenSource_DiscNeedsFolder|OpenSource_Game_Daggerfall~",
            GameSourceText.Sentence(Disc(GameSourceKind.DiscImage, BethesdaGame.Daggerfall,
                GameSourcePlatform.Unknown), new KeyCatalog()));
        Assert.Null(GameSourceText.FoundLine(several, new KeyCatalog()));
    }

    /// <summary>
    ///     The English catalog carries every name a resolution can show and renders the found line as the CLI prints
    ///     it. Fails until the package's resource hunk is applied: a missing key renders as the key itself.
    /// </summary>
    [Fact]
    public void EnglishCatalog_CarriesEveryGameAndPlatformName()
    {
        var english = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        foreach (var game in Enum.GetValues<BethesdaGame>().Where(value => value != BethesdaGame.Unknown))
        {
            Assert.NotEqual(GameSourceText.GameKey(game), english.GetString(GameSourceText.GameKey(game)));
        }

        foreach (var platform in Enum.GetValues<GameSourcePlatform>()
                     .Where(value => value != GameSourcePlatform.Unknown))
        {
            var key = GameSourceText.PlatformKey(platform);
            Assert.NotEqual(key, english.GetString(key));
        }

        Assert.Equal(@"Fallout: New Vegas (PC), install at " + Root,
            GameSourceText.FoundLine(Install(GameSourcePlatform.Pc, Root), english));
    }

    private static GameSourceResolution Install(GameSourcePlatform platform, string? installRoot)
    {
        return new GameSourceResolution(GameSourceInput.Executable, GameSourceKind.Install, Root + @"\FalloutNV.exe",
            BethesdaGame.FalloutNewVegas, platform, installRoot, Data, Data + @"\FalloutNV.esm", [], [], []);
    }

    private static GameSourceResolution Disc(GameSourceKind kind, BethesdaGame game, GameSourcePlatform platform)
    {
        return new GameSourceResolution(GameSourceInput.DiscImage, kind, @"C:\x\disc.iso", game, platform, null,
            null, null, [], [], []);
    }

    private static GameSourceResolution Unknown(GameSourceInput input, string path, IReadOnlyList<string> lookedFor)
    {
        return new GameSourceResolution(input, GameSourceKind.Unknown, path, BethesdaGame.Unknown,
            GameSourcePlatform.Unknown, null, null, null, [], [], lookedFor);
    }

    /// <summary>Renders a key with its arguments, and a key looked up alone with a trailing <c>~</c>.</summary>
    private sealed class KeyCatalog : IStringCatalog
    {
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key) => key + "~";

        public string Format(string key, params object?[] arguments) => key + "|" + string.Join("|", arguments);
    }
}
