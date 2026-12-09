using System.IO.Compression;
using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicTextShadowkeyTests : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateTempSubdirectory("bmt-shadowkey-text-");

    public void Dispose() => _work.Delete(true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectoryAndPackHonorOneLimitAcrossLanguages(bool pack)
    {
        var root = _work.CreateSubdirectory("install").FullName;
        File.WriteAllBytes(Path.Combine(root, "6r51.app"), [0]);
        File.WriteAllBytes(Path.Combine(root, "azra.zon"), [0]);
        await File.WriteAllBytesAsync(Path.Combine(root, "StringTable.ENG"), Table("first", "same", "same"), TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(root, "stringTable.FRE"), Table("premier", "deux"), TestContext.Current.CancellationToken);
        var input = root;
        if (pack)
        {
            input = Path.Combine(_work.FullName, "install.zip");
            await ZipFile.CreateFromDirectoryAsync(root, input, TestContext.Current.CancellationToken);
        }

        var (exit, output) = await Run(input, "--source", "text", "--limit", "4");
        Assert.Equal(0, exit);
        Assert.Contains("stringtable.eng String0000  first", output);
        Assert.Contains("stringtable.eng String0001  same", output);
        Assert.Contains("stringtable.eng String0002  same", output);
        Assert.Contains("stringtable.fre String0000  premier", output);
        Assert.DoesNotContain("deux", output);
        Assert.Contains("4 entries shown.", output);
        var other = await Run(input, "--source", "books");
        Assert.Equal(0, other.ExitCode);
        Assert.Contains("0 entries shown.", other.Output);
    }

    [Fact]
    public async Task SingleLanguageKeepsEmptyIdsMarkupUnicodeAndLineBreaks()
    {
        var path = Path.Combine(_work.FullName, "STRINGTABLE.ITA");
        await File.WriteAllBytesAsync(path, Table("", "[città]\r\nX\\Y", "tail"), TestContext.Current.CancellationToken);
        var selected = await Run(path, "--filter", "CITTÀ");
        Assert.Equal(0, selected.ExitCode);
        Assert.Contains(@"STRINGTABLE.ITA String0001  [città]\r\nX\\Y", selected.Output);
        Assert.Contains("1 entry shown.", selected.Output);
        var empty = await Run(path, "-f", "string0000");
        Assert.Contains("STRINGTABLE.ITA String0000", empty.Output);
        Assert.DoesNotContain("String0001", empty.Output);
        var byName = await Run(path, "-f", ".ita", "-l", "2");
        Assert.Contains("2 entries shown.", byName.Output);
    }

    [Theory]
    [InlineData("stringtable.eng", true)]
    [InlineData("stringtable.ger", true)]
    [InlineData("credits.eng", false)]
    [InlineData("stringtable.dat", false)]
    public async Task OnlyKnownTableNamesReachTheParser(string name, bool accepted)
    {
        var path = Path.Combine(_work.FullName, name);
        File.WriteAllBytes(path, [1, 0, 0]);
        var (exit, output) = await Run(path);
        Assert.Equal(1, exit);
        Assert.Contains(accepted ? "too short for the 4-byte entry count" : "'classic text' does not read", output);
        Assert.DoesNotContain("entries shown.", output);
    }

    [Fact]
    public async Task OversizedTableReportsItsReadLimit()
    {
        var path = Path.Combine(_work.FullName, "stringtable.euk");
        using (var stream = File.Create(path))
        {
            stream.SetLength(16 * 1024 * 1024 + 1);
        }

        var (exit, output) = await Run(path);
        Assert.Equal(1, exit);
        Assert.Contains("16777216-byte string-table limit", output);
    }

    private static byte[] Table(params string[] values)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(values.Length);
        foreach (var value in values)
        {
            writer.Write(value.Length + 1);
            writer.Write(Encoding.Unicode.GetBytes(value + "\0"));
        }

        return stream.ToArray();
    }

    private static Task<(int ExitCode, string Output)> Run(params string[] args) =>
        SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["text", .. args], TestContext.Current.CancellationToken);
}
