using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The refusal guards of the classic commands (<c>classic map export</c> and its siblings, <see cref="ClassicCommand" />)
///     and of <c>classic screen export</c> (<see cref="TravelsScreenCommand" />): a file error, unreadable or unsupported
///     data, and an access refusal (<see cref="UnauthorizedAccessException" />, which is not an <see cref="IOException" />)
///     each print one <c>Error:</c> line and give exit code 1; any other exception is not a refusal and escapes.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicCommandGuardTests
{
    /// <summary>
    ///     An access refusal prints its message after <c>Error:</c> and gives 1 in both guards; a finished action gives 0.
    ///     Controls that must fail: the access refusal left out of either guard (it would escape as an unhandled
    ///     exception); an argument error caught as a refusal (it would hide a defect).
    /// </summary>
    [Fact]
    public async Task BothGuards_TurnAnAccessRefusalIntoAnErrorLineAndExitCode1()
    {
        foreach (var guarded in (Func<Action, Task<int>>[])[ClassicCommand.Guarded, TravelsScreenCommand.Guarded])
        {
            var (exit, output) = await Recorded(() =>
                guarded(static () => throw new UnauthorizedAccessException("Access to the path 'x.png' is denied.")));
            Assert.Equal(1, exit);
            Assert.Contains("Error: Access to the path 'x.png' is denied.", output, StringComparison.Ordinal);
            Assert.Equal(0, (await Recorded(() => guarded(static () => { }))).Exit);
            await Assert.ThrowsAsync<ArgumentException>(() => guarded(static () => throw new ArgumentException("x")));
        }
    }

    /// <summary>Runs a guard with Spectre's console recorded, and restores it.</summary>
    private static async Task<(int Exit, string Output)> Recorded(Func<Task<int>> run)
    {
        await using var writer = new StringWriter();
        var recording = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        recording.Profile.Width = 200;
        var previous = AnsiConsole.Console;
        AnsiConsole.Console = recording;
        try
        {
            var exit = await run();
            return (exit, writer.ToString());
        }
        finally
        {
            AnsiConsole.Console = previous;
        }
    }
}
