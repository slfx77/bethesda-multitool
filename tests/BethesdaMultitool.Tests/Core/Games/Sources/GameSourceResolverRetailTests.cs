using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the layout table on the corpus builds and the installed games: each
///     build the table names, opened by its program and by its folder, gives its game and platform; each installed
///     game's folder gives its game; the program no profile confirms (the Tactics CD's launcher) gives the sentence.
///     Only headers are read (a master's first 64 KB, a program's first 4 bytes), so no master is loaded through
///     <c>RealAssetEsmCache</c>. The near misses: a row whose program or master path is spelled wrong on the real disc
///     (the build would resolve to nothing), Fallout 3's DVD launcher taken for Fallout's (the same file name), and a
///     platform reported from the wrong row.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class GameSourceResolverRetailTests
{
    /// <summary>Each corpus build the table names: by its program, then by its folder.</summary>
    /// <param name="build">The build folder under Sample/Builds.</param>
    /// <param name="program">The program's path in the build.</param>
    /// <param name="folder">The folder a user opens, in the build ("" for the build folder).</param>
    /// <param name="game">The game expected.</param>
    /// <param name="platform">The platform expected.</param>
    [Theory]
    [InlineData("Fallout - New Vegas (2010-8-22, X360 - Final)", "default.xex", "",
        BethesdaGame.FalloutNewVegas, GameSourcePlatform.Xbox360)]
    [InlineData("Fallout - New Vegas (2010-9-5, PS3 - Final)", @"PS3_GAME\USRDIR\EBOOT.BIN", "",
        BethesdaGame.FalloutNewVegas, GameSourcePlatform.PlayStation3)]
    [InlineData("Fallout - New Vegas (2022-5-24, Steam - Final)", "FalloutNV.exe", "",
        BethesdaGame.FalloutNewVegas, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)", "Morrowind.xbe", "",
        BethesdaGame.Morrowind, GameSourcePlatform.Xbox)]
    [InlineData("The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)", "Morrowind.exe", "",
        BethesdaGame.Morrowind, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)", "default.xex", "",
        BethesdaGame.Oblivion, GameSourcePlatform.Xbox360)]
    [InlineData("The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)", "Oblivion.exe", "",
        BethesdaGame.Oblivion, GameSourcePlatform.Pc)]
    [InlineData("Fallout 3 (2008-8-22, X360 - Final)", "default.xex", "",
        BethesdaGame.Fallout3, GameSourcePlatform.Xbox360)]
    [InlineData("Fallout 3 (2008-9-26, PC - Final)", "FalloutLauncher.exe", "",
        BethesdaGame.Fallout3, GameSourcePlatform.Pc)]
    [InlineData("Fallout 3 (2026-2-15, Steam - Final)", "Fallout3.exe", "",
        BethesdaGame.Fallout3, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)", @"extracted\default.xex", "extracted",
        BethesdaGame.Skyrim, GameSourcePlatform.Xbox360)]
    [InlineData("The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)", "TESV.exe", "",
        BethesdaGame.Skyrim, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls - Arena (1994-10-18, PC - Final)", "ACD.EXE", "",
        BethesdaGame.Arena, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)", @"DF\DAGGER\FALL.EXE", "",
        BethesdaGame.Daggerfall, GameSourcePlatform.Pc)]
    [InlineData("An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)", "GAME.EXE", "",
        BethesdaGame.Battlespire, GameSourcePlatform.Pc)]
    [InlineData("An Elder Scrolls Legend - Battlespire (1997-11-13, PC - Final)", @"batspire\GAME.EXE", "",
        BethesdaGame.Battlespire, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls Adventures - Redguard (2026-8-31, Steam - Final)", @"Redguard\REDGUARD.EXE", "",
        BethesdaGame.Redguard, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)",
        @"Game\Common_Files\REDGUARD.EXE", "", BethesdaGame.Redguard, GameSourcePlatform.Pc)]
    [InlineData("The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)", "Rgfx.exe", "",
        BethesdaGame.Redguard, GameSourcePlatform.Pc)]
    [InlineData("Fallout (2023-6-13, Steam - Final)", "FalloutLauncher.exe", "",
        BethesdaGame.Fallout1, GameSourcePlatform.Pc)]
    [InlineData("Fallout 2 (2022-7-1, Steam - Final)", "fallout2.exe", "",
        BethesdaGame.Fallout2, GameSourcePlatform.Pc)]
    [InlineData("Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)", "BOS.exe", "",
        BethesdaGame.FalloutTactics, GameSourcePlatform.Pc)]
    [InlineData("Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)", @"extracted\default.xbe", "extracted",
        BethesdaGame.FalloutBrotherhoodOfSteel, GameSourcePlatform.Xbox)]
    [InlineData("The Elder Scrolls Travels - Oblivion (2006-6-9, PSP - Prototype)", @"PSP_GAME\SYSDIR\EBOOT.BIN", "",
        BethesdaGame.OblivionPsp, GameSourcePlatform.Psp)]
    [InlineData("The Elder Scrolls Travels - Oblivion (2007-1-11, PSP - Prototype)", @"PSP_GAME\SYSDIR\BOOT.BIN", "",
        BethesdaGame.OblivionPsp, GameSourcePlatform.Psp)]
    [InlineData("The Elder Scrolls Travels - Shadowkey (2004-10-27, N-Gage - Final)",
        @"The Elder Scrolls Travels - Shadowkey\system\apps\6r51\6r51.app", "The Elder Scrolls Travels - Shadowkey",
        BethesdaGame.Shadowkey, GameSourcePlatform.NGage)]
    internal void CorpusBuild_ResolvesByProgramAndByFolder(string build, string program, string folder,
        BethesdaGame game, GameSourcePlatform platform)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;
        var programPath = FakeInstall.PathOf(root, program);
        var format = ExecutableFormats.Detect(programPath);
        Assert.NotEqual(ExecutableFormat.None, format);

        var byProgram = GameSourceResolver.ResolveExecutable(programPath, format, token);
        var byFolder = GameSourceResolver.ResolveFolder(
            folder.Length == 0 ? root : FakeInstall.PathOf(root, folder), token);

        foreach (var resolution in new[] { byProgram, byFolder })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(game, resolution.Game);
            Assert.Equal(platform, resolution.Platform);
        }
    }

    /// <summary>
    ///     Each installed plugin game's folder (the master's grandparent) gives its game, with PC when its program
    ///     sits there (Fallout 76's and Starfield's place beside Data is INFERRED in the table: this settles it where
    ///     either is installed).
    /// </summary>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void InstalledGame_FolderGivesTheGame(BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var (master, relativeMaster, program) = game switch
        {
            BethesdaGame.Morrowind => (RealAssetPaths.Masters.Morrowind(), @"Data Files\Morrowind.esm",
                "Morrowind.exe"),
            BethesdaGame.Oblivion => (RealAssetPaths.Masters.Oblivion(), @"Data\Oblivion.esm", "Oblivion.exe"),
            BethesdaGame.Fallout3 => (RealAssetPaths.Masters.Fallout3(), @"Data\Fallout3.esm", "Fallout3.exe"),
            BethesdaGame.FalloutNewVegas => (RealAssetPaths.Masters.FalloutNv(), @"Data\FalloutNV.esm",
                "FalloutNV.exe"),
            BethesdaGame.Skyrim => (RealAssetPaths.Masters.Skyrim(), @"Data\Skyrim.esm", "TESV.exe"),
            BethesdaGame.Fallout4 => (RealAssetPaths.Masters.Fallout4(), @"Data\Fallout4.esm", "Fallout4.exe"),
            BethesdaGame.Fallout76 => (RealAssetPaths.Masters.SeventySix(), @"Data\SeventySix.esm", "Fallout76.exe"),
            _ => (RealAssetPaths.Masters.Starfield(), @"Data\Starfield.esm", "Starfield.exe")
        };
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(game + " master"));
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(master))!;
        // The override's flat probe can name a master outside any install: only an install layout is checked here.
        Assert.SkipUnless(File.Exists(FakeInstall.PathOf(folder, relativeMaster)),
            game + " master is not in an install layout: " + master);

        var resolution = GameSourceResolver.ResolveFolder(folder, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(game, resolution.Game);
        Assert.Equal(File.Exists(Path.Combine(folder, program)), resolution.Platform == GameSourcePlatform.Pc);
    }

    /// <summary>Oblivion Remastered's master, five segments down, detects as Oblivion (an open point).</summary>
    [Fact]
    public void OblivionRemastered_ResolvesToOblivion()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var inner = RealAssetPaths.SteamGameDirectory("Oblivion Remastered", "OblivionRemastered");
        Assert.SkipWhen(inner is null, RealAssetPaths.SkipMessage("Oblivion Remastered"));
        var folder = Path.GetDirectoryName(inner)!;
        var token = TestContext.Current.CancellationToken;

        var byFolder = GameSourceResolver.ResolveFolder(folder, token);
        var program = Path.Combine(folder, "OblivionRemastered.exe");
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormats.Detect(program), token);

        foreach (var resolution in new[] { byFolder, byProgram })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.Oblivion, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
        }
    }

    /// <summary>Each installed classic game's Steam folder gives its game, through its wrapper if any.</summary>
    /// <param name="steamFolder">The game's folder under steamapps\common.</param>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData("The Elder Scrolls Arena", BethesdaGame.Arena)]
    [InlineData("The Elder Scrolls Daggerfall", BethesdaGame.Daggerfall)]
    [InlineData("An Elder Scrolls Legend Battlespire", BethesdaGame.Battlespire)]
    [InlineData("The Elder Scrolls Adventures Redguard", BethesdaGame.Redguard)]
    [InlineData("Fallout", BethesdaGame.Fallout1)]
    [InlineData("Fallout 2", BethesdaGame.Fallout2)]
    [InlineData("Fallout Tactics", BethesdaGame.FalloutTactics)]
    public void InstalledClassicGame_FolderGivesTheGame(string steamFolder, BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SteamGameDirectory(steamFolder, ".");
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(steamFolder));

        var resolution = GameSourceResolver.ResolveFolder(Path.GetFullPath(folder),
            TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(game, resolution.Game);
        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
    }

    /// <summary>
    ///     The program no profile confirms (its detection item stays open) gives the plain sentence: nothing was looked
    ///     for, since no row has its name. The Redguard demo's Rgfx.exe was the second row until the demo's build
    ///     folder resolved to its game folder (RG-DEMO-DETECT): it now resolves there as a renamed program, a row of
    ///     <see cref="CorpusBuild_ResolvesByProgramAndByFolder" />.
    /// </summary>
    /// <param name="build">The build folder under Sample/Builds.</param>
    /// <param name="program">The program's path in the build.</param>
    [Theory]
    [InlineData("Fallout Tactics - Brotherhood of Steel (2001-3-7, PC - Final)", @"Disc 1\FalloutTacticsLauncher.exe")]
    internal void UnconfirmedProgram_GivesThePlainSentence(string build, string program)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        var programPath = FakeInstall.PathOf(root, program);

        var resolution = GameSourceResolver.ResolveExecutable(programPath, ExecutableFormats.Detect(programPath),
            TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Unknown, resolution.Kind);
        Assert.Empty(resolution.LookedFor);
        Assert.Equal("No game data was found beside " + Path.GetFileName(programPath) + ".",
            GameSourceText.Sentence(resolution, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"))));
    }
}
