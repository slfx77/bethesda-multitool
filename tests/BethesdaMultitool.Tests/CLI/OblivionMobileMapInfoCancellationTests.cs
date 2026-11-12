using System.CommandLine.Invocation;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Verifies cancellation reaches the mobile catalog through the registered map-info action.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class OblivionMobileMapInfoCancellationTests
{
    /// <summary>
    ///     Invoke the actual action directly so command-line cancellation middleware cannot make a handler that drops
    ///     its token pass. The uncanceled control reaches the catalog; the canceled call must propagate its exact token.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InfoAction_ForwardsCancellationToMobileCatalog(bool jar)
    {
        using var install = jar ? OblivionMobileWorldTestData.CreateJar() : OblivionMobileWorldTestData.CreateDirectory();
        var map = ClassicCommand.Create().Subcommands.Single(static command => command.Name == "map");
        var info = map.Subcommands.Single(static command => command.Name == "info");
        var parsed = info.Parse([install.Root]);
        Assert.Empty(parsed.Errors);
        var action = Assert.IsAssignableFrom<AsynchronousCommandLineAction>(info.Action);
        var control = await SemanticTes3CommandInvoker.RecordAsync(() =>
            action.InvokeAsync(parsed, TestContext.Current.CancellationToken));
        Assert.Equal(0, control.ExitCode);
        Assert.Contains("Oblivion mobile install", control.Output, StringComparison.Ordinal);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            SemanticTes3CommandInvoker.RecordAsync(() => action.InvokeAsync(parsed, canceled.Token)));

        Assert.Equal(canceled.Token, error.CancellationToken);
    }
}
