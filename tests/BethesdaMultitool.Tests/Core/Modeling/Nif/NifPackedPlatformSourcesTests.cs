using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The legacy conversion's packed vertex-color platform, taken from the install that holds the source: synthetic
///     installs written into this test's own temporary folder (<see cref="FakeInstall" />, as
///     <see cref="GameSourceResolverTests" /> writes them). Only the New Vegas PlayStation 3 install, proved by its
///     EBOOT.BIN, reads PS3; every other source reads X360, the order every source read before.
/// </summary>
/// <remarks>
///     Controls, each a near miss of the PS3 install that must read X360: its EBOOT.BIN written as a PC program, no
///     EBOOT.BIN, a folder outside any install, and null, blank or relative input. The per-game rule is checked on
///     hand-built resolutions: a Fallout 3 resolution whose program proved the PlayStation 3 reads X360 (no such layout
///     row exists, so no folder can produce one).
/// </remarks>
public sealed class NifPackedPlatformSourcesTests : IDisposable
{
    private const string Ps3Program = @"PS3_GAME\USRDIR\EBOOT.BIN";
    private const string Ps3Data = @"PS3_GAME\USRDIR\DATA";

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-packed-platform-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Ps3Install_ArchiveAndDataFolder_ReadPs3()
    {
        var install = Folder("ps3");
        FakeInstall.Program(install, Ps3Program, ExecutableFormat.Ps3Self);
        FakeInstall.Master(install, Ps3Data + @"\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.Equal(NifPackedPlatform.Ps3,
            NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, Ps3Data + @"\FALLOUT - MESHES.BSA")));
        Assert.Equal(NifPackedPlatform.Ps3, NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, Ps3Data)));
    }

    [Fact]
    public void X360Install_ReadsX360()
    {
        var install = Folder("x360");
        FakeInstall.Program(install, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(install, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, @"Data\Fallout - Meshes.bsa")));
    }

    /// <summary>Control: the PS3 tree with its program written as a PC program proves no platform.</summary>
    [Fact]
    public void Ps3Tree_WithAPcProgram_ReadsX360()
    {
        var install = Folder("mz");
        FakeInstall.Program(install, Ps3Program, ExecutableFormat.Mz);
        FakeInstall.Master(install, Ps3Data + @"\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, Ps3Data + @"\FALLOUT - MESHES.BSA")));
    }

    /// <summary>Control: the PS3 tree without its program proves no platform.</summary>
    [Fact]
    public void Ps3Tree_WithoutItsProgram_ReadsX360()
    {
        var install = Folder("noprogram");
        FakeInstall.Master(install, Ps3Data + @"\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, Ps3Data + @"\FALLOUT - MESHES.BSA")));
    }

    /// <summary>Control: a Fallout 3 master in the PS3 shape is no New Vegas PS3 install.</summary>
    [Fact]
    public void Fallout3MasterInThePs3Shape_ReadsX360()
    {
        var install = Folder("fallout3");
        FakeInstall.Program(install, Ps3Program, ExecutableFormat.Ps3Self);
        FakeInstall.Master(install, Ps3Data + @"\Fallout3.esm", BethesdaGame.Fallout3);

        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForSource(FakeInstall.PathOf(install, Ps3Data + @"\Fallout - Meshes.bsa")));
    }

    /// <summary>Control: a folder outside any install, and input that names no fully qualified path.</summary>
    [Fact]
    public void NoInstall_AndUnqualifiedInput_ReadX360()
    {
        var loose = Folder("loose");

        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource(Path.Combine(loose, "rock01.nif")));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource(loose));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource(null));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource(""));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource("   "));
        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForSource(Path.Combine("PS3_GAME", "USRDIR", "DATA", "FALLOUT - MESHES.BSA")));
    }

    /// <summary>
    ///     The per-game rule on hand-built resolutions. Control: the same PS3 platform under Fallout 3, and New Vegas
    ///     under the Xbox 360, read X360, so a rule that looked at the platform or the game alone fails.
    /// </summary>
    [Fact]
    public void ForInstall_ReadsPs3_OnlyForTheNewVegasPs3Install()
    {
        var newVegasPs3 = Install(BethesdaGame.FalloutNewVegas, GameSourcePlatform.PlayStation3);
        Assert.Equal(NifPackedPlatform.Ps3, NifPackedPlatformSources.ForInstall(newVegasPs3));
        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForInstall(Install(BethesdaGame.Fallout3, GameSourcePlatform.PlayStation3)));
        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForInstall(Install(BethesdaGame.FalloutNewVegas, GameSourcePlatform.Xbox360)));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForInstall(null));
        // Control: the New Vegas PS3 resolution of a disc image (no install) reads X360, so the kind is checked too.
        Assert.Equal(NifPackedPlatform.X360,
            NifPackedPlatformSources.ForInstall(newVegasPs3 with { Kind = GameSourceKind.DiscImage }));
    }

    /// <summary>
    ///     The pre-check that spares a resolve: a PS3 program at an install root is reachable from the root, from
    ///     PS3_GAME\USRDIR and from its DATA folder (where every archive sits), and from no other folder. Near misses:
    ///     a check that looked only at the folder itself misses DATA; one that ignored the program answers true for the
    ///     Xbox 360 tree or a folder below DATA.
    /// </summary>
    [Fact]
    public void CouldHoldPs3Program_ReachesTheProgramFromTheInstallFoldersOnly()
    {
        var install = Folder("reach");
        FakeInstall.Program(install, Ps3Program, ExecutableFormat.Ps3Self);
        var x360 = Folder("reach-x360");
        FakeInstall.Program(x360, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(x360, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        Assert.True(NifPackedPlatformSources.CouldHoldPs3Program(install));
        Assert.True(NifPackedPlatformSources.CouldHoldPs3Program(FakeInstall.PathOf(install, @"PS3_GAME\USRDIR")));
        Assert.True(NifPackedPlatformSources.CouldHoldPs3Program(FakeInstall.PathOf(install, Ps3Data)));
        Assert.False(NifPackedPlatformSources.CouldHoldPs3Program(FakeInstall.PathOf(install, Ps3Data + @"\MUSIC")));
        Assert.False(NifPackedPlatformSources.CouldHoldPs3Program(FakeInstall.PathOf(x360, "Data")));
        Assert.False(NifPackedPlatformSources.CouldHoldPs3Program(x360));
        Assert.False(NifPackedPlatformSources.CouldHoldPs3Program(Folder("reach-none")));
    }

    private static GameSourceResolution Install(BethesdaGame game, GameSourcePlatform platform)
    {
        return new GameSourceResolution(GameSourceInput.Folder, GameSourceKind.Install, @"C:\install", game, platform,
            @"C:\install", @"C:\install\data", @"C:\install\data\master.esm", [], [], []);
    }

    /// <summary>A new, empty folder of this test's own, named so no layout path ends in it.</summary>
    private string Folder(string name)
    {
        return Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
    }
}
