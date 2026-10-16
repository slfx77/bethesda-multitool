using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Video;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Smacker;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Video;

/// <summary>
///     <c>video info</c> and <c>video export</c> show a Smacker movie as the player of the install its input leads to:
///     the stored and displayed sizes, the mode and what decided it, and PNGs of the frames the player shows unless
///     <c>--layout stored</c> asks for the stored rows. Every input is synthetic: a 4x4 Y-interlaced (header 2) movie of
///     orange rows whose palette entry 0 is teal, on a Play-disc folder beside a Redguard install's extracted folder (its
///     two marker files and a SYSTEM.INI), in a folder with no install near it, or inside a PKZIP archive standing for a
///     stored disc read through <c>-e</c>.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class VideoCommandSmackerTests
{
    private static readonly byte[] Orange = [63, 16, 0];
    private static readonly byte[] Teal = [0, 32, 48];

    /// <summary>
    ///     The retail layout: info names the stored 4x4, the header's Y-interlaced flag, the displayed 4x8, the black-line
    ///     mode, RG.EXE as the player and the SYSTEM.INI it read with its value.
    /// </summary>
    [Fact]
    public async Task Info_StatesTheSizesTheModeAndTheSystemIni()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (movie, systemIni) = Retail(directory.Path, 1);

        var (exitCode, output) = await InvokeAsync(["info", movie]);

        Assert.Equal(0, exitCode);
        Assert.Matches(Row("Stored size", "4x4"), output);
        Assert.Matches(Row("Header Y flag", "0x2 (Y-interlaced)"), output);
        Assert.Matches(Row("Displayed size", "4x8"), output);
        Assert.Contains("black-line interlaced (stored row r on display line 2r", output, StringComparison.Ordinal);
        Assert.Contains("Redguard's RG.EXE, from the movie's source", output, StringComparison.Ordinal);
        Assert.Matches(Row("SYSTEM.INI", systemIni), output);
        Assert.Contains("SMK_interlace = 1 (stored word 1) in " + systemIni, output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each <c>--player</c> value: format follows the header (black lines for header 2), battlespire line-doubles it,
    ///     redguard reads the install's SYSTEM.INI (0 here: line-doubled), and redguard with no install takes the named
    ///     missing-key default and says so.
    /// </summary>
    /// <param name="player">The --player value.</param>
    /// <param name="withInstall">Whether the movie lies beside a Redguard install with SMK_interlace 0.</param>
    /// <param name="mode">The display mode's leading words the table must print.</param>
    /// <param name="decision">Words the Player or Decided by rows must print.</param>
    [Theory]
    [InlineData("format", true, "black-line interlaced", "forced (--player format)")]
    [InlineData("battlespire", true, "line-doubled", "forced (--player battlespire)")]
    [InlineData("redguard", true, "line-doubled", "SMK_interlace = 0 (stored word 0)")]
    [InlineData("redguard", false, "line-doubled", "not found: RG.EXE missing-key default 0")]
    [InlineData("auto", false, "black-line interlaced", "no Redguard or Battlespire install")]
    public async Task Info_FollowsThePlayerOption(string player, bool withInstall, string mode, string decision)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var movie = withInstall ? Retail(directory.Path, 0).Movie : Loose(directory.Path);

        var (exitCode, output) = await InvokeAsync(["info", movie, "--player", player]);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"Display mode\s+\S\s+" + Regex.Escape(mode), output);
        Assert.Contains(decision, output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Export writes the frames the player shows: 4x8 PNGs by default, the stored 4x4 rows with --layout stored, and
    ///     under the retail setting (1) other bytes than under the format's doubled reading of a Y-doubled header would be:
    ///     the black-line PNG and the line-doubled PNG differ, and the summary names the mode, the player and the rule.
    /// </summary>
    [Fact]
    public async Task Export_WritesTheDisplayFramesUnlessAskedForTheStoredRows()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (movie, _) = Retail(directory.Path, 1);
        var display = Path.Combine(directory.Path, "out-display");
        var stored = Path.Combine(directory.Path, "out-stored");
        var doubled = Path.Combine(directory.Path, "out-doubled");

        var (displayExit, displayOutput) = await InvokeAsync(["export", movie, "-o", display]);
        var (storedExit, _) = await InvokeAsync(["export", movie, "-o", stored, "--layout", "stored"]);
        var (doubledExit, _) = await InvokeAsync(["export", movie, "-o", doubled, "--player", "battlespire"]);

        Assert.Equal((0, 0, 0), (displayExit, storedExit, doubledExit));
        Assert.Equal((4, 8), await PngSizeAsync(Path.Combine(display, "SCENE_f00000.png")));
        Assert.Equal((4, 4), await PngSizeAsync(Path.Combine(stored, "SCENE_f00000.png")));
        Assert.Equal((4, 8), await PngSizeAsync(Path.Combine(doubled, "SCENE_f00000.png")));
        Assert.NotEqual(
            await File.ReadAllBytesAsync(Path.Combine(display, "SCENE_f00000.png"), TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(Path.Combine(doubled, "SCENE_f00000.png"), TestContext.Current.CancellationToken));
        Assert.Contains("written 4x8 (black-line-interlaced)", displayOutput, StringComparison.Ordinal);
        Assert.Contains("player: Redguard's RG.EXE", displayOutput, StringComparison.Ordinal);
        Assert.Contains("black-line-interlaced: RG.EXE ignores the header's Y flag", displayOutput, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A player of the other format is refused with its reason, never read as the format's: arena on a Smacker movie,
    ///     redguard and battlespire on a FLIC.
    /// </summary>
    [Fact]
    public async Task APlayerOfTheOtherFormatIsRefused()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var movie = Loose(directory.Path);
        var flic = Path.Combine(directory.Path, "plain", "case", "LABEL.FLC");
        await File.WriteAllBytesAsync(flic, FlicMediaFixture.Create(), TestContext.Current.CancellationToken);

        var (smackerExit, smackerOutput) = await InvokeAsync(["info", movie, "--player", "arena"]);
        var (flicExit, flicOutput) = await InvokeAsync(["info", flic, "--player", "redguard"]);
        var (exportExit, _) = await InvokeAsync(["export", flic, "-o", Path.Combine(directory.Path, "out"),
            "--player", "battlespire"]);

        Assert.Equal((1, 1, 1), (smackerExit, flicExit, exportExit));
        Assert.Contains("a Smacker movie takes auto, format, redguard or battlespire", smackerOutput, StringComparison.Ordinal);
        Assert.Contains("a FLIC takes auto, format or arena", flicOutput, StringComparison.Ordinal);
    }

    /// <summary>The resolver the commands share, called directly: auto routes, the others force.</summary>
    [Fact]
    public void ResolveSmackerPlayback_RoutesOrForces()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (movie, systemIni) = Retail(directory.Path, 1);

        var auto = VideoCommand.ResolveSmackerPlayback(movie, null, "auto");
        var format = VideoCommand.ResolveSmackerPlayback(movie, null, "format");

        Assert.Equal((SmackerPlayer.Redguard, systemIni, 1), (auto.Player, auto.SystemIniPath, auto.SmkInterlace));
        Assert.Equal(SmackerPlayer.Format, format.Player);
        Assert.Throws<ArgumentOutOfRangeException>(() => VideoCommand.ResolveSmackerPlayback(movie, null, "delta-v"));
    }

    /// <summary>
    ///     An entry of a stored disc read through <c>-e</c> takes the player the disc's own entries name: the Battlespire
    ///     CD (the batspire install in it) line-doubles the header-2 movie under GAME.EXE, and the Play disc (Intro.SMK and
    ///     FindRedguard.exe at its root, no install beside it) line-doubles it under RG.EXE's missing-key default and says
    ///     so. Read as a loose file, the same bytes follow the header (black lines), the near miss.
    /// </summary>
    [Fact]
    public async Task Info_AnEntryOfAStoredDiscTakesItsGamesPlayer()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var loose = Loose(directory.Path);
        var cd = Image(Path.Combine(directory.Path, "media", "bs"), "BATTLESPIRE.zip", "videos/CHOP2.SMK",
            "batspire/GAMEDATA/3D.BS6", "batspire/GAMEDATA/BSI.BSA");
        var play = Image(Path.Combine(directory.Path, "media", "rg"), "PLAY.zip", "Intro.smk", "FindRedguard.exe");

        var (cdExit, cdOutput) = await InvokeAsync(["info", cd, "-e", "videos/CHOP2.SMK"]);
        var (playExit, playOutput) = await InvokeAsync(["info", play, "-e", "Intro.smk"]);
        var (looseExit, looseOutput) = await InvokeAsync(["info", loose]);

        Assert.Equal((0, 0, 0), (cdExit, playExit, looseExit));
        Assert.Matches(@"Display mode\s+\S\s+line-doubled", cdOutput);
        Assert.Contains("Battlespire's GAME.EXE", cdOutput, StringComparison.Ordinal);
        Assert.Matches(@"Display mode\s+\S\s+line-doubled", playOutput);
        Assert.Matches(Row("SYSTEM.INI", "not found: RG.EXE missing-key default 0"), playOutput);
        Assert.Matches(@"Display mode\s+\S\s+black-line interlaced", looseOutput);
    }

    /// <summary>
    ///     Lays out a retail-style build under <paramref name="root" />: Disc 1's extracted install with a SYSTEM.INI
    ///     holding <paramref name="smkInterlace" />, and the movie on Disc 2.
    /// </summary>
    private static (string Movie, string SystemIni) Retail(string root, int smkInterlace)
    {
        var install = Directory.CreateDirectory(Path.Combine(root, "build", "Disc 1 (Install)", "extracted")).FullName;
        File.WriteAllText(Path.Combine(install, "WORLD.INI"), string.Empty);
        File.WriteAllText(Path.Combine(install, "ENGLISH.RTX"), string.Empty);
        var systemIni = Path.Combine(install, RedguardSystemIni.FileName);
        File.WriteAllText(systemIni, "[screen]\r\nsmk_interlace=" + smkInterlace + "\r\n\r\n[system]\r\nfoo=1\r\n");
        var disc = Directory.CreateDirectory(Path.Combine(root, "build", "Disc 2 (Play)")).FullName;
        return (WriteMovie(disc), systemIni);
    }

    /// <summary>The movie two folders below <paramref name="root" />, with no install near it.</summary>
    private static string Loose(string root) =>
        WriteMovie(Directory.CreateDirectory(Path.Combine(root, "plain", "case")).FullName);

    /// <summary>
    ///     A PKZIP archive in <paramref name="folder" /> standing for a stored disc: the movie SCENE.SMK would be, as
    ///     <paramref name="movieEntry" />, and an empty entry for each of <paramref name="markers" />.
    /// </summary>
    private static string Image(string folder, string name, string movieEntry, params string[] markers)
    {
        var path = Path.Combine(Directory.CreateDirectory(folder).FullName, name);
        SmackerFixtureFrame[] frames = [new(Orange, null, Teal)];
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = zip.CreateEntry(movieEntry).Open())
        {
            stream.Write(SmackerMediaFixture.Create(frames, 0, flags: SmackerFile.FlagYInterlaced));
        }

        foreach (var marker in markers)
        {
            zip.CreateEntry(marker).Open().Dispose();
        }

        return path;
    }

    /// <summary>Writes SCENE.SMK: one frame of orange rows, palette entry 0 teal, header flag 2 (Y-interlaced).</summary>
    private static string WriteMovie(string folder)
    {
        SmackerFixtureFrame[] frames = [new(Orange, null, Teal)];
        var path = Path.Combine(folder, "SCENE.SMK");
        File.WriteAllBytes(path, SmackerMediaFixture.Create(frames, 0, flags: SmackerFile.FlagYInterlaced));
        return path;
    }

    /// <summary>Runs the video command against the recording console.</summary>
    private static Task<(int ExitCode, string Output)> InvokeAsync(string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(VideoCommand.Create(), arguments, TestContext.Current.CancellationToken);

    /// <summary>A table row holding exactly <paramref name="value" /> after its label.</summary>
    private static string Row(string label, string value) =>
        Regex.Escape(label) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S";

    /// <summary>A PNG's width and height from its IHDR chunk.</summary>
    private static async Task<(int Width, int Height)> PngSizeAsync(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }
}
