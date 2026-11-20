using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue tree</c> and <c>dialogue stats</c> for a Fallout (1997) or Fallout 2 (1998) INSTALL (its root or its
///     loose data folder): the conversations recovered statically from its compiled scripts (DESIGN-F12 P3a), in their
///     own words ("Script", "Start", "Node", "Choice", "Option"; never "Quest"). The route is taken only for a
///     DIRECTORY the classic locator identifies as one of the two games (<see cref="TryLocate" />); every other input
///     keeps its existing route. <c>-q</c> names one script by its file name (KILLIAN) and adds each row's whole
///     condition chain; <c>-l</c> limits the scripts written; <c>-o</c> writes a new file. The carrier index is built
///     here, on first use, never when an install loads.
/// </summary>
internal static class FalloutDialogueRoute
{
    /// <summary>
    ///     Whether an input is a Fallout or Fallout 2 install directory (its root or its loose data folder).
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="root">The install root.</param>
    /// <returns>True for a Fallout install directory; false for a file and for any other directory.</returns>
    internal static bool TryLocate(string input, out BethesdaGame game, [NotNullWhen(true)] out string? root)
    {
        game = default;
        root = null;
        return !string.IsNullOrWhiteSpace(input) && Directory.Exists(input)
                                                 && FalloutScriptInstall.TryLocate(input, out game, out root);
    }

    /// <summary>
    ///     Whether <c>dialogue tree</c> takes this route: a Fallout install directory and no explicit load order
    ///     (<c>--allow-missing-masters</c> is not consulted: without a load order the plugin route threw on it).
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="loadOrder">The command's --load-order, or null.</param>
    /// <returns>True when the route is taken.</returns>
    internal static bool TakesTree(string input, string[]? loadOrder)
    {
        return loadOrder is not { Length: > 0 } && TryLocate(input, out _, out _);
    }

    /// <summary>
    ///     Writes the text tree of a Fallout install; false (nothing written) when the input is not one, so the caller
    ///     takes its existing route.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="limit">The most scripts written.</param>
    /// <param name="script">One script's file name, or null for every script with a conversation.</param>
    /// <param name="output">A new file to write, or null for the console.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Fallout install.</returns>
    internal static async Task<bool> TryRunTreeAsync(
        string input, int? limit, string? script, string? output, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var game, out var root))
        {
            return false;
        }

        var strings = CliText.Catalog;
        if (!string.IsNullOrEmpty(output) && File.Exists(output))
        {
            await Console.Error.WriteLineAsync(strings.Format("Cli_FalloutDialogue_OutputExists", output));
            return true;
        }

        await Console.Error.WriteLineAsync(strings.Format("Cli_FalloutDialogue_Reading",
            FalloutDialogueText.GameName(game, strings), root));
        var carriers = FalloutCarrierIndex.Build(game, root, cancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        var lines = Tree(install, carriers, limit, script, strings, cancellationToken, out var error);
        if (error is not null)
        {
            await Console.Error.WriteLineAsync(error);
            return true;
        }

        var text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        if (string.IsNullOrEmpty(output))
        {
            await Console.Out.WriteAsync(text);
            return true;
        }

        await using (var file = new FileStream(output, FileMode.CreateNew))
        {
            await using var writer = new StreamWriter(file);
            await writer.WriteAsync(text.AsMemory(), cancellationToken);
        }

        await Console.Error.WriteLineAsync(strings.Format("Cli_FalloutDialogue_Written", output));
        return true;
    }

    /// <summary>
    ///     Writes the statistics of a Fallout install; false (nothing written) when the input is not one.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Fallout install.</returns>
    internal static async Task<bool> TryRunStatsAsync(string input, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var game, out var root))
        {
            return false;
        }

        var strings = CliText.Catalog;
        using var install = FalloutScriptInstall.Open(game, root);
        var statistics = Statistics(install, strings, cancellationToken);
        foreach (var line in FalloutDialogueText.WriteStatistics(statistics, game, root, strings))
        {
            await Console.Out.WriteLineAsync(line);
        }

        return true;
    }

    /// <summary>
    ///     For the other dialogue commands: says that a Fallout install is read by <c>dialogue tree</c> and
    ///     <c>dialogue stats</c> only, when the input is one.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <returns>True when the input was a Fallout install (the sentence was written).</returns>
    internal static bool RefuseInstall(string input)
    {
        if (!TryLocate(input, out var game, out _))
        {
            return false;
        }

        Console.Error.WriteLine(CliText.Format("Cli_FalloutDialogue_OtherCommand", input,
            FalloutDialogueText.GameName(game, CliText.Catalog)));
        return true;
    }

    /// <summary>
    ///     The text tree of an install's scripts with a conversation: listed scripts first, then, under one heading,
    ///     the ones SCRIPTS.LST does not name. With <paramref name="script" /> that one script, conversation or not.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="carriers">The carrier index, or null when not built (no carriers, map variables by number).</param>
    /// <param name="limit">The most scripts written.</param>
    /// <param name="script">One script's file name (ignoring case), or null.</param>
    /// <param name="strings">The catalog.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <param name="error">Why nothing was written (no such script), or null.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Tree(
        FalloutScriptInstall install, FalloutCarrierIndex? carriers, int? limit, string? script,
        IStringCatalog strings, CancellationToken cancellationToken, out string? error)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(strings);
        error = null;
        var context = ContextOf(install, carriers, strings);
        var scripts = install.ListScripts(cancellationToken);
        if (!string.IsNullOrEmpty(script))
        {
            scripts = [.. scripts.Where(s => string.Equals(s.Stem, script, StringComparison.OrdinalIgnoreCase))];
            if (scripts.Count == 0)
            {
                error = strings.Format("Cli_FalloutDialogue_NoScript", script);
                return [];
            }
        }

        var full = !string.IsNullOrEmpty(script);
        var listed = new List<string>();
        var unlisted = new List<string>();
        var written = 0;
        foreach (var source in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (limit is { } most && written >= most)
            {
                break;
            }

            if (!install.TryReadScript(source, out var file, out var why))
            {
                if (full)
                {
                    listed.Add(strings.Format("Cli_FalloutDialogue_NotRead", source.Stem, why));
                }

                continue;
            }

            var conversation = FalloutConversationReader.Read(file, source.Stem, context);
            if (!conversation.HasConversation && !full)
            {
                continue;
            }

            var lines = conversation.Listed ? listed : unlisted;
            var lineNumbers = conversation.ListNumbers.Select(number => number - 1).ToList();
            var carried = carriers?.CarriersOf(lineNumbers) ?? Array.Empty<FalloutCarrier>();
            lines.AddRange(FalloutDialogueText.Write(conversation, carried, full, strings));
            written++;
        }

        if (unlisted.Count > 0)
        {
            listed.Add(strings.GetString("Dialogue_Fallout_NotNamed"));
            listed.AddRange(unlisted);
        }

        return listed;
    }

    /// <summary>The statistics of an install's scripts.</summary>
    /// <param name="install">The install.</param>
    /// <param name="strings">The catalog.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The counts.</returns>
    internal static FalloutDialogueStatistics Statistics(
        FalloutScriptInstall install, IStringCatalog strings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var context = ContextOf(install, null, strings);
        var statistics = new FalloutDialogueStatistics();
        foreach (var source in install.ListScripts(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (install.TryReadScript(source, out var file, out _))
            {
                statistics.Add(FalloutConversationReader.Read(file, source.Stem, context));
            }
            else
            {
                statistics.AddUnread();
            }
        }

        return statistics;
    }

    private static FalloutConversationContext ContextOf(
        FalloutScriptInstall install, FalloutCarrierIndex? carriers, IStringCatalog strings)
    {
        Func<IReadOnlyList<int>, IReadOnlyList<string>>? mapsOf = null;
        if (carriers is not null)
        {
            mapsOf = carriers.MapsOf;
        }

        return new FalloutConversationContext
        {
            List = install.List,
            Messages = install.MessagesFor,
            Names = FalloutScriptNames.Read(install.Read),
            MapsOf = mapsOf,
            Strings = strings
        };
    }
}
