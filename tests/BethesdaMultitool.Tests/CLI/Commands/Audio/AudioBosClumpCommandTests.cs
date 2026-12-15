using System.Buffers.Binary;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio info</c> and <c>audio decode</c> on the sounds with no RIFF header in a Brotherhood of Steel clump: one
///     extracted stream, one section of a clump, and every sound of a clump. Every input is synthetic
///     (<see cref="BosPs2SoundFixture" />); the command runs against a recording console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioBosClumpCommandTests
{
    /// <summary>The report gives the form, the console's exact rate, the channels, the length and the loop.</summary>
    [Fact]
    public async Task Info_ReportsAStreamsFacts()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var mono = Path.Combine(directory.Path, "speech.va1");
        await File.WriteAllBytesAsync(mono, BosPs2SoundFixture.Mono(200, 1), TestContext.Current.CancellationToken);
        var loop = Path.Combine(directory.Path, "music.va1");
        await File.WriteAllBytesAsync(loop, BosPs2SoundFixture.Stereo(100, 2, 15, true),
            TestContext.Current.CancellationToken);

        var (monoExit, monoOutput) = await InvokeAsync(["info", mono]);
        var (loopExit, loopOutput) = await InvokeAsync(["info", loop]);

        Assert.Equal((0, 0), (monoExit, loopExit));
        Assert.Contains("speech.va1 PS2 ADPCM stream, no header", monoOutput, StringComparison.Ordinal);
        AssertRow(monoOutput, "Sample rate", "23977 Hz (23976.5625 Hz on the console)");
        AssertRow(monoOutput, "Channels", "1");
        AssertRow(monoOutput, "Frames", "5628");
        AssertRow(monoOutput, "Duration", "0.235 s");
        AssertRow(monoOutput, "Loops", "no");
        AssertRow(loopOutput, "Sample rate", "48000 Hz");
        AssertRow(loopOutput, "Channels", "2");
        AssertRow(loopOutput, "Loops", "yes (decoded once)");
    }

    /// <summary>
    ///     One section by name, then every sound of the clump: three WAV files, and none for the section that is no
    ///     sound.
    /// </summary>
    [Fact]
    public async Task Decode_WritesOneSoundOrEverySoundOfAClump()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var clump = Path.Combine(directory.Path, "SFX.CLP");
        await File.WriteAllBytesAsync(clump, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
        [
            new BosClumpFixture.Entry(BosAssetHash.Compute("mx_main_menu.va1"), BosPs2SoundFixture.Stereo(100, 2, 15)),
            new BosClumpFixture.Entry(0x11111111, BosPs2SoundFixture.Mono(200, 1)),
            new BosClumpFixture.Entry(0x22222222, BosPs2SoundFixture.Vag(18000, 5, 1)),
            new BosClumpFixture.Entry(0x33333333, "not a sound"u8.ToArray())
        ]), TestContext.Current.CancellationToken);
        var one = Path.Combine(directory.Path, "one");
        var every = Path.Combine(directory.Path, "every");

        var (oneExit, oneOutput) = await InvokeAsync(["decode", clump, "-e", "mx_main_menu.va1", "-o", one]);
        var (everyExit, everyOutput) = await InvokeAsync(["decode", clump, "--all", "-o", every]);

        Assert.Equal((0, 0), (oneExit, everyExit));
        Assert.Contains("48000 Hz, 2 ch, 0.06 s", oneOutput, StringComparison.Ordinal);
        Assert.Equal(["mx_main_menu.wav"], Directory.GetFiles(one).Select(Path.GetFileName));
        Assert.Contains("Decoded 3 file(s)", everyOutput, StringComparison.Ordinal);
        Assert.Equal(["#11111111.wav", "#22222222.wav", "mx_main_menu.wav"],
            Directory.GetFiles(every).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal((23977, 1, 201 * 28 * 2), Facts(Path.Combine(every, "#11111111.wav")));
        Assert.Equal((18000, 1, 6 * 28 * 2), Facts(Path.Combine(every, "#22222222.wav")));
        Assert.Equal((48000, 2, 101 * 28 * 4), Facts(Path.Combine(every, "mx_main_menu.wav")));
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(one, "mx_main_menu.wav"),
                TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(Path.Combine(every, "mx_main_menu.wav"),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Sections that repeat a name each keep a file. The retail SFX.CLP of the PS2 disc repeats six names that have
    ///     an extension, whose second copies once replaced the first ones (2,952 files of 2,958).
    /// </summary>
    [Fact]
    public async Task Decode_KeepsEverySectionThatRepeatsAName()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var clump = Path.Combine(directory.Path, "SFX.CLP");
        var named = BosAssetHash.Compute("mx_main_menu.va1");
        await File.WriteAllBytesAsync(clump, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
        [
            new BosClumpFixture.Entry(named, BosPs2SoundFixture.Mono(200, 1)),
            new BosClumpFixture.Entry(named, BosPs2SoundFixture.Mono(300, 1)),
            new BosClumpFixture.Entry(0x11111111, BosPs2SoundFixture.Mono(200, 1)),
            new BosClumpFixture.Entry(0x11111111, BosPs2SoundFixture.Mono(300, 1))
        ]), TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "out");

        var (exit, text) = await InvokeAsync(["decode", clump, "--all", "-o", output]);

        Assert.Equal(0, exit);
        Assert.Contains("Decoded 4 file(s)", text, StringComparison.Ordinal);
        Assert.Equal(["#11111111.wav", "#11111111~1.wav", "mx_main_menu.wav", "mx_main_menu~1.wav"],
            Directory.GetFiles(output).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal((23977, 1, 201 * 28 * 2), Facts(Path.Combine(output, "mx_main_menu.wav")));
        Assert.Equal((23977, 1, 301 * 28 * 2), Facts(Path.Combine(output, "mx_main_menu~1.wav")));
    }

    /// <summary>An Xbox stream, extracted and inside its clump; nothing in it says whether it loops.</summary>
    [Fact]
    public async Task AnXboxStream_IsReportedAndDecoded()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var loose = Path.Combine(directory.Path, "speech.va1");
        await File.WriteAllBytesAsync(loose, BosXboxStreamFixture.Stream(512, 1000),
            TestContext.Current.CancellationToken);
        var clump = Path.Combine(directory.Path, "sfx.clp");
        await File.WriteAllBytesAsync(clump, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
        [
            new BosClumpFixture.Entry(BosAssetHash.Compute("mx_main_menu.va1"),
                BosXboxStreamFixture.Stream(256, 1000, -2000)),
            new BosClumpFixture.Entry(0x22222222, new byte[20480])
        ]), TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "out");

        var (infoExit, infoOutput) = await InvokeAsync(["info", loose]);
        var (oneExit, _) = await InvokeAsync(["decode", loose, "-o", output]);
        var (everyExit, everyOutput) = await InvokeAsync(["decode", clump, "--all", "-o", output]);

        Assert.Equal((0, 0, 0), (infoExit, oneExit, everyExit));
        Assert.Contains("speech.va1 Xbox ADPCM stream, no header", infoOutput, StringComparison.Ordinal);
        AssertRow(infoOutput, "Sample rate", "24000 Hz");
        AssertRow(infoOutput, "Frames", "36352");
        AssertRow(infoOutput, "Loops", "not stated in the stream");
        Assert.Contains("Decoded 1 file(s)", everyOutput, StringComparison.Ordinal);
        Assert.Equal((24000, 1, 568 * 64 * 2), Facts(Path.Combine(output, "speech.wav")));
        Assert.Equal((48000, 2, 284 * 64 * 4), Facts(Path.Combine(output, "mx_main_menu.wav")));
    }

    private static Task<(int ExitCode, string Output)> InvokeAsync(string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), arguments,
            TestContext.Current.CancellationToken);

    /// <summary>A canonical WAV's rate, channels and data length.</summary>
    private static (int Rate, int Channels, int Length) Facts(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("data"u8.ToArray(), bytes[36..40]);
        return (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40)));
    }

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }
}
