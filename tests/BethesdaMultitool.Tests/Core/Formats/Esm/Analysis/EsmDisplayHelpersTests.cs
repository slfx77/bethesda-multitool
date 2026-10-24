using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Helpers;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Analysis;

[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class EsmDisplayHelpersTests
{
    [Theory]
    [InlineData("[red]X[/]", "5B 72 65 64 5D 58 5B 2F 5D")]
    [InlineData("[not-a-style]", "5B 6E 6F 74 2D 61 2D 73 74 79 6C 65 5D")]
    [InlineData("]open[", "5D 6F 70 65 6E 5B")]
    public void RenderHexDumpPanel_PreservesLiteralMarkupLikeBytes(string ascii, string expectedHex)
    {
        using var writer = new StringWriter();
        var recording = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        recording.Profile.Width = 120;

        var previous = AnsiConsole.Console;
        AnsiConsole.Console = recording;
        try
        {
            EsmDisplayHelpers.RenderHexDumpPanel(Encoding.ASCII.GetBytes(ascii));
        }
        finally
        {
            AnsiConsole.Console = previous;
        }

        var output = writer.ToString();
        Assert.Contains("Hex Dump", output, StringComparison.Ordinal);
        Assert.Contains("0x00000000: " + expectedHex, output, StringComparison.Ordinal);
        Assert.Contains(ascii, output, StringComparison.Ordinal);
    }
}
