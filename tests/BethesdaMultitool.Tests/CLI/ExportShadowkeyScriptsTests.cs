using System.IO.Compression;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ExportShadowkeyScriptsTests : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateTempSubdirectory("shadowkey-script-export-");
    private static readonly byte[] Authored = [0x2f, 0x2f, 0x81, 0x0d, 0x0a, 0x0d, 0x0a, 0xff];

    public void Dispose() => _work.Delete(true);

    [Theory]
    [InlineData("directory")]
    [InlineData("zip")]
    [InlineData("marker")]
    public async Task ExportsSelectedOriginalBytesAndRelativeSpelling(string route)
    {
        var root = Install();
        var input = root;
        if (route == "zip")
        {
            input = Path.Combine(_work.FullName, "game.zip");
            await ZipFile.CreateFromDirectoryAsync(root, input, TestContext.Current.CancellationToken);
        }
        else if (route == "marker")
        {
            input = Path.Combine(root, "6R51.APP");
        }

        var dest = Path.Combine(_work.FullName, "export");
        var (code, _) = await Run(input, dest, "--id", "MONSTERS_GOBLIN_S");
        Assert.Equal(0, code);
        var file = Assert.Single(Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories));
        Assert.Equal(Path.Combine("Monsters", "Goblin.s"), Path.GetRelativePath(dest, file));
        Assert.Equal(Authored, await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ChecksConflictsBeforeWritingAndHonorsOverwriteAndExtension()
    {
        var root = Install();
        var dest = Path.Combine(_work.FullName, "export");
        var nested = Directory.CreateDirectory(Path.Combine(dest, "Monsters"));
        var collision = Path.Combine(nested.FullName, "Goblin.txt");
        await File.WriteAllTextAsync(collision, "keep me", TestContext.Current.CancellationToken);
        var first = await Run(root, dest, "--ext", "txt");
        Assert.Equal(1, first.ExitCode);
        Assert.Equal("keep me", await File.ReadAllTextAsync(collision, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(dest, "Azra.txt")));
        var retry = await Run(root, dest, "--ext", ".txt", "--overwrite");
        Assert.Equal(0, retry.ExitCode);
        Assert.Equal(Authored, await File.ReadAllBytesAsync(collision, TestContext.Current.CancellationToken));
        var exported = await File.ReadAllBytesAsync(Path.Combine(dest, "Azra.txt"), TestContext.Current.CancellationToken);
        Assert.Equal<byte>([13, 10], exported);
    }

    [Fact]
    public async Task RejectsMissingSelectionAndKeepsTheInstallOutOfTheExport()
    {
        var root = Install();
        var dest = Path.Combine(_work.FullName, "export");
        Assert.Equal(1, (await Run(root, dest, "--id", "absent")).ExitCode);
        Assert.False(Directory.Exists(dest));
        Assert.Equal(1, (await Run(root, Path.Combine(root, "output"), "--overwrite")).ExitCode);
        Assert.Equal(Authored, await File.ReadAllBytesAsync(Path.Combine(root, "Monsters", "Goblin.s"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task KeepsTheInstallIntactWhenAnAncestorIsTheOutputRoot()
    {
        var root = Install();
        var nested = Directory.CreateDirectory(Path.Combine(root, "input"));
        await File.WriteAllBytesAsync(Path.Combine(nested.FullName, "Azra.s"), Authored, TestContext.Current.CancellationToken);
        Assert.Equal(1, (await Run(root, _work.FullName, "--overwrite")).ExitCode);
        Assert.False(File.Exists(Path.Combine(_work.FullName, "Azra.s")));
        var kept = await File.ReadAllBytesAsync(Path.Combine(root, "Azra.s"), TestContext.Current.CancellationToken);
        Assert.Equal<byte>([13, 10], kept);
        Assert.Equal(Authored, await File.ReadAllBytesAsync(Path.Combine(nested.FullName, "Azra.s"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SelectsByRecordFormIdAndFilterWithDecompilationDisabled()
    {
        var root = Install();
        var dest = Path.Combine(_work.FullName, "export");
        var id = ShadowkeyScriptRecords.FormIdOf(@"monsters\goblin.s");
        var run = await Run(root, dest, "--id", $"0x{id:X8}", "-f", "Goblin", "--decompiled", "none");
        Assert.Equal(0, run.ExitCode);
        var file = Assert.Single(Directory.EnumerateFiles(dest, "*", SearchOption.AllDirectories));
        Assert.Equal(Path.Combine("Monsters", "Goblin.s"), Path.GetRelativePath(dest, file));
        Assert.Equal(Authored, await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("--build-label", "prototype")]
    [InlineData("--decompiled", "all")]
    public async Task RefusesPluginOnlyOptions(string option, string value)
    {
        var dest = Path.Combine(_work.FullName, "export");
        Assert.Equal(1, (await Run(Install(), dest, option, value)).ExitCode);
        Assert.False(Directory.Exists(dest));
    }

    [Fact]
    public async Task CancellationReturnsTheCommandExitCodeBeforeExport()
    {
        var dest = Path.Combine(_work.FullName, "export");
        var request = new ExportScriptsCommand.Request { InputPath = Install(), OutputDirectory = dest };
        var code = await ExportScriptsCommand.RunAsync(request, AnsiConsole.Console, AnsiConsole.Console,
            TextWriter.Null, new CancellationToken(canceled: true));
        Assert.Equal(130, code);
        Assert.False(Directory.Exists(dest));
    }

    private string Install()
    {
        var root = Directory.CreateDirectory(Path.Combine(_work.FullName, "input")).FullName;
        foreach (var marker in new[] { "6R51.APP", "azra.zon", "StringTable.eng" })
        {
            File.WriteAllText(Path.Combine(root, marker), "marker");
        }

        File.WriteAllBytes(Path.Combine(root, "Azra.s"), [13, 10]);
        Directory.CreateDirectory(Path.Combine(root, "Monsters"));
        File.WriteAllBytes(Path.Combine(root, "Monsters", "Goblin.s"), Authored);
        return root;
    }

    private static Task<(int ExitCode, string Output)> Run(string input, string destination, params string[] options) =>
        SemanticTes3CommandInvoker.InvokeAsync(ExportCommand.Create(), ["scripts", input, "-o", destination, .. options],
            TestContext.Current.CancellationToken);
}
