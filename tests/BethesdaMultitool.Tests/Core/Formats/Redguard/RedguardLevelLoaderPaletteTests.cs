using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic vectors for <see cref="RedguardLevelLoader" />'s three named palette rules over a temporary
///     install: the map rule (the registering world's palette, else the same-stem <c>.COL</c>, else
///     <c>art_pal.col</c>), the archive rule (a <c>.ROB</c>'s stem is its map's), and the standalone rule (RG.EXE's
///     startup palette <c>3dart\REDGUARD.COL</c>, RG-3DC C8; else the first world naming a palette that exists, else
///     <c>art_pal.col</c>). Each choice must say which clause chose it, because a mesh is drawn in that palette on the
///     clause's authority alone.
///     <para>
///         The registry here declares world 0 with a palette that does NOT exist on disk and world 1 with one
///         that does, so a rule that took the first world's declaration without checking the file would name a
///         file nobody can open.
///     </para>
/// </summary>
public sealed class RedguardLevelLoaderPaletteTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-redguard-palette-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private string Art => Path.Combine(_root, RedguardMeshLibrary.ArtDirectoryName);

    /// <summary>
    ///     The registry, spelling its palettes exactly as the files below are named: a declared path that exists
    ///     under the root is returned as declared, so the spelling is what the pinned <c>FilePath</c>s compare to.
    /// </summary>
    private void WriteRegistry()
    {
        File.WriteAllText(Path.Combine(_root, RedguardLevelLoader.RegistryFileName),
            "[world]\r\nstart_world=0\r\n" +
            "world_map[0]=MAPS\\start.rgm\r\nworld_palette[0]=3dart\\missing.col\r\n" +
            "world_map[1]=MAPS\\ISLAND.rgm\r\nworld_palette[1]=3dart\\island.col\r\n" +
            "world_map[2]=MAPS\\catacomb.rgm\r\nworld_palette[2]=3dart\\catacomb.col\r\n");
    }

    private void WritePalette(string name)
    {
        Directory.CreateDirectory(Art);
        File.WriteAllBytes(Path.Combine(Art, name), [0]);
    }

    [Fact]
    public void TheMapRuleTakesTheRegisteringWorldsPalette_AndSaysSo()
    {
        WriteRegistry();
        WritePalette("island.col");

        var world = RedguardLevelLoader.RegisteringWorld(_root, "ISLAND");
        Assert.NotNull(world);
        Assert.Equal(1, world.Index);

        var choice = RedguardLevelLoader.ResolvePalette(_root, "ISLAND", world);
        Assert.Equal(Path.Combine(Art, "island.col"), choice.FilePath);
        Assert.Equal("island.col", choice.FileName);
        Assert.Equal("island.col · WORLD.INI world 1 (ISLAND)", choice.Origin);
    }

    [Fact]
    public void TheArchiveRuleIsTheMapRuleOverTheRobsStem()
    {
        WriteRegistry();
        WritePalette("island.col");

        var choice = RedguardLevelLoader.ResolveArchivePalette(_root, Path.Combine(Art, "island.ROB"));
        Assert.Equal(Path.Combine(Art, "island.col"), choice.FilePath);
        Assert.Equal("island.col · WORLD.INI world 1 (ISLAND)", choice.Origin);
    }

    [Fact]
    public void AnUnregisteredMapTakesItsSameStemPalette_ThenTheLastResort()
    {
        WriteRegistry();
        WritePalette("HIDEOUT.COL");
        WritePalette("art_pal.col");

        Assert.Null(RedguardLevelLoader.RegisteringWorld(_root, "HIDEOUT"));
        var sameStem = RedguardLevelLoader.ResolvePalette(_root, "HIDEOUT", null);
        Assert.Equal(Path.Combine(Art, "HIDEOUT.COL"), sameStem.FilePath);
        Assert.Equal("HIDEOUT.COL · same-stem palette for HIDEOUT", sameStem.Origin);

        var lastResort = RedguardLevelLoader.ResolvePalette(_root, "NOWHERE", null);
        Assert.Equal(Path.Combine(Art, "art_pal.col"), lastResort.FilePath);
        Assert.Equal("art_pal.col · fallback palette for NOWHERE", lastResort.Origin);
    }

    [Fact]
    public void TheStandaloneRuleTakesTheFirstWorldWhosePaletteExists_AndSaysSo()
    {
        WriteRegistry();
        WritePalette("island.col");
        WritePalette("catacomb.col");

        // World 0 names missing.COL, which is not there, so the first world NAMING ONE that exists is world 1.
        var choice = RedguardLevelLoader.ResolveStandalonePalette(_root);
        Assert.Equal(Path.Combine(Art, "island.col"), choice.FilePath);
        Assert.Equal(
            "island.col · standalone fallback (Assumed): no REDGUARD.COL, first available WORLD.INI palette (world 1)",
            choice.Origin);
    }

    /// <summary>
    ///     Test 18 (RG-3DC R7): with <c>3dart\REDGUARD.COL</c>, RG.EXE's startup palette (C8), present, the standalone rule
    ///     takes it before every WORLD.INI world and before <c>art_pal.col</c>, and says so. Near miss: the same install
    ///     without it takes the first world's palette, the rule's former first clause (world 0's sunset.col on retail,
    ///     which differs from redguard.col on 47 of 256 entries).
    /// </summary>
    [Fact]
    public void TheStandaloneRuleTakesRedguardCol_FirstOfAll()
    {
        WriteRegistry();
        WritePalette("island.col");
        WritePalette("art_pal.col");
        WritePalette("REDGUARD.COL");

        var choice = RedguardLevelLoader.ResolveStandalonePalette(_root);
        Assert.Equal("REDGUARD.COL", choice.FileName, ignoreCase: true);
        Assert.StartsWith("REDGUARD.COL · RG.EXE's startup palette", choice.Origin, StringComparison.OrdinalIgnoreCase);

        File.Delete(Path.Combine(Art, "REDGUARD.COL"));
        var withoutIt = RedguardLevelLoader.ResolveStandalonePalette(_root);
        Assert.Equal(Path.Combine(Art, "island.col"), withoutIt.FilePath);
        Assert.NotEqual(choice.FilePath, withoutIt.FilePath);
    }

    [Fact]
    public void TheStandaloneRuleFallsBackToTheLastResort_AndRefusesAnEmptyInstall()
    {
        WritePalette("art_pal.col");

        var choice = RedguardLevelLoader.ResolveStandalonePalette(_root);
        Assert.Equal(Path.Combine(Art, "art_pal.col"), choice.FilePath);
        Assert.Equal("art_pal.col · standalone fallback palette", choice.Origin);

        File.Delete(Path.Combine(Art, "art_pal.col"));
        Assert.Throws<FileNotFoundException>(() => RedguardLevelLoader.ResolveStandalonePalette(_root));
        Assert.Throws<FileNotFoundException>(() => RedguardLevelLoader.ResolvePalette(_root, "NOWHERE", null));
    }
}
