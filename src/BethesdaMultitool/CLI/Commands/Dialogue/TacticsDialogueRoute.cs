using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue tree</c> and <c>dialogue stats</c> for a Fallout Tactics INSTALL (its root, its <c>core</c> folder,
///     or a folder inside it): the missions' speech as BOS.exe plays it (TAC-SPEECH), in the words the Dialogue tab
///     draws (TacticsDialogueView, TacticsDialoguePane). The route is taken only for a DIRECTORY the classic locator
///     places in a Tactics install (<see cref="TryLocate" />); every other input keeps its route. <c>-q</c> names one
///     mission by its file stem (bunker01, ignoring case); <c>-l</c> limits the missions written; <c>-o</c> writes a
///     new file. A line's <c>\n</c> breaks are kept: the text after each goes on its own printed line, two spaces
///     further in.
/// </summary>
internal static class TacticsDialogueRoute
{
    /// <summary>The line ends a line may hold (the dictionary's <c>\n</c> and <c>\r</c> escapes).</summary>
    private static readonly string[] LineBreaks = ["\r\n", "\n", "\r"];

    /// <summary>Whether an input is a directory of a Fallout Tactics install, and the install's root.</summary>
    /// <param name="input">The command's input.</param>
    /// <param name="installRoot">The install's root.</param>
    /// <returns>True for a Tactics install directory; false for a file and any other directory.</returns>
    internal static bool TryLocate(string input, [NotNullWhen(true)] out string? installRoot)
    {
        installRoot = null;
        if (string.IsNullOrWhiteSpace(input) || !Directory.Exists(input))
        {
            return false;
        }

        installRoot = TacticsSpeechInstall.InstallRootOf(input);
        return installRoot is not null;
    }

    /// <summary>Whether <c>dialogue tree</c> takes this route: a Tactics install directory and no load order.</summary>
    /// <param name="input">The command's input.</param>
    /// <param name="loadOrder">The command's --load-order, or null.</param>
    /// <returns>True when the route is taken.</returns>
    internal static bool TakesTree(string input, string[]? loadOrder)
    {
        return loadOrder is not { Length: > 0 } && TryLocate(input, out _);
    }

    /// <summary>
    ///     Writes the text tree of a Tactics install; false (nothing written) when the input is not one, so the caller
    ///     takes its existing route.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="limit">The most missions written.</param>
    /// <param name="mission">One mission's file stem, or null for every mission.</param>
    /// <param name="output">A new file to write, or null for the console.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Tactics install.</returns>
    internal static async Task<bool> TryRunTreeAsync(
        string input, int? limit, string? mission, string? output, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var installRoot))
        {
            return false;
        }

        var strings = CliText.Catalog;
        if (!string.IsNullOrEmpty(output) && File.Exists(output))
        {
            await Console.Error.WriteLineAsync(strings.Format("Cli_TacticsDialogue_OutputExists", output));
            return true;
        }

        await Console.Error.WriteLineAsync(strings.Format("Cli_TacticsDialogue_Reading", installRoot));
        var view = await Task.Run(() => TacticsDialogueView.Read(installRoot, strings, cancellationToken),
            cancellationToken);
        var lines = Tree(view, limit, mission, strings, out var error);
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

        await Console.Error.WriteLineAsync(strings.Format("Cli_TacticsDialogue_Written", output));
        return true;
    }

    /// <summary>
    ///     Writes the statistics of a Tactics install; false (nothing written) when the input is not one.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Tactics install.</returns>
    internal static async Task<bool> TryRunStatsAsync(string input, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var installRoot))
        {
            return false;
        }

        var strings = CliText.Catalog;
        var install = await Task.Run(() => TacticsSpeechInstall.Read(installRoot, cancellationToken),
            cancellationToken);
        foreach (var line in Statistics(install, installRoot, strings))
        {
            await Console.Out.WriteLineAsync(line);
        }

        return true;
    }

    /// <summary>
    ///     The text tree of a view, in its missions' order: each mission's path and speech file; then each topic, a
    ///     node with its mode and speaker, its count line, each row ("3. KEY: line" or its note) with its end line two
    ///     spaces further in; a fixed list's rows the same way. One entry per printed line.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="limit">The most missions written.</param>
    /// <param name="mission">One mission's file stem (ignoring case), or null.</param>
    /// <param name="strings">The catalog.</param>
    /// <param name="error">Why nothing was written (no such mission), or null.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Tree(TacticsDialogueView view, int? limit, string? mission,
        IStringCatalog strings, out string? error)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(strings);
        error = null;
        var missions = view.Missions.ToList();
        if (!string.IsNullOrEmpty(mission))
        {
            missions =
            [
                .. missions.Where(shown =>
                    string.Equals(shown.Speech.Name, mission, StringComparison.OrdinalIgnoreCase))
            ];
            if (missions.Count == 0)
            {
                error = strings.Format("Cli_TacticsDialogue_NoMission", mission);
                return [];
            }
        }

        var lines = new List<string>();
        foreach (var shown in limit is { } most ? missions.Take(Math.Max(0, most)) : missions)
        {
            var speech = shown.Speech;
            Add(lines, "", strings.Format("Cli_TacticsDialogue_Mission", speech.Name, speech.Path,
                speech.SpeechFile.Length > 0 ? speech.SpeechFile : strings.GetString("Dialogue_Tactics_None")));
            foreach (var topic in view.Tree.QuestTrees[shown.QuestFormId].Topics)
            {
                AddTopic(lines, view, topic, strings);
            }
        }

        return lines;
    }

    /// <summary>
    ///     The statistics of an install: missions, nodes by mode, rows, voice files, fixed texts, unreached nodes.
    /// </summary>
    /// <param name="install">The install's speech.</param>
    /// <param name="installRoot">The install read.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Statistics(TacticsSpeechInstall install, string installRoot,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(strings);
        var counts = install.Counts;
        return
        [
            strings.Format("Cli_TacticsDialogue_StatsHeader", installRoot, counts.MissionsMounted, counts.Missions,
                counts.Nodes, counts.Floating, counts.Windowed),
            strings.Format("Cli_TacticsDialogue_StatsRows", counts.Rows, counts.RowsWithLine, counts.RowsWithoutLine,
                counts.WindowedRows, counts.WindowedRowsWithVoice),
            strings.Format("Cli_TacticsDialogue_StatsTexts", counts.Briefings, counts.WorldTexts, counts.Debriefs,
                counts.Unreached)
        ];
    }

    /// <summary>
    ///     A topic: its head (a node's name, mode and speaker; a list's title), its count line, then its rows.
    /// </summary>
    private static void AddTopic(List<string> lines, TacticsDialogueView view, TopicDialogueNode topic,
        IStringCatalog strings)
    {
        if (topic.Topic?.Classic is not TacticsTopicDetail detail || topic.InfoChain.Count == 0)
        {
            return;
        }

        var name = topic.TopicName ?? "";
        if (detail.Kind == TacticsTopicKind.Node && detail.Play is { } play)
        {
            var speaker = topic.InfoChain[0].Info.SpeakerFormId is { } id ? view.Names.GetDisplayName(id) : null;
            Add(lines, "  ", strings.Format("Cli_TacticsDialogue_Node", name,
                TacticsDialoguePane.ModeWord(play.Node, strings), speaker ?? play.Node.Name));
        }
        else
        {
            Add(lines, "  ", name);
        }

        if (ClassicDialogueLine.CountLineOf(topic.InfoChain.Select(static row => row.Info).ToList(), strings) is
            { Length: > 0 } count)
        {
            Add(lines, "    ", count);
        }

        foreach (var row in topic.InfoChain)
        {
            if (row.Info.Classic is not TacticsLineDetail line)
            {
                continue;
            }

            var key = line.Row?.Key ?? line.Text?.Key;
            var said = row.Info.Responses.Count > 0
                ? string.Join(" ", row.Info.Responses.Select(static response => response.Text))
                : line.Note(strings) ?? "";
            Add(lines, "    ", key is null
                ? said
                : strings.Format("Cli_TacticsDialogue_Row", line.Label, key, said));
            if (line.EndLine(strings) is { } end)
            {
                Add(lines, "      ", end);
            }
        }
    }

    /// <summary>Adds a row at its indent, each stored line break starting a new entry two spaces further in.</summary>
    private static void Add(List<string> lines, string indent, string text)
    {
        var parts = text.Split(LineBreaks, StringSplitOptions.None);
        lines.Add(indent + parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            lines.Add(indent + "  " + parts[i]);
        }
    }
}
