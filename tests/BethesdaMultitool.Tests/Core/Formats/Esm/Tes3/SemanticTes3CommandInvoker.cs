using System.CommandLine;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     Runs real command code against a recording console. The process-wide <see cref="AnsiConsole.Console" /> is
///     swapped for the run and restored afterwards, so every caller belongs to the global console collection.
/// </summary>
internal static class SemanticTes3CommandInvoker
{
    /// <summary>Wide enough that no status line or table wraps, so ordinal substring checks see whole lines.</summary>
    private const int ConsoleWidth = 1000;

    /// <summary>Parses the command under a test root and invokes it with exceptions propagated to the caller.</summary>
    internal static Task<(int ExitCode, string Output)> InvokeAsync(
        Command command, string[] arguments, CancellationToken cancellationToken)
    {
        var root = new RootCommand("Semantic dispatch test root");
        root.Subcommands.Add(command);
        var parsed = root.Parse([command.Name, .. arguments]);
        Assert.Empty(parsed.Errors);
        return RecordAsync(() => parsed.InvokeAsync(new InvocationConfiguration
        {
            Output = TextWriter.Null,
            Error = TextWriter.Null,
            EnableDefaultExceptionHandler = false
        }, cancellationToken));
    }

    /// <summary>Records what <paramref name="run" /> writes to the console and returns it with the exit code.</summary>
    internal static async Task<(int ExitCode, string Output)> RecordAsync(Func<Task<int>> run)
    {
        using var text = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(text),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        console.Profile.Width = ConsoleWidth;
        var previous = AnsiConsole.Console;
        AnsiConsole.Console = console;
        try
        {
            var exitCode = await run();
            return (exitCode, text.ToString());
        }
        finally
        {
            AnsiConsole.Console = previous;
        }
    }
}
