using System.Globalization;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The rule that finds a Smacker movie's game and install, on real temporary folders laid out as the corpus lays its
///     builds out: the retail Redguard build (the Play disc beside Disc 1's extracted install), the Steam install (the
///     image inside the install folder), the Battlespire CD (a videos folder beside the batspire install), the stored
///     discs alone (PKZIP archives standing in for the images), and no install. A Redguard install is its two marker
///     files (WORLD.INI, ENGLISH.RTX), a Battlespire one GAMEDATA\3D.BS6 and GAMEDATA\BSI.BSA, and the Play disc a root
///     holding Intro.SMK and FindRedguard.exe. Each rule is scored against its near miss: the Play disc without its
///     autorun, the CD image without its install, the other game's nearer install, installs of both games, an install
///     one level too deep, a sibling past the probe limit.
/// </summary>
public sealed class SmackerPlaybackRoutingTests : IDisposable
{
    private static readonly byte[] NoBytes = [];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-smk-route-").FullName;

    /// <summary>Deletes only this test's temporary folder.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     The retail build: the Play disc (Intro.SMK and FindRedguard.exe in its folder) finds Disc 1's extracted install
    ///     two levels below the build root and reads its SYSTEM.INI (1: black lines), naming both.
    /// </summary>
    [Fact]
    public void ThePlayDiscFindsTheInstallBesideIt()
    {
        var build = Folder("retail");
        var install = RedguardInstall(Path.Combine(build, "Disc 1 (Install)", "extracted"), "smk_interlace=1");
        var disc = PlayDisc(Path.Combine(build, "Disc 2 (Play)"));

        var playback = SmackerPlaybackRouting.SelectForFile(Path.Combine(disc, "Intro.smk"));

        Assert.Equal(SmackerPlayer.Redguard, playback.Player);
        Assert.Equal(Path.Combine(install, RedguardSystemIni.FileName), playback.SystemIniPath);
        Assert.Equal(1, playback.SmkInterlace);
        Assert.Contains("is Redguard's Play disc", playback.Origin, StringComparison.Ordinal);
        Assert.Contains("the SYSTEM.INI of the Redguard install at " + install, playback.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     The Play disc with no install in reach is still Redguard's: RG.EXE with the named missing-key default (0,
    ///     line-doubled), said in the label. Its near miss, the same folder without the disc's autorun, names no game and
    ///     follows the header (black lines for header 2), so the identity is the two files, not a movie named Intro.
    /// </summary>
    [Fact]
    public void ThePlayDiscAloneTakesTheMissingKeyDefault()
    {
        var disc = PlayDisc(Folder("alone", "Disc 2 (Play)"));
        var bare = Folder("bare", "Disc 2 (Play)");
        var bareMovie = Movie(bare, "Intro.smk");

        var playDisc = SmackerPlaybackRouting.SelectForFile(Path.Combine(disc, "Intro.smk"));
        var noAutorun = SmackerPlaybackRouting.SelectForFile(bareMovie);

        Assert.Equal(SmackerPlayer.Redguard, playDisc.Player);
        Assert.Null(playDisc.SystemIniPath);
        Assert.Equal(RedguardSystemIni.SmkInterlaceWithoutSystemIni, playDisc.SmkInterlace);
        Assert.Equal("not found: RG.EXE missing-key default 0", playDisc.SystemIniLabel);
        Assert.Contains("no Redguard install lies within", playDisc.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.LineDoubled,
            SmackerPresentation.Resolve(playDisc, SmackerFile.FlagYInterlaced).Mode);
        Assert.Equal(SmackerPlayer.Format, noAutorun.Player);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(noAutorun, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     The Play disc beside both games' installs takes Redguard's, though Battlespire's sorts first and lies as near:
    ///     a folder search that took the first install would show Redguard's movies line-doubled under GAME.EXE's name.
    /// </summary>
    [Fact]
    public void ThePlayDiscPassesOverTheOtherGamesInstall()
    {
        var games = Folder("games");
        BattlespireInstall(Path.Combine(games, "Battlespire"));
        var redguard = RedguardInstall(Path.Combine(games, "Redguard"), "smk_interlace=1");
        var disc = PlayDisc(Path.Combine(games, "Redguard Disc 2"));

        var playback = SmackerPlaybackRouting.SelectForFile(Path.Combine(disc, "Intro.smk"));

        Assert.Equal(SmackerPlayer.Redguard, playback.Player);
        Assert.Equal(Path.Combine(redguard, RedguardSystemIni.FileName), playback.SystemIniPath);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     A movie whose own place names no game takes the one install in reach and says it was the only one; with both
    ///     games' installs in reach it names neither and follows the header, giving both installs as the reason.
    /// </summary>
    [Fact]
    public void AMovieNamingNoGameTakesAnInstallOnlyWhenOneGameIsInReach()
    {
        var single = Folder("single");
        RedguardInstall(Path.Combine(single, "Redguard"), "smk_interlace=1");
        var lone = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(single, "movies"), "SCENE.SMK"));

        var both = Folder("both");
        RedguardInstall(Path.Combine(both, "Redguard"), "smk_interlace=1");
        BattlespireInstall(Path.Combine(both, "Battlespire"));
        var ambiguous = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(both, "movies"), "SCENE.SMK"));

        Assert.Equal((SmackerPlayer.Redguard, 1), (lone.Player, lone.SmkInterlace));
        Assert.Contains("the only Redguard or Battlespire install the search reached", lone.Origin,
            StringComparison.Ordinal);
        Assert.Equal(SmackerPlayer.Format, ambiguous.Player);
        Assert.Contains("both the Redguard install at", ambiguous.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(ambiguous, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>The Steam install: the image holding the movies lies in the install, whose SYSTEM.INI says 0.</summary>
    [Fact]
    public void AnImageInsideTheInstallReadsTheInstallsSystemIni()
    {
        var install = RedguardInstall(Folder("steam", "Redguard"), "smk_interlace=0");
        var image = Movie(install, "REDGUARD.bin");

        var playback = SmackerPlaybackRouting.SelectForContainer(image);

        Assert.Equal(SmackerPlayer.Redguard, playback.Player);
        Assert.Equal(0, playback.SmkInterlace);
        Assert.Contains("the movie lies in the Redguard install at " + install, playback.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.LineDoubled,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     A Redguard install with no SYSTEM.INI takes the named missing-key default (0, line-doubled) and says so; the
    ///     same install with the file reads it, so the default is not the file's value by accident.
    /// </summary>
    [Fact]
    public void AnInstallWithoutSystemIniTakesTheMissingKeyDefault()
    {
        var install = RedguardInstall(Folder("bare", "Redguard"), null);
        var movie = Movie(install, "Intro.smk");

        var missing = SmackerPlaybackRouting.SelectForFile(movie);
        Assert.Null(missing.SystemIniPath);
        Assert.Equal(RedguardSystemIni.SmkInterlaceWithoutSystemIni, missing.SmkInterlace);
        Assert.Equal("not found: RG.EXE missing-key default 0", missing.SystemIniLabel);

        File.WriteAllText(Path.Combine(install, RedguardSystemIni.FileName), "[screen]\r\nsmk_interlace=1\r\n");
        Assert.Equal(1, SmackerPlaybackRouting.SelectForFile(movie).SmkInterlace);
    }

    /// <summary>The Battlespire CD: the videos folder finds the batspire install beside it, the only one in reach.</summary>
    [Fact]
    public void TheBattlespireVideosFolderFindsItsInstall()
    {
        var build = Folder("battlespire");
        BattlespireInstall(Path.Combine(build, "batspire"));
        Folder("battlespire", "audio");
        var movie = Movie(Path.Combine(build, "videos"), "chop2.smk");

        var playback = SmackerPlaybackRouting.SelectForFile(movie);

        Assert.Equal(SmackerPlayer.Battlespire, playback.Player);
        Assert.Equal(SmackerDisplayMode.LineDoubled, SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
        Assert.Equal(SmackerDisplayMode.AsStored, SmackerPresentation.Resolve(playback, 0).Mode);
    }

    /// <summary>
    ///     The Battlespire CD image alone: its own entries hold the install in its batspire folder, so its movies show as
    ///     GAME.EXE shows them (header 2 line-doubled). The same image without the install's two archives names no game
    ///     and follows the header (black lines), the near miss the stored CD took before its entries were read.
    /// </summary>
    [Fact]
    public void TheBattlespireCdImageNamesItsGameByTheInstallItHolds()
    {
        var cd = Image(Path.Combine(Folder("bs-media"), "BATTLESPIRE.zip"), ("batspire/GAMEDATA/3D.BS6", NoBytes),
            ("batspire/GAMEDATA/BSI.BSA", NoBytes), ("videos/CHOP2.SMK", NoBytes));
        var noInstall = Image(Path.Combine(Folder("bs-bare"), "BATTLESPIRE.zip"), ("batspire/GAME.EXE", NoBytes),
            ("videos/CHOP2.SMK", NoBytes));

        var playback = SmackerPlaybackRouting.SelectForContainer(cd);
        var bare = SmackerPlaybackRouting.SelectForContainer(noInstall);

        Assert.Equal(SmackerPlayer.Battlespire, playback.Player);
        Assert.Contains("holds the Battlespire install in its folder batspire", playback.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.LineDoubled,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
        Assert.Equal(SmackerPlayer.Format, bare.Player);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(bare, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     The Play disc image alone (Intro.SMK and FindRedguard.exe at its root, no install beside it) is Redguard's with
    ///     the named missing-key default; the image with a Redguard install beside it reads that install's SYSTEM.INI.
    /// </summary>
    [Fact]
    public void ThePlayDiscImageNamesRedguard()
    {
        var alone = Image(Path.Combine(Folder("rg-media", "Disc 2 (Play)"), "PLAY.zip"), ("Intro.smk", NoBytes),
            ("FindRedguard.exe", NoBytes), ("WIN.SMK", NoBytes));
        var build = Folder("rg-build");
        var install = RedguardInstall(Path.Combine(build, "Disc 1 (Install)", "extracted"), "smk_interlace=1");
        var beside = Image(Path.Combine(Folder("rg-build", "Disc 2 (Play)"), "PLAY.zip"), ("Intro.smk", NoBytes),
            ("FindRedguard.exe", NoBytes));

        var missing = SmackerPlaybackRouting.SelectForContainer(alone);
        var found = SmackerPlaybackRouting.SelectForContainer(beside);

        Assert.Equal((SmackerPlayer.Redguard, (string?)null), (missing.Player, missing.SystemIniPath));
        Assert.Equal("not found: RG.EXE missing-key default 0", missing.SystemIniLabel);
        Assert.Contains("is Redguard's Play disc", missing.Origin, StringComparison.Ordinal);
        Assert.Equal((Path.Combine(install, RedguardSystemIni.FileName), 1), (found.SystemIniPath, found.SmkInterlace));
    }

    /// <summary>
    ///     A Redguard install inside an image (at its root, or in a top-level folder) is the movie's install, and its
    ///     SYSTEM.INI is read there, named by the image's path and the entry's.
    /// </summary>
    [Fact]
    public void ARedguardInstallInsideAnImageReadsItsOwnSystemIni()
    {
        var systemIni = Encoding.Latin1.GetBytes("[screen]\r\nsmk_interlace=1\r\n");
        var atRoot = Image(Path.Combine(Folder("rg-root"), "INSTALL.zip"), ("WORLD.INI", NoBytes),
            ("ENGLISH.RTX", NoBytes), ("SYSTEM.INI", systemIni), ("Intro.smk", NoBytes));
        var inFolder = Image(Path.Combine(Folder("rg-folder"), "INSTALL.zip"), ("Redguard/WORLD.INI", NoBytes),
            ("Redguard/ENGLISH.RTX", NoBytes), ("Redguard/system.ini", systemIni), ("movies/Intro.smk", NoBytes));

        var root = SmackerPlaybackRouting.SelectForContainer(atRoot);
        var folder = SmackerPlaybackRouting.SelectForContainer(inFolder);

        Assert.Equal((SmackerPlayer.Redguard, 1), (root.Player, root.SmkInterlace));
        Assert.Equal(Path.Combine(atRoot, "SYSTEM.INI"), root.SystemIniPath);
        Assert.Equal((SmackerPlayer.Redguard, 1), (folder.Player, folder.SmkInterlace));
        Assert.Equal(Path.Combine(inFolder, "Redguard", "system.ini"), folder.SystemIniPath);
        Assert.Contains("holds the Redguard install in its folder Redguard", folder.Origin, StringComparison.Ordinal);
    }

    /// <summary>No install anywhere near: RAD's header rule, saying what was searched.</summary>
    [Fact]
    public void NoInstallFollowsTheHeader()
    {
        var movie = Movie(Folder("plain", "case"), "Intro.smk");

        var playback = SmackerPlaybackRouting.SelectForFile(movie);

        Assert.Equal(SmackerPlayer.Format, playback.Player);
        Assert.Contains("no Redguard or Battlespire install", playback.Origin, StringComparison.Ordinal);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(playback, SmackerFile.FlagYInterlaced).Mode);
    }

    /// <summary>
    ///     The depth bound: an install three folder levels below the build root is not found; the same install two levels
    ///     down is.
    /// </summary>
    [Fact]
    public void AnInstallBelowTheSearchDepthIsNotFound()
    {
        var deep = Folder("deep");
        RedguardInstall(Path.Combine(deep, "a", "b", "install"), "smk_interlace=1");
        var tooDeep = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(deep, "disc"), "Intro.smk"));

        var near = Folder("near");
        RedguardInstall(Path.Combine(near, "a", "install"), "smk_interlace=1");
        var found = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(near, "disc"), "Intro.smk"));

        Assert.Equal(SmackerPlayer.Format, tooDeep.Player);
        Assert.Equal(SmackerPlayer.Redguard, found.Player);
    }

    /// <summary>
    ///     The probe limit: 70 empty sibling folders sorted before the install exhaust the 64 probes and the search says it
    ///     stopped; with 10 of them the install is found.
    /// </summary>
    [Fact]
    public void TheSearchStopsAtItsProbeLimit()
    {
        var crowded = Folder("crowded");
        CreateSiblings(crowded, 70);
        RedguardInstall(Path.Combine(crowded, "zz"), "smk_interlace=1");
        var stopped = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(crowded, "disc"), "Intro.smk"));

        var roomy = Folder("roomy");
        CreateSiblings(roomy, 10);
        RedguardInstall(Path.Combine(roomy, "zz"), "smk_interlace=1");
        var found = SmackerPlaybackRouting.SelectForFile(Movie(Path.Combine(roomy, "disc"), "Intro.smk"));

        Assert.Equal(SmackerPlayer.Format, stopped.Player);
        Assert.Contains("stopped at its limit of " + SmackerPlaybackRouting.SearchLimit, stopped.Origin,
            StringComparison.Ordinal);
        Assert.Equal(SmackerPlayer.Redguard, found.Player);
    }

    /// <summary>
    ///     Nearest first: for the Play disc, a Redguard install below the disc's own folder wins over one below its
    ///     parent, though the parent's sorts first by name; the two say different values, so the winner is visible.
    /// </summary>
    [Fact]
    public void TheMoviesOwnFolderIsSearchedBeforeItsParent()
    {
        var build = Folder("order");
        RedguardInstall(Path.Combine(build, "a-redguard"), "smk_interlace=1");
        var disc = PlayDisc(Path.Combine(build, "disc"));
        var own = RedguardInstall(Path.Combine(disc, "z-redguard"), "smk_interlace=0");

        var playback = SmackerPlaybackRouting.SelectForFile(Path.Combine(disc, "Intro.smk"));

        Assert.Equal((Path.Combine(own, RedguardSystemIni.FileName), 0), (playback.SystemIniPath, playback.SmkInterlace));
    }

    /// <summary>
    ///     A browse source that declares a game decides by itself: a Redguard install opened as one reads its own
    ///     SYSTEM.INI, a Redguard source that is no folder has none to read, and a Daggerfall install shows the header's
    ///     rule. A source on no disk at all has nothing to search.
    /// </summary>
    [Fact]
    public void ASourcesDeclaredGameDecides()
    {
        var install = RedguardInstall(Folder("declared", "Redguard"), "smk_interlace=1");
        var redguard = GameProfiles.For(BethesdaGame.Redguard);

        var opened = SmackerPlaybackRouting.Select(redguard, install, "movies\\Intro.smk", null);
        var archive = SmackerPlaybackRouting.Select(redguard, Movie(install, "REDGUARD.bin"), "Intro.smk", null);
        var daggerfall = SmackerPlaybackRouting.Select(GameProfiles.For(BethesdaGame.Daggerfall), install, "Intro.smk",
            null);
        var nowhere = SmackerPlaybackRouting.Select(null, "synthetic", "Disc 2\\Intro.smk", null);

        Assert.Equal((SmackerPlayer.Redguard, 1), (opened.Player, opened.SmkInterlace));
        Assert.Equal((SmackerPlayer.Redguard, (string?)null), (archive.Player, archive.SystemIniPath));
        Assert.Equal(SmackerPlayer.Format, daggerfall.Player);
        Assert.Equal(SmackerPlayer.Format, nowhere.Player);
        Assert.Contains("no folder or file on disk", nowhere.Origin, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A folder source that declares no game routes each movie from its own place, as a loose movie does: the Play
    ///     disc folder opened in the browser finds Disc 1's install.
    /// </summary>
    [Fact]
    public void AnUndeclaredFolderSourceRoutesFromTheMoviesPlace()
    {
        var build = Folder("browsed");
        RedguardInstall(Path.Combine(build, "Disc 1 (Install)", "extracted"), "smk_interlace=1");
        var disc = PlayDisc(Path.Combine(build, "Disc 2 (Play)"));

        var playback = SmackerPlaybackRouting.Select(null, disc, "Intro.smk", null);

        Assert.Equal((SmackerPlayer.Redguard, 1), (playback.Player, playback.SmkInterlace));
    }

    /// <summary>
    ///     A forced Redguard player reads the SYSTEM.INI of the Redguard install the movie leads to, and takes the missing
    ///     default when the install found is Battlespire's or there is none; the forced Battlespire and format players read
    ///     nothing.
    /// </summary>
    [Fact]
    public void AForcedPlayerKeepsOnlyARedguardInstallsSetting()
    {
        var install = RedguardInstall(Folder("forced", "Redguard"), "smk_interlace=1");
        var redguard = SmackerPlaybackRouting.FindInstallForFile(Movie(install, "Intro.smk"));
        var battlespireRoot = Folder("forced-bs");
        BattlespireInstall(Path.Combine(battlespireRoot, "batspire"));
        var battlespire = SmackerPlaybackRouting.FindInstallForFile(Movie(Path.Combine(battlespireRoot, "videos"), "x.smk"));

        Assert.Equal(BethesdaGame.Battlespire, battlespire.Game);
        Assert.Equal(1, SmackerPlaybackRouting.Force(SmackerPlayer.Redguard, redguard).SmkInterlace);
        Assert.Null(SmackerPlaybackRouting.Force(SmackerPlayer.Redguard, battlespire).SystemIniPath);
        Assert.Null(SmackerPlaybackRouting.Force(SmackerPlayer.Redguard, null).SystemIniPath);
        Assert.Equal(SmackerPlayer.Battlespire, SmackerPlaybackRouting.Force(SmackerPlayer.Battlespire, redguard).Player);
        Assert.Equal(SmackerPlayer.Format, SmackerPlaybackRouting.Force(SmackerPlayer.Format, redguard).Player);
        Assert.StartsWith("forced", SmackerPlaybackRouting.Force(SmackerPlayer.Format, null).Origin, StringComparison.Ordinal);
    }

    /// <summary>A folder under this test's root, created.</summary>
    private string Folder(params string[] parts) =>
        Directory.CreateDirectory(Path.Combine([_root, .. parts])).FullName;

    /// <summary>A Redguard install: its two marker files and, unless null, a SYSTEM.INI with one [screen] line.</summary>
    private static string RedguardInstall(string root, string? screenLine)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "WORLD.INI"), string.Empty);
        File.WriteAllText(Path.Combine(root, "ENGLISH.RTX"), string.Empty);
        if (screenLine is not null)
        {
            File.WriteAllText(Path.Combine(root, RedguardSystemIni.FileName),
                "[screen]\r\ncandle_mode=2\r\n" + screenLine + "\r\n[system]\r\nrtx_filename=ENGLISH.RTX\r\n");
        }

        return root;
    }

    /// <summary>A Battlespire install: GAMEDATA with its two marker archives.</summary>
    private static void BattlespireInstall(string root)
    {
        var data = Directory.CreateDirectory(Path.Combine(root, "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(data, "3D.BS6"), NoBytes);
        File.WriteAllBytes(Path.Combine(data, "BSI.BSA"), NoBytes);
    }

    /// <summary>A copy of Redguard's Play disc: Intro.smk (a movie, and the file the launcher probes) and FindRedguard.exe.</summary>
    private static string PlayDisc(string folder)
    {
        Movie(folder, "Intro.smk");
        Movie(folder, "FindRedguard.exe");
        return folder;
    }

    /// <summary>An empty file standing for a movie (routing reads only where it lies).</summary>
    private static string Movie(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, NoBytes);
        return path;
    }

    /// <summary>A PKZIP archive standing for a stored disc image, holding the given entries.</summary>
    private static string Image(string path, params (string Name, byte[] Data)[] entries)
    {
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (name, data) in entries)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(data);
            }
        }

        return path;
    }

    /// <summary>Empty sibling folders a00, a01, ... that sort before every other name used here.</summary>
    private static void CreateSiblings(string parent, int count)
    {
        for (var index = 0; index < count; index++)
        {
            Directory.CreateDirectory(Path.Combine(parent, "a" + index.ToString("D2", CultureInfo.InvariantCulture)));
        }
    }
}
