using BethesdaMultitool.CLI.Show;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Show;

/// <summary>
///     A long panel, framed by <see cref="ShowPanel" /> rather than by Spectre, prints exactly what Spectre's panel
///     prints: borders, header, wrapping, padding, wide characters, empty lines and colors.
/// </summary>
public sealed class ShowPanelTests
{
    private const string Header = "[bold]SFTR[/] SurfaceTree — Some Name";

    [Theory]
    [InlineData(300, 80, true, false)]
    [InlineData(300, 41, true, false)]
    [InlineData(300, 200, false, false)] // ASCII borders
    [InlineData(300, 120, true, true)] // colors
    [InlineData(300, 20, true, true)] // narrower than the header
    [InlineData(2000, 120, true, false)]
    public void ALongPanelPrintsWhatSpectresPanelPrints(int count, int width, bool unicode, bool ansi)
    {
        var lines = Lines(count);

        var spectre = Print(console => console.Write(new Panel(string.Join("\n", lines))
        {
            Header = new PanelHeader(Header)
        }), width, unicode, ansi);
        var framed = Print(console => ShowPanel.Write(console, lines, Header), width, unicode, ansi);

        Assert.Equal(spectre, framed);
    }

    private static string Print(Action<IAnsiConsole> write, int width, bool unicode, bool ansi)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = ansi ? AnsiSupport.Yes : AnsiSupport.No,
            ColorSystem = ansi ? ColorSystemSupport.TrueColor : ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer)
        });
        console.Profile.Width = width;
        console.Profile.Capabilities.Unicode = unicode;
        write(console);
        return writer.ToString();
    }

    /// <summary>Rows of every kind a record prints: fields, empty lines, long text that wraps, two lines in one item.</summary>
    private static List<string> Lines(int count)
    {
        string[] words = ["Riverwood", "Café", "東京タワー", "😀 smile", "[[brackets]]", "x"];
        var random = new Random(7);
        var lines = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            lines.Add(random.Next(10) switch
            {
                0 => "",
                1 => $"[grey]{string.Join(' ', Enumerable.Range(0, random.Next(5, 60)).Select(_ => words[random.Next(words.Length)]))}[/]",
                2 => "first line\n  [cyan]second line[/] of one item",
                3 => $"[bold red on blue]{words[random.Next(words.Length)]}[/] and more",
                4 => "   ",
                5 => new string('-', random.Next(1, 260)),
                _ => $"    [cyan]Surface Pattern:[/] [grey](ENAM)[/] SurfacePattern{i % 500} (0x{0x10000 + i % 500:X8})"
            });
        }

        return lines;
    }
}
