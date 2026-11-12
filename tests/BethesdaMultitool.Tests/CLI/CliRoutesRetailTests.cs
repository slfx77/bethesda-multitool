using BethesdaMultitool.CLI.Commands.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the <c>classic text</c> routes and the archive member lookup on the
///     corpus files the 2026-11-11 survey measured them on, through the shipped exe. Before: <c>classic text</c> on each
///     Travels JAR printed the compressed bytes under the heading TEMPLATE.DAT and exited 0 (Stormhold 167 lines,
///     Dawnstar <c>24 value(s)</c>, Oblivion mobile <c>149 value(s)</c>, the two Chinese Oblivion JARs 43,618 and
///     104,054 bytes of output), a loose Travels table printed <c>0 entries shown.</c> with exit 0, and
///     <c>archive inspect</c> answered <c>itemsin.dat</c> in Dawnstar's datfiles.lmp with <c>droppeditemsin.dat</c>.
///     The directory routes are the control: each supported install directory still reads, and CITYTXT keeps its output.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class CliRoutesRetailTests
{
    private const string StormholdBuild = "The Elder Scrolls Travels - Stormhold (J2ME - Final)";
    private const string DawnstarBuild = "The Elder Scrolls Travels - Dawnstar (J2ME - Final)";
    private const string OblivionMobileBuild = "The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)";
    private const string ArenaCdBuild = "The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    /// <summary>
    ///     Each Travels JAR is refused exactly as its unpacked build directory is ("does not read {game} yet", exit 1);
    ///     Stormhold's second v1.0.10 JAR too. Near miss: a JAR read as a TEMPLATE.DAT (exit 0, <c>value(s)</c>).
    /// </summary>
    [Theory]
    [InlineData("Stormhold")]
    [InlineData("Dawnstar")]
    [InlineData("OblivionMobile")]
    public async Task ClassicText_RefusesEachTravelsJarAsItsUnpackedBuild(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var (jars, directory) = game switch
        {
            "Stormhold" => (
                new[] { RealAssetPaths.Travels.StormholdJar(), RealAssetPaths.Travels.StormholdAlternateJar() },
                RealAssetPaths.SampleDirectory(Path.Combine("Builds", StormholdBuild))),
            "Dawnstar" => (new[] { RealAssetPaths.Travels.DawnstarJar() },
                RealAssetPaths.SampleDirectory(Path.Combine("Builds", DawnstarBuild))),
            _ => (new[] { RealAssetPaths.Travels.OblivionMobileJar() },
                RealAssetPaths.SampleDirectory(Path.Combine("Builds", OblivionMobileBuild, "Unpacked")))
        };
        Assert.SkipWhen(directory is null || jars.Any(static jar => jar is null),
            RealAssetPaths.SkipMessage(game + " JAR and unpacked build"));

        var directoryRun = await RunAsync("classic", "text", directory!);
        Assert.True(directoryRun.ExitCode == 1, directoryRun.Describe());
        var expected = ErrorText(directoryRun);
        Assert.Contains($"'classic text' does not read {game} yet", expected, StringComparison.Ordinal);
        foreach (var jar in jars)
        {
            var jarRun = await RunAsync("classic", "text", jar!);
            Assert.True(jarRun.ExitCode == 1, jarRun.Describe());
            Assert.Equal(expected, ErrorText(jarRun));
            Assert.DoesNotContain("value(s)", jarRun.StandardOutput, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     A loose Travels table is refused by name. Near miss: <c>0 entries shown.</c> with exit 0, as measured before.
    /// </summary>
    [Theory]
    [InlineData("Dawnstar", "npcstrings.dat")]
    [InlineData("OblivionMobile", "lang_0.txt")]
    public async Task ClassicText_RefusesALooseTableByName(string game, string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = game == "Dawnstar"
            ? RealAssetPaths.SampleFile(Path.Combine("Builds", DawnstarBuild, fileName))
            : RealAssetPaths.SampleFile(Path.Combine("Builds", OblivionMobileBuild, "Unpacked", fileName));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(game + " " + fileName));

        var result = await RunAsync("classic", "text", path);

        Assert.True(result.ExitCode == 1, result.Describe());
        Assert.Contains("'classic text' does not read '" + fileName + "'", ErrorText(result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The two Chinese Oblivion mobile JARs exit 1 with a refusal instead of printing their bytes. Only the common start
    ///     of the two refusals is asserted: today the locator does not detect them (no <c>lang_0.txt</c>), so they are
    ///     refused by name; once they are detected they get "does not read OblivionMobile yet". Near miss: exit 0 with
    ///     <c>value(s)</c> lines.
    /// </summary>
    [Theory]
    [InlineData("The Elder Scrolls Travels - Oblivion (China) (2007-9-10, J2ME - Final)", "OblivionJ2ME.jar")]
    [InlineData("The Elder Scrolls Travels - Oblivion (China) (2007-9-20, J2ME - Final)",
        "CC0675D2BC1AC110F033C62DFBB49023.jar")]
    public async Task ClassicText_ExitsOneOnTheChineseOblivionJars(string build, string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.SampleFile(Path.Combine("Media", build, fileName));
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(fileName));

        var result = await RunAsync("classic", "text", jar);

        Assert.True(result.ExitCode == 1, result.Describe());
        Assert.Contains("'classic text' does not read", ErrorText(result), StringComparison.Ordinal);
        Assert.DoesNotContain("value(s)", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The control for the directory branch: each supported install directory is read, the first pass stopping at
    ///     <c>-l 5</c>. Near miss: the file-only refusal firing for a directory.
    /// </summary>
    [Theory]
    [InlineData("Arena")]
    [InlineData("Daggerfall")]
    [InlineData("Redguard")]
    public async Task ClassicText_ReadsEachSupportedInstallDirectory(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = game switch
        {
            "Arena" => RealAssetPaths.Classics.Arena(),
            "Daggerfall" => RealAssetPaths.Classics.Daggerfall(),
            _ => RealAssetPaths.Classics.Redguard()
        };
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(game + " install"));

        var result = await RunAsync("classic", "text", root, "-l", "5");

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.StartsWith(game, text, StringComparison.Ordinal);
        Assert.Contains("5 entries shown.", text, StringComparison.Ordinal);
        // Game text may itself say "Error:" (Daggerfall entry #1008); the exit code and footer establish success.
    }

    /// <summary>
    ///     CITYTXT, the Arena CD's second string table in TEMPLATE.DAT's grammar, keeps its output by its name rule: 64
    ///     entries, <c>#0600</c> to <c>#0663</c>, under the printer's heading. Near miss: the rule dropped (refused,
    ///     exit 1).
    /// </summary>
    [Fact]
    public async Task ClassicText_ReadsCityTxtByName()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("Builds", ArenaCdBuild, "CITYTXT"));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Arena CD CITYTXT"));

        var result = await RunAsync("classic", "text", path);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.Contains("TEMPLATE.DAT", text, StringComparison.Ordinal);
        Assert.Contains("#0600 1 value(s)", text, StringComparison.Ordinal);
        Assert.Contains("North Point hail thee", text, StringComparison.Ordinal);
        Assert.Contains("#0663 1 value(s)", text, StringComparison.Ordinal);
        Assert.Contains("64 entries shown.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every member of Dawnstar's two lumps is addressed by its own name; <c>itemsin.dat</c> is member 4 at 5724,
    ///     2,417 bytes. Control: the first member containing <c>itemsin.dat</c> is <c>droppeditemsin.dat</c> at 1433, the
    ///     one the old rule answered.
    /// </summary>
    [Fact]
    public void DawnstarLumps_EveryMemberIsAddressedByItsOwnName()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var datfiles = RealAssetPaths.SampleFile(Path.Combine("Builds", DawnstarBuild, "datfiles.lmp"));
        var imgfiles = RealAssetPaths.SampleFile(Path.Combine("Builds", DawnstarBuild, "imgfiles.lmp"));
        Assert.SkipWhen(datfiles is null || imgfiles is null, RealAssetPaths.SkipMessage("Dawnstar lumps"));

        using var dat = ArchiveReader.Open(datfiles!);
        using var img = ArchiveReader.Open(imgfiles!);
        var datEntries = dat.ListFiles();
        var imgEntries = img.ListFiles();
        Assert.Equal(8, datEntries.Count);
        Assert.Equal(43, imgEntries.Count);
        foreach (var entries in new[] { datEntries, imgEntries })
        {
            foreach (var entry in entries)
            {
                Assert.Same(entry, BsaFindCommand.FindMember(entries, entry.FullPath));
            }
        }

        var items = BsaFindCommand.FindMember(datEntries, "itemsin.dat");
        Assert.NotNull(items);
        Assert.Equal(5724L, items.Offset);
        Assert.Equal(2417L, items.Size);
        var firstContaining =
            datEntries.First(static entry => entry.FullPath.Contains("itemsin.dat", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1433L, firstContaining.Offset);
    }

    /// <summary>
    ///     <c>archive inspect</c> answers <c>itemsin.dat</c> itself through the shipped exe. Near miss: the old rule's
    ///     <c>droppeditemsin.dat</c> at 0x00000599.
    /// </summary>
    [Fact]
    public async Task ArchiveInspect_AnswersItemsin_ThroughTheShippedExe()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var datfiles = RealAssetPaths.SampleFile(Path.Combine("Builds", DawnstarBuild, "datfiles.lmp"));
        Assert.SkipWhen(datfiles is null, RealAssetPaths.SkipMessage("Dawnstar datfiles.lmp"));

        var result = await RunAsync("archive", "inspect", datfiles, "itemsin.dat");

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.Contains("0x0000165C (5724)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0x00000599 (1433)", text, StringComparison.Ordinal);
    }

    private static Task<CliExeRunner.Result> RunAsync(params string[] arguments)
    {
        return CliExeRunner.RunAsync(arguments, TestContext.Current.CancellationToken);
    }

    /// <summary>The exe's standard output from its <c>Error:</c> label on, flattened.</summary>
    private static string ErrorText(CliExeRunner.Result result)
    {
        var text = Flat(result.StandardOutput);
        var at = text.IndexOf("Error:", StringComparison.Ordinal);
        Assert.True(at >= 0, result.Describe());
        return text[at..];
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
