using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     One synthetic install per family, written into this test's own temporary folder (<see cref="FakeInstall" />),
///     each with the values worked by hand from the layout table. Each test names the wrong rule it catches.
/// </summary>
public sealed class GameSourceResolverTests : IDisposable
{
    private static readonly BethesdaGame[] FalloutPair = [BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas];
    private static readonly BethesdaGame[] NewVegasAndSkyrim = [BethesdaGame.FalloutNewVegas, BethesdaGame.Skyrim];
    private static readonly string[] NewVegasMaster = [@"Data\FalloutNV.esm"];

    private static readonly string[] DaggerfallMarkerFiles =
    [
        @"ARENA2\ARCH3D.BSA",
        @"ARENA2\PACKED.DAT",
        @"ARENA2\MAPS.BSA",
        @"ARENA2\TEXT.RSC",
        "FALL.EXE"
    ];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-game-source-").FullName;
    private readonly string _game;

    public GameSourceResolverTests()
    {
        // Named so no layout path ends in it (Fallout 3's DVD row ends in Game\Data\Fallout3.esm).
        _game = Directory.CreateDirectory(Path.Combine(_root, "install")).FullName;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     New Vegas on PC, by its program and by its folder: the master beside its DLC is the primary, the program
    ///     proves PC. Catches a folder rule that ignores Data, and a primary left null among DLCs (D4).
    /// </summary>
    [Fact]
    public void NewVegasPc_ProgramAndFolderGiveTheInstall()
    {
        var program = FakeInstall.Program(_game, "FalloutNV.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_game, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        var dlc = FakeInstall.Master(_game, @"Data\DeadMoney.esm", BethesdaGame.FalloutNewVegas);

        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);
        var byFolder = GameSourceResolver.ResolveFolder(_game, Token);

        string[] candidates = [dlc, master];
        foreach (var resolution in new[] { byProgram, byFolder })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.FalloutNewVegas, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
            Assert.Equal(_game, resolution.InstallRoot);
            Assert.Equal(Path.Combine(_game, "Data"), resolution.DataDirectory);
            Assert.Equal(master, resolution.PrimaryPath);
            Assert.Equal(candidates, resolution.RecordCandidates);
        }

        Assert.Equal(GameSourceInput.Executable, byProgram.Input);
        Assert.Equal(GameSourceInput.Folder, byFolder.Input);
    }

    /// <summary>Morrowind's Steam folder keeps its master in Data Files. Catches a rule that tries only Data.</summary>
    [Fact]
    public void MorrowindSteam_FolderFindsDataFiles()
    {
        FakeInstall.Program(_game, "Morrowind.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_game, @"Data Files\Morrowind.esm", BethesdaGame.Morrowind);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(BethesdaGame.Morrowind, resolution.Game);
        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
        Assert.Equal(_game, resolution.InstallRoot);
        Assert.Equal(Path.Combine(_game, "Data Files"), resolution.DataDirectory);
        Assert.Equal(master, resolution.PrimaryPath);
        Assert.Equal(master, Assert.Single(resolution.RecordCandidates));
    }

    /// <summary>The source label follows the Skyrim executable that established the PC install.</summary>
    [Theory]
    [InlineData("TESV.exe", "OpenSource_Game_Skyrim")]
    [InlineData("SkyrimSE.exe", "OpenSource_Game_SkyrimSpecialEdition")]
    public void SkyrimPcInstall_UsesTheEditionDisplayName(string executable, string expectedKey)
    {
        FakeInstall.Program(_game, executable, ExecutableFormat.Mz);
        FakeInstall.Master(_game, @"Data\Skyrim.esm", BethesdaGame.Skyrim);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
        Assert.Equal(expectedKey, GameSourceText.GameKey(resolution));
    }

    /// <summary>
    ///     Morrowind on the Xbox: Default.xbe beside Data Files is Morrowind's; the same program beside Brotherhood of
    ///     Steel's markers is that game's (the data decides). Catches identity by the name Default.xbe.
    /// </summary>
    [Fact]
    public void MorrowindXbox_DefaultXbeIsWhatTheDataSays()
    {
        FakeInstall.Program(_game, "Default.xbe", ExecutableFormat.Xbe);
        FakeInstall.Master(_game, @"Data Files\Morrowind.esm", BethesdaGame.Morrowind);

        var morrowind = GameSourceResolver.ResolveFolder(_game, Token);
        Assert.Equal(GameSourceKind.Install, morrowind.Kind);
        Assert.Equal(BethesdaGame.Morrowind, morrowind.Game);
        Assert.Equal(GameSourcePlatform.Xbox, morrowind.Platform);

        FakeInstall.ClassicMarkers(_game, BethesdaGame.FalloutBrotherhoodOfSteel);
        var brotherhood = GameSourceResolver.ResolveFolder(_game, Token);
        Assert.Equal(GameSourceKind.Install, brotherhood.Kind);
        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, brotherhood.Game);
        Assert.Equal(GameSourcePlatform.Xbox, brotherhood.Platform);
        Assert.Equal(_game, brotherhood.InstallRoot);
    }

