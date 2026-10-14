using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Video;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Video;

/// <summary>
///     <c>video info</c> and <c>video export</c> draw a FLIC as the player of the game its input belongs to: a loose FLIC
///     whose own directory is an Arena install root, or a root entry of an archive lying there, takes Arena's
///     repeat-pair fill; a FLIC below that root, or anywhere else, takes the format's; <c>--player</c> forces either.
///     Every input is synthetic: an Arena install is a directory holding Arena's two marker files, and the movie is
///     <see cref="FlicPairFillFixture" />, whose frame 1 tells the two playbacks apart.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class VideoCommandPlayerTests
{
    private const string ArenaPlayer = "Arena's ACD.EXE (repeat pairs through its doubleword fill)";

    /// <summary>Which playback each place and <c>--player</c> value gives.</summary>
    /// <param name="layout">Where the movie sits: see <see cref="Place" />.</param>
    /// <param name="player">The <c>--player</c> value.</param>
    /// <param name="arenaFill">Whether the movie takes <see cref="FlicPlayback.ArenaAcd" />.</param>
    [Theory]
    [InlineData("arena-root", "auto", true)]
    [InlineData("arena-demos", "auto", false)]
    [InlineData("plain", "auto", false)]
    [InlineData("arena-root", "format", false)]
    [InlineData("plain", "arena", true)]
    [InlineData("arena-root-archive", "auto", true)]
    [InlineData("arena-root-archive-subfolder", "auto", false)]
    [InlineData("arena-demos-archive", "auto", false)]
    public void ResolveFlicPlayback_FollowsTheInputsInstall(string layout, string player, bool arenaFill)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (input, entry) = Place(directory.Path, layout);

        Assert.Equal(arenaFill ? FlicPlayback.ArenaAcd : FlicPlayback.Format,
            VideoCommand.ResolveFlicPlayback(input, entry, player));
    }

    /// <summary>An unknown <c>--player</c> value is refused, never read as the format.</summary>
    [Fact]
    public void ResolveFlicPlayback_RefusesAnUnknownPlayer()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (input, _) = Place(directory.Path, "plain");

        Assert.Throws<ArgumentOutOfRangeException>(() => VideoCommand.ResolveFlicPlayback(input, null, "delta-v"));
    }

    /// <summary><c>video info</c> names the player it drew with, and how it was chosen.</summary>
    /// <param name="layout">Where the movie sits: see <see cref="Place" />.</param>
    /// <param name="player">The <c>--player</c> value.</param>
    /// <param name="expected">The table's Player row.</param>
    [Theory]
    [InlineData("arena-root", "auto", ArenaPlayer + ", from the input's game")]
    [InlineData("arena-root", "format", "FLC format, forced")]
    [InlineData("plain", "auto", "FLC format, from the input's game")]
    [InlineData("arena-root-archive", "auto", ArenaPlayer + ", from the input's game")]
    [InlineData("arena-demos-archive", "auto", "FLC format, from the input's game")]
    public async Task Info_NamesThePlayer(string layout, string player, string expected)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (input, entry) = Place(directory.Path, layout);
        string[] arguments = entry is null
            ? ["info", input, "--player", player]
            : ["info", input, "-e", entry, "--player", player];

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), arguments, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"Frames\s+\S\s+10\s+\S", output);
        Assert.Matches(@"Player\s+\S\s+" + Regex.Escape(expected) + @"\s+\S", output);
    }

    /// <summary>
    ///     <c>video export</c> writes the player's pixels: from an Arena install's root, frame 1 (the only frame the
    ///     playbacks draw differently) differs from <c>--player format</c>'s and frame 0 does not, byte for byte, since
    ///     the PNG writer is deterministic.
    /// </summary>
    [Fact]
    public async Task Export_WritesThePlayersPixels()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var (input, _) = Place(directory.Path, "arena-root");
        var arena = Path.Combine(directory.Path, "out-arena");
        var format = Path.Combine(directory.Path, "out-format");

        var (arenaExit, arenaOutput) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), ["export", input, "-o", arena], TestContext.Current.CancellationToken);
        var (formatExit, formatOutput) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), ["export", input, "-o", format, "--player", "format"],
            TestContext.Current.CancellationToken);

        Assert.Equal((0, 0), (arenaExit, formatExit));
        Assert.Contains("player: " + ArenaPlayer + ", from the input's game", arenaOutput, StringComparison.Ordinal);
        Assert.Contains("player: FLC format, forced", formatOutput, StringComparison.Ordinal);
        Assert.Equal(10, Directory.EnumerateFiles(arena, "PAIR_f*.png").Count());
        Assert.Equal(
            await File.ReadAllBytesAsync(Path.Combine(format, "PAIR_f000.png"), TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(Path.Combine(arena, "PAIR_f000.png"), TestContext.Current.CancellationToken));
        Assert.NotEqual(
            await File.ReadAllBytesAsync(Path.Combine(format, "PAIR_f001.png"), TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(Path.Combine(arena, "PAIR_f001.png"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Lays one movie out under <paramref name="root" /> and returns the input and archive entry naming it. An Arena
    ///     install is a directory holding GLOBAL.BSA and TEMPLATE.DAT, the profile's two install markers.
    /// </summary>
    /// <remarks>
    ///     arena-root: PAIR.FLC loose in the install. arena-demos: PAIR.FLC under the install's DEMOS folder. plain: PAIR.FLC
    ///     in a directory that is no install. arena-root-archive: entry PAIR.FLC of the install's GLOBAL.BSA.
    ///     arena-root-archive-subfolder: an entry path with a folder, SUB\PAIR.FLC, of that GLOBAL.BSA (the playback is
    ///     chosen before the archive is read). arena-demos-archive: entry PAIR.FLC of a GLOBAL.BSA under DEMOS, where the
    ///     Arena CD keeps the Delta-V demo's.
    /// </remarks>
    private static (string Input, string? Entry) Place(string root, string layout)
    {
        var movie = FlicPairFillFixture.Create();
        var install = Directory.CreateDirectory(Path.Combine(root, "ARENA")).FullName;
        var archive = ArenaBsa(("PAIR.FLC", movie), ("NOTES.TXT", "Arena"u8.ToArray()));
        File.WriteAllBytes(Path.Combine(install, "GLOBAL.BSA"), archive);
        File.WriteAllBytes(Path.Combine(install, "TEMPLATE.DAT"), []);
        var demos = Directory.CreateDirectory(Path.Combine(install, "DEMOS")).FullName;
        var plain = Directory.CreateDirectory(Path.Combine(root, "PLAIN")).FullName;
        switch (layout)
        {
            case "arena-root":
                return (Write(install, "PAIR.FLC", movie), null);
            case "arena-demos":
                return (Write(demos, "PAIR.FLC", movie), null);
            case "plain":
                return (Write(plain, "PAIR.FLC", movie), null);
            case "arena-root-archive":
                return (Path.Combine(install, "GLOBAL.BSA"), "PAIR.FLC");
            case "arena-root-archive-subfolder":
                return (Path.Combine(install, "GLOBAL.BSA"), "SUB\\PAIR.FLC");
            case "arena-demos-archive":
                return (Write(demos, "GLOBAL.BSA", archive), "PAIR.FLC");
            default:
                throw new ArgumentOutOfRangeException(nameof(layout), layout, "Unknown layout.");
        }
    }

    /// <summary>Writes one file and returns its path.</summary>
    private static string Write(string directory, string name, byte[] bytes)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>An Arena-style BSA: u16 count, payloads back to back, then 18-byte directory records at the end.</summary>
    private static byte[] ArenaBsa(params (string Name, byte[] Bytes)[] entries)
    {
        var bsa = new List<byte>();
        var count = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)entries.Length);
        bsa.AddRange(count);
        foreach (var (_, bytes) in entries)
        {
            bsa.AddRange(bytes);
        }

        foreach (var (name, bytes) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(14), (uint)bytes.Length);
            bsa.AddRange(record);
        }

        return [.. bsa];
    }
}
