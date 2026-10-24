// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>Actual CLI device selection, captured install and unchanged-original publication through all HMI routes.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioHmiFmCommandTests
{
    [Theory]
    [InlineData("loose", "fm")]
    [InlineData("entry", "auto")]
    [InlineData("all", "auto")]
    public async Task FmRoutesUseTheirOwnCapturedInstallAndNeverLoadTheGmBank(string route, string mode)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var original = route == "loose" ? HmiFmRenderingTests.SongBytes()
            : DaggerfallBlockFixture.Archive(("FMOVER_S.HMI", HmiFmRenderingTests.SongBytes(fmOnly: route == "all")));
        var input = Path.Combine(directory.Path, route == "loose" ? "FMOVER_S.HMI" : "MIDI.BSA");
        var output = Path.Combine(directory.Path, "output");
        await File.WriteAllBytesAsync(input, original, TestContext.Current.CancellationToken);
        var captured = new List<string>();
        var command = AudioCommand.Create(static () => throw new InvalidOperationException("FM must not load GM"),
            (path, token) => { token.ThrowIfCancellationRequested(); captured.Add(path); return HmiFmRenderingTests.Install(); });
        var arguments = new List<string> { "decode", input, "-o", output, "--render", mode, "--master-volume", "0" };
        if (route == "entry") arguments.AddRange(["-e", "FMOVER_S.HMI"]);
        if (route == "all") arguments.Add("--all");
        var result = await InvokeAsync(command, arguments.ToArray());
        Assert.Equal(0, result.ExitCode);
        Assert.Equal([input], captured);
        Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal(["FMOVER_S.fm.wav", "FMOVER_S.mid", "FMOVER_S.render.json"],
            Directory.GetFiles(output).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        var wave = await File.ReadAllBytesAsync(Path.Combine(output, "FMOVER_S.fm.wav"), TestContext.Current.CancellationToken);
        Assert.Equal(44100, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)));
        using var receipt = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(output, "FMOVER_S.render.json"),
            TestContext.Current.CancellationToken));
        Assert.Equal("A002", receipt.RootElement.GetProperty("song").GetProperty("deviceType").GetString());
        Assert.Equal(route == "loose" ? "FMOVER_S.HMI" : "MIDI.BSA",
            receipt.RootElement.GetProperty("input").GetProperty("source").GetString());
        Assert.Contains("chip level 1.0", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NativeFloatAtLoadedSaveVolumeWritesNoMidiAndStatesItsActualRate()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "FMOVER_S.HMI");
        var output = Path.Combine(directory.Path, "output");
        await File.WriteAllBytesAsync(input, HmiFmRenderingTests.SongBytes(), TestContext.Current.CancellationToken);
        var command = AudioCommand.Create(static () => throw new InvalidOperationException("FM must not load GM"),
            static (_, _) => HmiFmRenderingTests.Install());
        var result = await InvokeAsync(command, ["decode", input, "-o", output, "--render", "fm", "--rate", "native",
            "--float", "--master-volume", "128"]);
        Assert.Equal(0, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(output, "FMOVER_S.mid")));
        var wave = await File.ReadAllBytesAsync(Path.Combine(output, "FMOVER_S.fm.wav"), TestContext.Current.CancellationToken);
        Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(20)));
        Assert.Equal(49716, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)));
        Assert.Contains("no .mid at master volume 128", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AutoGeneralMidiDoesNotLoadFmData()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "OVERSNOW.HMI");
        var output = Path.Combine(directory.Path, "output");
        await File.WriteAllBytesAsync(input, HmiFmRenderingTests.SongBytes(), TestContext.Current.CancellationToken);
        var command = AudioCommand.Create(static () => SoundFontTestBank.Bank(),
            static (_, _) => throw new InvalidOperationException("GM must not load FM"));
        var result = await InvokeAsync(command, ["decode", input, "-o", output, "--render", "auto", "--master-volume", "0"]);
        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(output, "OVERSNOW.gm.wav")));
        Assert.False(File.Exists(Path.Combine(output, "OVERSNOW.fm.wav")));
    }

    [Theory]
    [InlineData("native", "gm", "--rate native applies to FM renders only")]
    [InlineData("48000", "fm", "--rate takes 44100")]
    public async Task UnsupportedRatesRefuseBeforeADeviceOrOutputIsOpened(string rate, string mode, string reason)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var output = Path.Combine(directory.Path, "output");
        var command = AudioCommand.Create(static () => throw new InvalidOperationException("unexpected GM"),
            static (_, _) => throw new InvalidOperationException("unexpected FM"));
        var result = await InvokeAsync(command, ["decode", Path.Combine(directory.Path, "FMOVER_S.HMI"),
            "-o", output, "--render", mode, "--rate", rate]);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains(reason, result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task MissingOriginalInstallRefusesWithoutWritingMidiOrFallingBackToGm()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "FMOVER_S.HMI");
        var output = Path.Combine(directory.Path, "output");
        var bytes = HmiFmRenderingTests.SongBytes();
        await File.WriteAllBytesAsync(input, bytes, TestContext.Current.CancellationToken);
        var command = AudioCommand.Create(static () => throw new InvalidOperationException("FM must not fall back to GM"));
        var result = await InvokeAsync(command, ["decode", input, "-o", output, "--render", "fm"]);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("HMIMDRV.386", result.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(output));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
    }

    private static Task<(int ExitCode, string Output)> InvokeAsync(Command command, string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(command, arguments, TestContext.Current.CancellationToken);
}
