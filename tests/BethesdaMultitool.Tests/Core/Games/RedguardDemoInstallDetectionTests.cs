using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games;

/// <summary>
///     RG-DEMO-DETECT: the 1998 Redguard demo's game folder is a Redguard install. Its text database is ENGDEMO.RTX
///     (the name its SYSTEM.INI gives; it ships no ENGLISH.RTX), so the profile's second marker takes either database;
///     the staged build (its cabinet extracted by file group, <c>Game\Common_Files</c> beside <c>Game\3DFX_Art</c>)
///     resolves to <c>Game\Common_Files</c> by its folder through the launcher's layout row, and by the launcher. Every
///     file is a synthetic one-byte marker or a program that is only its MZ magic, in this test's own temporary folder.
/// </summary>
public sealed class RedguardDemoInstallDetectionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-rg-demo-detect-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary folder is harmless; the result stands.
        }
    }

    /// <summary>
    ///     WORLD.INI beside either text database is Redguard's install: the demo's ENGDEMO.RTX, the retail ENGLISH.RTX,
    ///     both, and the demo's names in lower case (the DOS game reads names without regard to case). Near miss: the
    ///     markers before RG-DEMO-DETECT (WORLD.INI and ENGLISH.RTX) find nobody's install in the first and fourth
    ///     rows.
    /// </summary>
    /// <param name="files">The root-relative files written.</param>
    [Theory]
    [InlineData("WORLD.INI", "ENGDEMO.RTX")]
    [InlineData("WORLD.INI", "ENGLISH.RTX")]
    [InlineData("WORLD.INI", "ENGLISH.RTX", "ENGDEMO.RTX")]
    [InlineData("world.ini", "engdemo.rtx")]
    public void EitherTextDatabaseBesideWorldIni_IsRedguard(params string[] files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var folder = Folder("rg-" + string.Join("-", files), files);

        Assert.Equal(BethesdaGame.Redguard, ClassicGameLocator.DetectFromDirectory(folder)?.Game);
    }

    /// <summary>
    ///     The markers stay conjunctive and name the two databases only: WORLD.INI alone, the demo's database alone or
    ///     beside SYSTEM.INI, another .RTX name, the demo's name with another extension, and the database one folder
    ///     down are nobody's install. Near misses: a rule that dropped WORLD.INI would claim the second and third rows;
    ///     one that took any <c>*.RTX</c> the fourth; one that searched subfolders the last.
    /// </summary>
    /// <param name="files">The root-relative files written.</param>
    [Theory]
    [InlineData("WORLD.INI")]
    [InlineData("ENGDEMO.RTX")]
    [InlineData("ENGDEMO.RTX", "SYSTEM.INI")]
    [InlineData("WORLD.INI", "FRENCH.RTX")]
    [InlineData("WORLD.INI", "ENGDEMO.TXT")]
    [InlineData("WORLD.INI", @"maps\ENGDEMO.RTX")]
    public void WithoutWorldIniOrATextDatabaseBesideIt_IsNobodys(params string[] files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var folder = Folder("none-" + string.Join("-", files.Select(static file => Path.GetFileName(file))), files);

        Assert.Null(ClassicGameLocator.DetectFromDirectory(folder));
    }

    /// <summary>
    ///     A file of the demo's game folder climbs to it: <c>maps\ISLAND.RGM</c> under <c>Game\Common_Files</c>
    ///     resolves to that folder, and a file of the art group beside it (<c>Game\3DFX_Art\fxart\TEXBSI.302</c>) to no
    ///     install: the art group holds no marker, and the walk-up never looks sideways. Near miss: the base markers
    ///     resolve the map to nothing.
    /// </summary>
    [Fact]
    public void AFileOfTheDemo_ClimbsToItsGameFolder_AndTheArtGroupToNone()
    {
        var game = Folder(@"build\Game\Common_Files", "WORLD.INI", "ENGDEMO.RTX", @"maps\ISLAND.RGM");
        var texbsi = Path.Combine(Folder(@"build\Game\3DFX_Art", @"fxart\TEXBSI.302"), "fxart", "TEXBSI.302");

        var map = ClassicGameLocator.DetectRootForFile(FakeInstall.PathOf(game, @"maps\ISLAND.RGM"));

        Assert.Equal(BethesdaGame.Redguard, map?.Profile.Game);
        Assert.Equal(game, map?.Root);
        Assert.Null(ClassicGameLocator.DetectRootForFile(texbsi));
    }

    /// <summary>
    ///     The staged build's folder, its launcher and its game program Rgfx.exe (at the build's root, named by no row:
    ///     a renamed program, placed by the folder rule on its own folder) resolve to <c>Game\Common_Files</c>,
    ///     Redguard on PC; the build folder itself, its <c>Game</c> folder and the art group are no install. Near
    ///     misses: without the <c>Game\Common_Files\REDGUARD.EXE</c> row the build folder and Rgfx.exe resolve to
    ///     Unknown (the launcher still resolves through the bare <c>REDGUARD.EXE</c> row); without the ENGDEMO.RTX
    ///     alternative all three resolve to nothing.
    /// </summary>
    [Fact]
    public void TheStagedDemoBuild_ResolvesToItsCommonFilesGroup()
    {
        var build = Path.Combine(_root, "RedguardDemo");
        var game = Folder(@"RedguardDemo\Game\Common_Files", "WORLD.INI", "ENGDEMO.RTX", "SYSTEM.INI");
        Folder(@"RedguardDemo\Game\3DFX_Art", @"fxart\TEXBSI.302", "rg3dfx.pif");
        var launcher = FakeInstall.Program(build, @"Game\Common_Files\REDGUARD.EXE", ExecutableFormat.Mz);
        var program = FakeInstall.Program(build, "Rgfx.exe", ExecutableFormat.Mz);

        var byFolder = GameSourceResolver.ResolveFolder(build, Token);
        var byLauncher = GameSourceResolver.ResolveExecutable(launcher, ExecutableFormat.Mz, Token);
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormat.Mz, Token);

        Assert.Null(ClassicGameLocator.DetectFromDirectory(build));
        Assert.Null(ClassicGameLocator.DetectFromDirectory(Path.Combine(build, "Game")));
        Assert.Null(ClassicGameLocator.DetectFromDirectory(Path.Combine(build, "Game", "3DFX_Art")));
        foreach (var resolution in new[] { byFolder, byLauncher, byProgram })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.Redguard, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
            Assert.Equal(game, resolution.InstallRoot);
        }

        Assert.Equal(GameSourceInput.Folder, byFolder.Input);
        Assert.Equal(GameSourceInput.Executable, byLauncher.Input);
        Assert.Equal((GameSourceInput.Executable, program), (byProgram.Input, byProgram.SourcePath));
    }

    /// <summary>Writes one byte per file under a new folder below this test's root.</summary>
    /// <param name="relativeFolder">The folder, <c>\</c>-separated, below the test's root.</param>
    /// <param name="files">The files, <c>\</c>-separated, below that folder.</param>
    /// <returns>The folder's full path.</returns>
    private string Folder(string relativeFolder, params string[] files)
    {
        var folder = FakeInstall.PathOf(_root, relativeFolder);
        Directory.CreateDirectory(folder);
        foreach (var file in files)
        {
            var path = FakeInstall.PathOf(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [0x01]);
        }

        return folder;
    }
}
