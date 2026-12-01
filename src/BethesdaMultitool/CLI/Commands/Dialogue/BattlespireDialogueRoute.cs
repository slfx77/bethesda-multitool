using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue tree</c> and <c>dialogue stats</c> for a Battlespire INSTALL (its root, its GAMEDATA folder, or a
///     folder inside it): the talkers' conversations as GAME.EXE reads them (BS-TALK-VIEW-2), in the words the Dialogue
///     tab draws (BattlespireDialogueView, BattlespireDialoguePane). The route is taken only for a DIRECTORY the classic
///     locator places in a Battlespire install (<see cref="TryLocate" />); every other input keeps its route. <c>-q</c>
///     names one talker by its prefix (SK1, ignoring case); <c>-l</c> limits the talkers written; <c>-o</c> writes a new
///     file. A cell's stored line end is kept, as classic text keeps one (shown as stored): the text after it goes on
///     its own printed line, two spaces further in than its row.
/// </summary>
internal static class BattlespireDialogueRoute
{
    /// <summary>The line ends a stored cell may hold (CR LF, as the tables store it; a lone LF or CR too).</summary>
    private static readonly string[] LineBreaks = ["\r\n", "\n", "\r"];

    /// <summary>Whether an input is a directory of a Battlespire install, and its GAMEDATA folder.</summary>
    /// <param name="input">The command's input.</param>
    /// <param name="dataRoot">The GAMEDATA folder.</param>
    /// <returns>True for a Battlespire install directory; false for a file and any other directory.</returns>
    internal static bool TryLocate(string input, [NotNullWhen(true)] out string? dataRoot)
    {
        dataRoot = null;
        if (string.IsNullOrWhiteSpace(input) || !Directory.Exists(input))
        {
            return false;
        }

        dataRoot = BattlespireDialogueView.DataRootOf(input);
        return dataRoot is not null;
    }

    /// <summary>Whether <c>dialogue tree</c> takes this route: a Battlespire install directory and no load order.</summary>
    /// <param name="input">The command's input.</param>
    /// <param name="loadOrder">The command's --load-order, or null.</param>
    /// <returns>True when the route is taken.</returns>
    internal static bool TakesTree(string input, string[]? loadOrder)
    {
        return loadOrder is not { Length: > 0 } && TryLocate(input, out _);
    }

    /// <summary>
    ///     Writes the text tree of a Battlespire install; false (nothing written) when the input is not one, so the
    ///     caller takes its existing route.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="limit">The most talkers written.</param>
    /// <param name="prefix">One talker's prefix, or null for every talker.</param>
    /// <param name="output">A new file to write, or null for the console.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Battlespire install.</returns>
    internal static async Task<bool> TryRunTreeAsync(
        string input, int? limit, string? prefix, string? output, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var dataRoot))
        {
            return false;
        }

        var strings = CliText.Catalog;
        if (!string.IsNullOrEmpty(output) && File.Exists(output))
        {
            await Console.Error.WriteLineAsync(strings.Format("Cli_BattlespireDialogue_OutputExists", output));
            return true;
        }

        await Console.Error.WriteLineAsync(strings.Format("Cli_BattlespireDialogue_Reading", dataRoot));
        var view = await Task.Run(() => BattlespireDialogueView.Read(dataRoot, strings, cancellationToken),
            cancellationToken);
        var lines = Tree(view, limit, prefix, strings, out var error);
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

        await Console.Error.WriteLineAsync(strings.Format("Cli_BattlespireDialogue_Written", output));
        return true;
    }

    /// <summary>Writes the statistics of a Battlespire install; false (nothing written) when the input is not one.</summary>
    /// <param name="input">The command's input.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the input was a Battlespire install.</returns>
    internal static async Task<bool> TryRunStatsAsync(string input, CancellationToken cancellationToken)
    {
        if (!TryLocate(input, out var dataRoot))
        {
            return false;
        }

        var strings = CliText.Catalog;
        var view = await Task.Run(() => BattlespireDialogueView.Read(dataRoot, strings, cancellationToken),
            cancellationToken);
        foreach (var line in Statistics(view, dataRoot, strings))
        {
            await Console.Out.WriteLineAsync(line);
        }

        return true;
    }

    /// <summary>
    ///     The text tree of a view, in its talkers' order: each talker's name and files; its starts, each with its short
    ///     condition and the line it opens (or its note); then each step, its NPC line (or its note), each reply it
    ///     offers with its button's words, and its end line when it offers none. One entry per printed line: a stored
    ///     line end continues its row on the next entry, two spaces further in.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="limit">The most talkers written.</param>
    /// <param name="prefix">One talker's prefix (ignoring case), or null.</param>
    /// <param name="strings">The catalog.</param>
    /// <param name="error">Why nothing was written (no such talker), or null.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Tree(BattlespireDialogueView view, int? limit, string? prefix,
        IStringCatalog strings, out string? error)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(strings);
        error = null;
        var talkers = view.Talkers.ToList();
        if (!string.IsNullOrEmpty(prefix))
        {
            talkers =
            [
                .. talkers.Where(talker =>
                    string.Equals(talker.Prefix, prefix, StringComparison.OrdinalIgnoreCase))
            ];
            if (talkers.Count == 0)
            {
                error = strings.Format("Cli_BattlespireDialogue_NoTalker", prefix);
                return [];
            }
        }

        var lines = new List<string>();
        foreach (var talker in limit is { } most ? talkers.Take(Math.Max(0, most)) : talkers)
        {
            var node = view.Tree.QuestTrees[talker.QuestFormId];
            Add(lines, "", strings.Format("Cli_BattlespireDialogue_Talker", talker.DisplayName,
                talker.Conversation.CheckName, talker.Conversation.TableName));
            foreach (var topic in node.Topics)
            {
                if (topic.Topic?.Classic is not BattlespireTopicDetail detail)
                {
                    continue;
                }

                if (detail.Kind == BattlespireTopicKind.Start)
                {
                    Add(lines, "  ", topic.TopicName ?? "");
                    foreach (var row in topic.InfoChain)
                    {
                        Add(lines, "    ", StartLine(row, strings));
                    }

                    continue;
                }

                AddStep(lines, topic, strings);
            }
        }

        return lines;
    }

    /// <summary>The statistics of a view: talkers, starts by outcome, steps, offers, the game's defects, flags.</summary>
    /// <param name="view">The view.</param>
    /// <param name="dataRoot">The GAMEDATA folder read.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The lines.</returns>
    internal static IReadOnlyList<string> Statistics(BattlespireDialogueView view, string dataRoot,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(strings);
        var install = view.Install;
        var starts = install.Conversations.SelectMany(static conversation => conversation.Starts).ToList();
        var steps = install.Conversations.SelectMany(static conversation => conversation.Steps).ToList();
        var tested = install.Flags.Values.Where(static flag => flag.Tested > 0).ToList();
        return
        [
            strings.Format("Cli_BattlespireDialogue_StatsHeader", dataRoot, install.Talkers.Count,
                install.Prefixes.Count, view.Counts.Conversations),
            strings.Format("Cli_BattlespireDialogue_StatsStarts", starts.Count,
                starts.Count(static start => start.Outcome == BattlespireTalkStartOutcome.Conversation),
                starts.Count(static start => start.Outcome == BattlespireTalkStartOutcome.StatusLine),
                starts.Count(static start => start.Outcome == BattlespireTalkStartOutcome.Missing)),
            strings.Format("Cli_BattlespireDialogue_StatsSteps", steps.Count,
                steps.Sum(static step => step.Replies.Count), view.Counts.Replies,
                steps.Count(static step => step.End == BattlespireTalkStepEnd.Hang),
                steps.Count(static step => step.End == BattlespireTalkStepEnd.PastFile)),
            strings.Format("Cli_BattlespireDialogue_StatsFlags", tested.Count,
                tested.Count(static flag => flag.Sources.Count == 0))
        ];
    }

    /// <summary>A start row: its number, its short condition, and the line it opens or its note.</summary>
    private static string StartLine(InfoDialogueNode row, IStringCatalog strings)
    {
        var line = row.Info.Classic!;
        var conditions = line.Conditions().Lines;
        var when = conditions.Count > 0 ? ConditionShortForm.Words(conditions[0], strings) : "";
        return strings.Format("Cli_BattlespireDialogue_Start", line.Label, when, Said(row, line, strings));
    }

    /// <summary>A step: its Saycode and NPC line (or its note), each reply and its words, or its end line.</summary>
    private static void AddStep(List<string> lines, TopicDialogueNode topic, IStringCatalog strings)
    {
        if (topic.InfoChain.Count == 0)
        {
            return;
        }

        var row = topic.InfoChain[0];
        var line = row.Info.Classic!;
        var code = topic.Topic?.Classic?.PickerDetail() ?? topic.Topic?.EditorId ?? "";
        Add(lines, "  ", strings.Format("Cli_BattlespireDialogue_Step", code, Said(row, line, strings)));
        if (row.Info.Responses.Count > 0 && line.Note(strings) is { } note)
        {
            Add(lines, "    ", note);
        }

        if (row.ChoiceTopics.Count == 0)
        {
            if (line.EndLine(strings) is { } end)
            {
                Add(lines, "    ", end);
            }

            return;
        }

        foreach (var choice in row.ChoiceTopics)
        {
            var words = ClassicDialogueTopic.ChoiceWordsOf(choice, row, strings);
            var text = choice.TopicName ?? "";
            Add(lines, "    ", words is null
                ? strings.Format("Cli_BattlespireDialogue_Reply", text)
                : strings.Format("Cli_BattlespireDialogue_ReplyWords", text, words));
        }
    }

    /// <summary>
    ///     Adds a row at its indent, keeping its stored line ends: the text after each goes on its own entry, two
    ///     spaces further in (SK1A2A's reply "Verse one" CR LF "verse two" prints as two lines).
    /// </summary>
    private static void Add(List<string> lines, string indent, string text)
    {
        var parts = text.Split(LineBreaks, StringSplitOptions.None);
        lines.Add(indent + parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            lines.Add(indent + "  " + parts[i]);
        }
    }

    /// <summary>What a row says: its text, else its note.</summary>
    private static string Said(InfoDialogueNode row, ClassicDialogueLine line, IStringCatalog strings)
    {
        return row.Info.Responses.Count > 0
            ? string.Join(" ", row.Info.Responses.Select(static response => response.Text))
            : line.Note(strings) ?? "";
    }
}
