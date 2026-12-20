using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     The layout table's own shape. The near misses: a typo'd master that no name rule maps (its row would never
///     confirm), a path spelled with <c>/</c> or a leading separator (no suffix match), a classic row of a game with no
///     markers (nothing confirms it), and a dropped or duplicated row (the count).
/// </summary>
public sealed class GameLayoutsTests : IDisposable
{
    private static readonly string[] MasterNames =
    [
        "Morrowind.esm",
        "Oblivion.esm",
        "Fallout3.esm",
        "FalloutNV.esm",
        "Skyrim.esm",
        "Fallout4.esm",
        "SeventySix.esm",
        "Starfield.esm"
    ];

    private static readonly BethesdaGame[] DefaultXexGames =
    [
        BethesdaGame.Oblivion,
        BethesdaGame.Fallout3,
        BethesdaGame.FalloutNewVegas,
        BethesdaGame.Skyrim
    ];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-game-layouts-").FullName;

    /// <summary>Every path is engine-relative: backslashes, no leading separator, no parent segment.</summary>
    [Fact]
    public void EveryPathIsEngineRelative()
    {
        foreach (var layout in GameLayouts.All)
        {
            foreach (var path in new[] { layout.ExecutablePath, layout.RootPath, layout.MasterPath ?? string.Empty })
            {
                Assert.False(path.Contains('/', StringComparison.Ordinal), path);
                Assert.False(path.StartsWith('\\'), path);
                Assert.DoesNotContain("..", path.Split('\\'));
            }

            Assert.False(string.IsNullOrEmpty(layout.ExecutablePath));
            Assert.Equal(layout.ExecutablePath.Split('\\')[^1], layout.ExecutableName);
        }
    }

    /// <summary>A classic row's game has install markers, and a wrapper's program lies under its root.</summary>
    [Fact]
    public void EveryClassicRowIsConfirmedByMarkers()
    {
        foreach (var layout in GameLayouts.All.Where(row => row.IsClassic))
        {
            Assert.NotEmpty(GameProfiles.For(layout.Game).InstallMarkers);
            if (layout.RootPath.Length > 0)
            {
                Assert.StartsWith(layout.RootPath + "\\", layout.ExecutablePath, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     A plugin row names one of the eight masters, which the name rule maps to the row's game (Morrowind's master
    ///     is TES3 and decided by its structure: the name rule lists no Morrowind hint).
    /// </summary>
    [Fact]
    public void EveryPluginRowNamesItsGamesMaster()
    {
        foreach (var layout in GameLayouts.All.Where(row => !row.IsClassic))
        {
            Assert.Equal(string.Empty, layout.RootPath);
            var name = layout.MasterPath!.Split('\\')[^1];
            Assert.Contains(name, MasterNames);
            if (layout.Game != BethesdaGame.Morrowind)
            {
                Assert.Equal(layout.Game, GameProfiles.ResolveByNames([name]));
            }

            Assert.True(GameLayouts.IsMasterFileName(layout.Game, name.ToUpperInvariant()));
        }
    }

    /// <summary>
    ///     25 plugin rows and 34 classic rows, including the original Fallout Tactics Disc 1 launcher.
    /// </summary>
    [Fact]
    public void TheTableIncludesTheOriginalTacticsDiscLayout()
    {
        Assert.Equal(59, GameLayouts.All.Count);
        Assert.Equal(25, GameLayouts.All.Count(layout => !layout.IsClassic));
        Assert.Equal(34, GameLayouts.All.Count(layout => layout.IsClassic));
        Assert.Contains(GameLayouts.ForExecutableName("FalloutTacticsLauncher.exe"), layout =>
            layout.Game == BethesdaGame.FalloutTactics &&
            layout.ExecutablePath == @"Disc 1\FalloutTacticsLauncher.exe" && layout.RootPath == "Disc 1");
    }

    /// <summary>A program name finds its rows in table order, whatever its case; a master is per game.</summary>
    [Fact]
    public void NamesMatchIgnoringCaseAndMastersStayPerGame()
    {
        Assert.Equal(DefaultXexGames, GameLayouts.ForExecutableName("DEFAULT.XEX").Select(layout => layout.Game));
        Assert.Equal(2, GameLayouts.ForExecutableName("falloutlauncher.exe").Count());
        Assert.Empty(GameLayouts.ForExecutableName("notes.exe"));
        Assert.True(GameLayouts.IsMasterFileName(BethesdaGame.FalloutNewVegas, "falloutnv.esm"));
        Assert.False(GameLayouts.IsMasterFileName(BethesdaGame.Fallout3, "FalloutNV.esm"));
        Assert.False(GameLayouts.IsMasterFileName(BethesdaGame.FalloutNewVegas, "DeadMoney.esm"));
    }

    /// <summary>
    ///     A classic platform: Brotherhood of Steel by its boot file, the J2ME titles by their runtime, any other game its first
    ///     row (Van Buren's F3.exe row says PC; without the row it would be Unknown).
    /// </summary>
    [Fact]
    public void ClassicPlatformFollowsTheBootFileRuntimeOrFirstRow()
    {
        var xbox = Directory.CreateDirectory(Path.Combine(_root, "xbox")).FullName;
        File.WriteAllBytes(Path.Combine(xbox, "default.xbe"), [0x01]);
        var ps2 = Directory.CreateDirectory(Path.Combine(_root, "ps2")).FullName;
        File.WriteAllBytes(Path.Combine(ps2, "SYSTEM.CNF"), [0x01]);
        var bos = GameProfiles.For(BethesdaGame.FalloutBrotherhoodOfSteel);

        Assert.Equal(GameSourcePlatform.Xbox, GameLayouts.ClassicPlatform(bos, xbox));
        Assert.Equal(GameSourcePlatform.PlayStation2, GameLayouts.ClassicPlatform(bos, ps2));
        Assert.Equal(GameSourcePlatform.Pc,
            GameLayouts.ClassicPlatform(GameProfiles.For(BethesdaGame.Daggerfall), _root));
        Assert.Equal(GameSourcePlatform.Psp,
            GameLayouts.ClassicPlatform(GameProfiles.For(BethesdaGame.OblivionPsp), _root));
        Assert.Equal(GameSourcePlatform.NGage,
            GameLayouts.ClassicPlatform(GameProfiles.For(BethesdaGame.Shadowkey), _root));
        Assert.Equal(GameSourcePlatform.J2me,
            GameLayouts.ClassicPlatform(GameProfiles.For(BethesdaGame.OblivionMobile), _root));
        Assert.Equal(GameSourcePlatform.Pc,
            GameLayouts.ClassicPlatform(GameProfiles.For(BethesdaGame.VanBuren), _root));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