    /// <summary>
    ///     default.xex names four games: the master beside it decides. Catches the first default.xex row taken without
    ///     its master (Oblivion's).
    /// </summary>
    /// <param name="masterName">The master the Data folder holds.</param>
    /// <param name="game">Its game.</param>
    [Theory]
    [InlineData("FalloutNV.esm", BethesdaGame.FalloutNewVegas)]
    [InlineData("Fallout3.esm", BethesdaGame.Fallout3)]
    public void Xbox360_DefaultXexIsTheGameOfItsMaster(string masterName, BethesdaGame game)
    {
        var program = FakeInstall.Program(_game, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(_game, @"Data\" + masterName, game);

        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Xex, Token);
        var byFolder = GameSourceResolver.ResolveFolder(_game, Token);
        foreach (var resolution in new[] { byProgram, byFolder })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(game, resolution.Game);
            Assert.Equal(GameSourcePlatform.Xbox360, resolution.Platform);
            Assert.Equal(_game, resolution.InstallRoot);
        }
    }

    /// <summary>
    ///     New Vegas on the PlayStation 3 keeps its master three folders down. Catches a table with no layout deeper
    ///     than Data.
    /// </summary>
    [Fact]
    public void NewVegasPs3_FolderAndProgramReachTheDeepMaster()
    {
        var program = FakeInstall.Program(_game, @"PS3_GAME\USRDIR\EBOOT.BIN", ExecutableFormat.Ps3Self);
        var master = FakeInstall.Master(_game, @"PS3_GAME\USRDIR\DATA\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var byFolder = GameSourceResolver.ResolveFolder(_game, Token);
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Ps3Self, Token);
        foreach (var resolution in new[] { byFolder, byProgram })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.FalloutNewVegas, resolution.Game);
            Assert.Equal(GameSourcePlatform.PlayStation3, resolution.Platform);
            Assert.Equal(_game, resolution.InstallRoot);
            Assert.Equal(Path.GetDirectoryName(master), resolution.DataDirectory);
            Assert.Equal(master, resolution.PrimaryPath);
        }
    }

    /// <summary>Oblivion Remastered keeps the master five segments down, beside OblivionRemastered.exe.</summary>
    [Fact]
    public void OblivionRemastered_FolderReachesTheFiveSegmentMaster()
    {
        FakeInstall.Program(_game, "OblivionRemastered.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_game, @"OblivionRemastered\Content\Dev\ObvData\Data\Oblivion.esm",
            BethesdaGame.Oblivion);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(BethesdaGame.Oblivion, resolution.Game);
        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
        Assert.Equal(Path.GetDirectoryName(master), resolution.DataDirectory);
        Assert.Equal(master, resolution.PrimaryPath);
    }

    /// <summary>
    ///     Daggerfall's Steam folder: DF\DAGGER is the install, DF\DFCD\DAGGER (an install too) is no layout. Catches a
    ///     crawl that sees two installs, and a program route that names another root.
    /// </summary>
    [Fact]
    public void DaggerfallSteam_TheDeclaredWrapperIsTheInstall()
    {
        var root = FakeInstall.ClassicMarkers(FakeInstall.PathOf(_game, @"DF\DAGGER"), BethesdaGame.Daggerfall);
        var program = FakeInstall.Program(_game, @"DF\DAGGER\FALL.EXE", ExecutableFormat.Mz);
        FakeInstall.ClassicMarkers(FakeInstall.PathOf(_game, @"DF\DFCD\DAGGER"), BethesdaGame.Daggerfall);

        var byFolder = GameSourceResolver.ResolveFolder(_game, Token);
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);

        foreach (var resolution in new[] { byFolder, byProgram })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.Daggerfall, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
            Assert.Equal(root, resolution.InstallRoot);
            Assert.Equal(root, resolution.PrimaryPath);
            Assert.Null(resolution.DataDirectory);
        }

        Assert.Equal(GameSourceInput.Folder, byFolder.Input);
        Assert.Equal(GameSourceInput.Executable, byProgram.Input);
    }

    /// <summary>
    ///     The 1995-11-9 Daggerfall demo's build folder: its install is the Game folder (FALL.EXE beside an ARENA2
    ///     holding ARCH3D.BSA and TEXT.RSC, no MAPS.BSA), beside the installer's DAGGER folder, which holds no FALL.EXE
    ///     and adds no second install; the folder and its program both resolve to Game. Near misses: without the
    ///     Game\FALL.EXE row the folder is Unknown; the DAGGER row would place a second install if the installer folder
    ///     were detected.
    /// </summary>
    [Fact]
    public void DaggerfallNovemberDemo_TheGameFolderIsTheInstall()
    {
        var root = FakeInstall.PathOf(_game, "Game");
        foreach (var file in new[] { @"Game\ARENA2\ARCH3D.BSA", @"Game\ARENA2\TEXT.RSC", @"DAGGER\DAGGER.SHR" })
        {
            var path = FakeInstall.PathOf(_game, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [0x01]);
        }

        var program = FakeInstall.Program(_game, @"Game\FALL.EXE", ExecutableFormat.Mz);
        FakeInstall.Program(_game, @"DAGGER\INSTALL.EXE", ExecutableFormat.Mz);

        var byFolder = GameSourceResolver.ResolveFolder(_game, Token);
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);

        Assert.Equal(BethesdaGame.Daggerfall, ClassicGameLocator.DetectFromDirectory(root)?.Game);
        Assert.Null(ClassicGameLocator.DetectFromDirectory(FakeInstall.PathOf(_game, "DAGGER")));
        foreach (var resolution in new[] { byFolder, byProgram })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.Daggerfall, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
            Assert.Equal(root, resolution.InstallRoot);
        }

        Assert.Equal(GameSourceInput.Folder, byFolder.Input);
        Assert.Equal(GameSourceInput.Executable, byProgram.Input);
    }

    /// <summary>Arena's Steam wrapper resolves to its ARENA child, as the planner did before the resolver.</summary>
    [Fact]
    public void ArenaSteam_TheArenaChildIsTheInstall()
    {
        var root = FakeInstall.ClassicMarkers(FakeInstall.PathOf(_game, "ARENA"), BethesdaGame.Arena);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(BethesdaGame.Arena, resolution.Game);
        Assert.Equal(root, resolution.InstallRoot);
    }

    /// <summary>
    ///     A renamed program beside New Vegas's Data opens the game, with no platform (no FalloutNV.exe proves one).
    ///     Catches trusting names, and refusing renamed programs.
    /// </summary>
    [Fact]
    public void RenamedProgram_OpensTheGameBesideItWithoutAPlatform()
    {
        var program = FakeInstall.Program(_game, "MyGame.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_game, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var resolution = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);

        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(GameSourceInput.Executable, resolution.Input);
        Assert.Equal(program, resolution.SourcePath);
        Assert.Equal(BethesdaGame.FalloutNewVegas, resolution.Game);
        Assert.Equal(GameSourcePlatform.Unknown, resolution.Platform);
        Assert.Null(resolution.InstallRoot);
        Assert.Equal(master, resolution.PrimaryPath);
    }

    /// <summary>
    ///     A plugin game's program alone says which master it looked for (not an empty or invented list).
    /// </summary>
    [Fact]
    public void ProgramWithoutData_SaysWhichMasterItLookedFor()
    {
        var program = FakeInstall.Program(_game, "FalloutNV.exe", ExecutableFormat.Mz);

        var resolution = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);

        Assert.Equal(GameSourceKind.Unknown, resolution.Kind);
        Assert.Equal(GameSourceInput.Executable, resolution.Input);
        Assert.Equal(NewVegasMaster, resolution.LookedFor);
    }

    /// <summary>
    ///     A classic program alone names each file of its game's install markers, one per alternative (the near miss:
    ///     the marker syntax "ARENA2\ARCH3D.BSA|ARENA2\PACKED.DAT" in a visible sentence); an unknown program says
    ///     nothing.
    /// </summary>
    [Fact]
    public void ClassicAndUnknownProgramsWithoutData_SayTheMarkerFilesOrNothing()
    {
        var fall = FakeInstall.Program(_game, "FALL.EXE", ExecutableFormat.Mz);
        var notes = FakeInstall.Program(_game, "notes.exe", ExecutableFormat.Mz);

        var daggerfall = GameSourceResolver.ResolveExecutable(fall, ExecutableFormat.Mz, Token);
        var unknown = GameSourceResolver.ResolveExecutable(notes, ExecutableFormat.Mz, Token);

        Assert.Equal(GameSourceKind.Unknown, daggerfall.Kind);
        Assert.Equal(DaggerfallMarkerFiles, daggerfall.LookedFor);
        Assert.Equal(GameSourceKind.Unknown, unknown.Kind);
        Assert.Empty(unknown.LookedFor);
    }

    /// <summary>
    ///     A folder the user did not choose (a program's own folder or its parent) that cannot be listed is "no install
    ///     here", not an error, while the same folder chosen directly keeps today's exception. There is no listing seam
    ///     in the resolver (FindPlugins calls Directory.EnumerateFiles), so the folder here does not exist: listing it
    ///     throws DirectoryNotFoundException, an IOException. This shows the catch maps IOException to null and lets a
    ///     cancellation through; it cannot show a real UnauthorizedAccessException (C:\Program Files\WindowsApps),
    ///     which only an ACL on this machine makes. The near miss: an unwrapped ResolveFolder for the parent.
    /// </summary>
    [Fact]
    public void FolderBesideAProgramThatCannotBeListed_IsNoInstall()
    {
        var missing = Path.Combine(_root, "missing");

        Assert.Null(GameSourceResolver.TryResolveInstallBeside(missing, Token));
        Assert.Throws<DirectoryNotFoundException>(() => GameSourceResolver.ResolveFolder(missing, Token));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            GameSourceResolver.TryResolveInstallBeside(missing, canceled.Token));
    }

    /// <summary>
    ///     Two games' masters in one Data folder are named, never picked; the same with a program beside them. Catches
    ///     the first master silently winning.
    /// </summary>
    [Fact]
    public void TwoMasters_AreSeveralGamesInTableOrder()
    {
        var newVegas = FakeInstall.Master(_game, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        var fallout3 = FakeInstall.Master(_game, @"Data\Fallout3.esm", BethesdaGame.Fallout3);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourceKind.SeveralGames, resolution.Kind);
        Assert.Equal(FalloutPair, resolution.FoundGames);
        string[] candidates = [fallout3, newVegas];
        Assert.Equal(candidates, resolution.RecordCandidates);
        Assert.Null(resolution.PrimaryPath);
        Assert.Equal(Path.Combine(_game, "Data"), resolution.DataDirectory);
    }

    /// <summary>A program beside two games' masters does not pick one either.</summary>
    [Fact]
    public void ProgramBesideTwoMasters_IsSeveralGames()
    {
        FakeInstall.Program(_game, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(_game, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        FakeInstall.Master(_game, @"Data\Skyrim.esm", BethesdaGame.Skyrim);

        var resolution = GameSourceResolver.ResolveFolder(_game, Token);

        Assert.Equal(GameSourceKind.SeveralGames, resolution.Kind);
        Assert.Equal(NewVegasAndSkyrim, resolution.FoundGames);
    }

    /// <summary>
    ///     An empty folder is nothing; plugins that are no game's master keep today's choice. Catches a non-master
    ///     named as the game.
    /// </summary>
    [Fact]
    public void FoldersWithoutAMaster_KeepTodaysChoice()
    {
        var empty = GameSourceResolver.ResolveFolder(_game, Token);
        Assert.Equal(GameSourceKind.Unknown, empty.Kind);
        Assert.Equal(GameSourceInput.Folder, empty.Input);
        Assert.Empty(empty.LookedFor);

        var first = FakeInstall.Master(_game, "a.esm", BethesdaGame.FalloutNewVegas);
        var one = GameSourceResolver.ResolveFolder(_game, Token);
        Assert.Equal(GameSourceKind.Plugins, one.Kind);
        Assert.Equal(BethesdaGame.Unknown, one.Game);
        Assert.Equal(first, one.PrimaryPath);

        FakeInstall.Master(_game, "b.esm", BethesdaGame.FalloutNewVegas);
        var two = GameSourceResolver.ResolveFolder(_game, Token);
        Assert.Equal(GameSourceKind.Plugins, two.Kind);
        Assert.Null(two.PrimaryPath);
        Assert.Equal(2, two.RecordCandidates.Count);
    }

    /// <summary>An install below the table's declared paths is not found. Catches an unbounded descent.</summary>
    [Fact]
    public void InstallBelowTheTable_IsNotFound()
    {
        FakeInstall.Program(_game, @"x\y\Fallout New Vegas\FalloutNV.exe", ExecutableFormat.Mz);
        FakeInstall.Master(_game, @"x\y\Fallout New Vegas\Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.Equal(GameSourceKind.Unknown, GameSourceResolver.ResolveFolder(_game, Token).Kind);
    }

    /// <summary>
    ///     Brotherhood of Steel's PS2 disc image that is the install gets PlayStation 2, as its extracted folder does
    ///     (SYSTEM.CNF); the Xbox image Xbox; another disc install its row's program. The near miss: the row rule
    ///     alone, which names no SYSTEM.CNF and answered Unknown for the PS2 image.
    /// </summary>
    [Fact]
    public void DiscInstall_PlatformFollowsTheBootFileAsForTheFolder()
    {
        var ps2 = Names("SYSTEM.CNF", @"DATA\ALL.DDF");
        var xbox = Names("default.xbe", @"resx\all.ddf");
        var psp = Names(@"PSP_GAME\PARAM.SFO", @"PSP_GAME\SYSDIR\BOOT.BIN", @"PSP_GAME\USRDIR\GR.ARC");

        Assert.Equal(GameSourcePlatform.PlayStation2,
            GameSourceResolver.DiscInstallPlatform(BethesdaGame.FalloutBrotherhoodOfSteel, ps2));
        Assert.Equal(GameSourcePlatform.Xbox,
            GameSourceResolver.DiscInstallPlatform(BethesdaGame.FalloutBrotherhoodOfSteel, xbox));
        Assert.Equal(GameSourcePlatform.Psp, GameSourceResolver.DiscInstallPlatform(BethesdaGame.OblivionPsp, psp));
        Assert.Equal(GameSourcePlatform.Unknown,
            GameSourceResolver.DiscInstallPlatform(BethesdaGame.Arena, Names("GLOBAL.BSA", "TEMPLATE.DAT")));

        var image = Path.Combine(_game, "bos.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["SYSTEM.CNF"] = "BOOT2"u8.ToArray(),
            ["DATA/ALL.DDF"] = [0, 1, 2, 3]
        }));
        var resolution = GameSourceResolver.ResolveDiscImage(image, Token);
        Assert.Equal(GameSourceKind.DiscInstall, resolution.Kind);
        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, resolution.Game);
        Assert.Equal(GameSourcePlatform.PlayStation2, resolution.Platform);
    }

    /// <summary>A file that is no disc image is nothing, without an exception.</summary>
    [Fact]
    public void ResolveDiscImage_OnAFileThatIsNoImage_IsUnknown()
    {
        var path = Path.Combine(_game, "image.iso");
        File.WriteAllBytes(path, Enumerable.Repeat((byte)'Z', 64).ToArray());

        var resolution = GameSourceResolver.ResolveDiscImage(path, Token);

        Assert.Equal(GameSourceKind.Unknown, resolution.Kind);
        Assert.Equal(GameSourceInput.DiscImage, resolution.Input);
    }

    /// <summary>
    ///     A disc image of a plugin game is named by its entry names (its program and its master, both; no entry is
    ///     read), and a classic game's image that its readers refuse is named too. Catches a plugin game named by its
    ///     program alone (DEFAULT.XEX alone is four games), and a refused classic image reported as nothing.
    /// </summary>
    [Fact]
    public void ResolveDiscImage_NamesTheGameByItsEntries()
    {
        var newVegas = Path.Combine(_game, "newvegas.iso");
        File.WriteAllBytes(newVegas, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["DEFAULT.XEX"] = "XEX2"u8.ToArray(),
            ["DATA/FALLOUTNV.ESM"] = [0x34, 0x53, 0x45, 0x54]
        }));
        var programOnly = Path.Combine(_game, "program.iso");
        File.WriteAllBytes(programOnly, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["DEFAULT.XEX"] = "XEX2"u8.ToArray()
        }));
        var daggerfall = Path.Combine(_game, "daggerfall.iso");
        File.WriteAllBytes(daggerfall, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["ARENA2/ARCH3D.BSA"] = [0, 1, 2, 3],
            ["ARENA2/MAPS.BSA"] = [4, 5, 6, 7]
        }));

        var plugin = GameSourceResolver.ResolveDiscImage(newVegas, Token);
        Assert.Equal(GameSourceKind.DiscImage, plugin.Kind);
        Assert.Equal(BethesdaGame.FalloutNewVegas, plugin.Game);
        Assert.Equal(GameSourcePlatform.Xbox360, plugin.Platform);

        Assert.Equal(GameSourceKind.Unknown, GameSourceResolver.ResolveDiscImage(programOnly, Token).Kind);

        var refused = GameSourceResolver.ResolveDiscImage(daggerfall, Token);
        Assert.Equal(GameSourceKind.DiscImage, refused.Kind);
        Assert.Equal(BethesdaGame.Daggerfall, refused.Game);
    }

    /// <summary>Entry names as the resolver lists them: ignoring case.</summary>
    private static HashSet<string> Names(params string[] names)
    {
        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
