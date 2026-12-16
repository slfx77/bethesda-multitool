using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Tes3;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     CLI commands for dialogue tree and NPC browsing.
/// </summary>
internal static class DialogueTreeCommand
{
    internal static Command CreateTreeCommand()
    {
        var command = new Command("tree", CliText.Get("Cli_DialogueTreeCommand_CreateTreeCommand_command_Help"));

        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_DialogueTreeCommand_CreateTreeCommand_inputArg_Help") };
        var limitOpt = new Option<int?>("-l", "--limit") { Description = CliText.Get("Cli_DialogueTreeCommand_CreateTreeCommand_limitOpt_Help") };
        var questOpt = new Option<string?>("-q", "--quest")
            { Description = CliText.Get("Cli_DialogueTreeCommand_CreateTreeCommand_questOpt_Help") };
        var outputOpt = new Option<string?>("-o", "--output") { Description = CliText.Get("Cli_DialogueTreeCommand_CreateTreeCommand_outputOpt_Help") };

        var loadOrderOpt = LoadOrderOptions.CreateOption();
        var allowMissingOpt = LoadOrderOptions.CreateAllowMissingMastersOption();
        command.Options.Add(loadOrderOpt);
        command.Options.Add(allowMissingOpt);
        command.Arguments.Add(inputArg);
        command.Options.Add(limitOpt);
        command.Options.Add(questOpt);
        command.Options.Add(outputOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var limit = parseResult.GetValue(limitOpt);
            var quest = parseResult.GetValue(questOpt);
            var output = parseResult.GetValue(outputOpt);
            await RunTreeAsync(input, limit, quest, output, parseResult.GetValue(loadOrderOpt),
                parseResult.GetValue(allowMissingOpt), cancellationToken);
        });

        return command;
    }

    internal static Command CreateNpcCommand()
    {
        var command = new Command("npc", CliText.Get("Cli_DialogueTreeCommand_CreateNpcCommand_command_Help"));

        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_DialogueTreeCommand_CreateNpcCommand_inputArg_Help") };
        var npcArg = new Argument<string?>("npc")
            { Description = CliText.Get("Cli_DialogueTreeCommand_CreateNpcCommand_npcArg_Help"), Arity = ArgumentArity.ZeroOrOne };
        var listOpt = new Option<bool>("--list") { Description = CliText.Get("Cli_DialogueTreeCommand_CreateNpcCommand_listOpt_Help") };

        var loadOrderOpt = LoadOrderOptions.CreateOption();
        var allowMissingOpt = LoadOrderOptions.CreateAllowMissingMastersOption();
        command.Options.Add(loadOrderOpt);
        command.Options.Add(allowMissingOpt);
        command.Arguments.Add(inputArg);
        command.Arguments.Add(npcArg);
        command.Options.Add(listOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var npc = parseResult.GetValue(npcArg);
            var list = parseResult.GetValue(listOpt);
            await RunNpcAsync(input, npc, list, parseResult.GetValue(loadOrderOpt),
                parseResult.GetValue(allowMissingOpt), cancellationToken);
        });

        return command;
    }

    private static async Task RunTreeAsync(string input, int? limit, string? questFilter, string? output, string[]? loadOrder, bool allowMissing,
        CancellationToken cancellationToken)
    {
        // A Fallout or Fallout 2 install directory takes its own route (-q names a script there), as do a
        // Battlespire install directory (-q names a talker's prefix) and a Fallout Tactics install directory (-q
        // names a mission's file stem); every other input, and any explicit load order, keeps the route below.
        if (FalloutDialogueRoute.TakesTree(input, loadOrder)
            && await FalloutDialogueRoute.TryRunTreeAsync(input, limit, questFilter, output, cancellationToken))
        {
            return;
        }

        if (BattlespireDialogueRoute.TakesTree(input, loadOrder)
            && await BattlespireDialogueRoute.TryRunTreeAsync(input, limit, questFilter, output, cancellationToken))
        {
            return;
        }

        if (TacticsDialogueRoute.TakesTree(input, loadOrder)
            && await TacticsDialogueRoute.TryRunTreeAsync(input, limit, questFilter, output, cancellationToken))
        {
            return;
        }

        var selected = await SelectedViewCli.LoadAsync(input, loadOrder, allowMissing, cancellationToken);
        var loaded = selected == null ? await DialogueCommand.LoadFileOrDataFilesAsync(input, cancellationToken)
            : (selected.Records, selected.Records.FormIdToEditorId);
        if (loaded == null)
        {
            return;
        }

        var (result, formIdMap) = loaded.Value;

        if (result.IsTes3 && string.IsNullOrEmpty(questFilter))
        {
            // Morrowind has no quests: the merged topics by type, each with the Choice steps its lines reach.
            var tes3Report = string.Join(Environment.NewLine,
                Tes3DialogueTextWriter.WriteTree(Tes3DialogueTreeBuilder.For(result), limit)) + Environment.NewLine;
            if (!string.IsNullOrEmpty(output))
            {
                if (File.Exists(output)) { throw new IOException($"Output already exists: {output}"); }
                await SelectedViewCli.WriteProvenanceAsync(selected, output, cancellationToken);
                await using var tes3File = new FileStream(output, FileMode.CreateNew);
                await using var tes3Writer = new StreamWriter(tes3File);
                await tes3Writer.WriteAsync(tes3Report.AsMemory(), cancellationToken);
                AnsiConsole.MarkupLine("[green]Dialogue tree written to:[/] {0}", DialogueCliMarkup.Literal(output));
            }
            else
            {
                Console.Write(tes3Report);
            }

            return;
        }

        if (result.DialogueTree == null)
        {
            AnsiConsole.MarkupLine("[yellow]No dialogue tree found.[/]");
            return;
        }

        var lookup = DialogueCommand.DialogueNames(result, formIdMap);

        // Filter by quest if specified
        var tree = result.DialogueTree;
        if (!string.IsNullOrEmpty(questFilter))
        {
            var questFormId = selected != null ? selected.Index.ResolveTarget(questFilter, selected.Order)
                : CliHelpers.ParseFormId(questFilter) ?? 0;
            if (questFormId == 0)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] Invalid FormID: {0}", DialogueCliMarkup.Literal(questFilter));
                return;
            }

            // The quest as the Quest picker lists it: each topic with that quest's lines only, shared topics and
            // quests reached only through their lines included.
            var selectedQuest = DialogueQuestTopicIndex.SelectQuest(tree, questFormId, result.Game,
                id => lookup.GetValueOrDefault(id));
            if (selectedQuest is null)
            {
                AnsiConsole.MarkupLine("[yellow]Quest 0x{0:X8} not found in dialogue tree.[/]", questFormId);
                return;
            }

            tree = selectedQuest;
        }

        // Apply limit
        if (limit.HasValue && tree.QuestTrees.Count > limit.Value)
        {
            var limited = tree.QuestTrees.Take(limit.Value).ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
            tree = new DialogueTreeResult
            {
                QuestTrees = limited,
                OrphanTopics = tree.OrphanTopics
            };
        }

        var resolver = result.CreateResolver(result.Game == BethesdaGame.Starfield ? null : lookup);
        var report = GeckDialogueWriter.GenerateDialogueTreeReport(tree, resolver, result.Game,
            StarfieldSharedResponses.Index(result, result.Dialogues));

        if (!string.IsNullOrEmpty(output))
        {
            if (File.Exists(output)) { throw new IOException($"Output already exists: {output}"); }
            await SelectedViewCli.WriteProvenanceAsync(selected, output, cancellationToken);
            await using var file = new FileStream(output, FileMode.CreateNew);
            await using var writer = new StreamWriter(file);
            await writer.WriteAsync(report.AsMemory(), cancellationToken);
            AnsiConsole.MarkupLine("[green]Dialogue tree written to:[/] {0}", DialogueCliMarkup.Literal(output));
        }
        else
        {
            Console.Write(report);
        }
    }

    private static async Task RunNpcAsync(string input, string? npcFilter, bool listMode, string[]? loadOrder, bool allowMissing,
        CancellationToken cancellationToken)
    {
        var selected = await SelectedViewCli.LoadAsync(input, loadOrder, allowMissing, cancellationToken);
        var loaded = selected == null ? await DialogueCommand.LoadFileOrDataFilesAsync(input, cancellationToken)
            : (selected.Records, selected.Records.FormIdToEditorId);
        if (loaded == null)
        {
            return;
        }

        var (result, formIdMap) = loaded.Value;

        var lookup = DialogueCommand.DialogueNames(result, formIdMap, includeDisplayNames: true);

        // Group all dialogue by speaker
        var bySpeaker = SpeakerLines(result)
            .Where(d => d.SpeakerFormId is > 0)
            .GroupBy(d => d.SpeakerFormId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        if (listMode || string.IsNullOrEmpty(npcFilter))
        {
            RunNpcList(bySpeaker, lookup);
            return;
        }

        // Find the NPC -- try hex FormID first, then partial name match
        uint targetFormId = selected != null && npcFilter.Contains(':')
            ? selected.Index.ResolveTarget(npcFilter, selected.Order) : 0;
        if (npcFilter.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
            uint.TryParse(npcFilter, NumberStyles.HexNumber, null, out _))
        {
            targetFormId = CliHelpers.ParseFormId(npcFilter) ?? 0;
        }

        if (targetFormId == 0 ||
            result.Game == BethesdaGame.Starfield && !bySpeaker.ContainsKey(targetFormId) &&
            !npcFilter.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && !npcFilter.Contains(':'))
        {
            // A localized name such as "Ada" may also be valid hexadecimal.
            var matches = bySpeaker.Keys
                .Where(id => SpeakerMatches(id, npcFilter, lookup, result))
                .ToList();

            if (matches.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]No NPCs found matching '{0}'.[/]", Markup.Escape(npcFilter));
                return;
            }

            if (matches.Count > 1)
            {
                AnsiConsole.MarkupLine("[yellow]Multiple NPCs match '{0}':[/]", Markup.Escape(npcFilter));
                foreach (var id in matches.Take(10))
                {
                    AnsiConsole.MarkupLine("  0x{0:X8}  {1}  ({2} lines)", id,
                        DialogueCliMarkup.Literal(lookup.GetValueOrDefault(id, "?")), bySpeaker[id].Count);
                }

                return;
            }

            targetFormId = matches[0];
        }

        if (!bySpeaker.TryGetValue(targetFormId, out var npcDialogues))
        {
            AnsiConsole.MarkupLine("[yellow]NPC 0x{0:X8} has no dialogue lines.[/]", targetFormId);
            return;
        }

        var npcName = lookup.GetValueOrDefault(targetFormId, "?");
        RunNpcConversationTree(targetFormId, npcName, npcDialogues, result, lookup);
    }

    /// <summary>
    ///     The lines `dialogue npc` groups by speaker. Morrowind: the merged view's lines only (the winners of the load
    ///     order, their speakers resolved across it), never a version a later plugin replaced; every other game: all.
    /// </summary>
    internal static IEnumerable<DialogueRecord> SpeakerLines(RecordCollection result)
    {
        return result.IsTes3
            ? Tes3DialogueTreeBuilder.For(result).Topics.SelectMany(topic => topic.InfoChain).Select(node => node.Info)
            : result.Dialogues;
    }

    internal static bool SpeakerMatches(uint id, string filter, Dictionary<uint, string> names, RecordCollection records) =>
        names.GetValueOrDefault(id)?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true ||
        records.Game == BethesdaGame.Starfield && records.FormIdToEditorId.GetValueOrDefault(id)
            ?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;

    private static void RunNpcList(Dictionary<uint, List<DialogueRecord>> bySpeaker,
        Dictionary<uint, string> lookup)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule("[blue]NPCs with Dialogue[/]").LeftJustified());
        AnsiConsole.WriteLine();

        // Count topics per speaker
        var rows = bySpeaker
            .Select(kvp =>
            {
                var topics = kvp.Value
                    .Where(d => d.TopicFormId is > 0)
                    .Select(d => d.TopicFormId!.Value)
                    .Distinct()
                    .Count();

                return new
                {
                    FormId = kvp.Key,
                    Name = lookup.GetValueOrDefault(kvp.Key, "(unknown)"),
                    Topics = topics,
                    Lines = kvp.Value.Count
                };
            })
            .OrderByDescending(r => r.Lines)
            .ToList();

        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("NPC Name");
        table.AddColumn(new TableColumn("FormID").RightAligned());
        table.AddColumn(new TableColumn("Topics").RightAligned());
        table.AddColumn(new TableColumn("Lines").RightAligned());

        foreach (var row in rows)
        {
            table.AddRow(Markup.Escape(row.Name), $"0x{row.FormId:X8}", $"{row.Topics:N0}", $"{row.Lines:N0}");
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"\n[dim]{rows.Count} NPCs total[/]");
    }

    private static void RunNpcConversationTree(uint npcFormId, string npcName,
        List<DialogueRecord> npcDialogues, RecordCollection result, Dictionary<uint, string> lookup)
    {
        var topics = result.DialogTopics.DistinctBy(topic => topic.FormId).ToDictionary(topic => topic.FormId);
        var sharedTargets = StarfieldSharedResponses.Index(result, npcDialogues);
        var questGroups = npcDialogues
            .GroupBy(d => d.QuestFormId ?? (result.Game == BethesdaGame.Starfield && d.TopicFormId is { } parent
                ? topics.GetValueOrDefault(parent)?.QuestFormId : null) ?? 0)
            .OrderByDescending(g => g.Count())
            .ToList();

        var topicCount = npcDialogues
            .Where(d => d.TopicFormId is > 0)
            .Select(d => d.TopicFormId!.Value)
            .Distinct()
            .Count();

        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule($"[blue]NPC: {Markup.Escape(npcName)} (0x{npcFormId:X8})[/]").LeftJustified());
        AnsiConsole.MarkupLine(
            $"Found in [green]{questGroups.Count}[/] quest(s), [green]{topicCount}[/] topic(s), [green]{npcDialogues.Count}[/] dialogue line(s)");
        AnsiConsole.WriteLine();

        // Build topic type lookup (GroupBy handles duplicate FormIds in dump scenarios)
        var topicTypeMap = topics.ToDictionary(pair => pair.Key, pair => pair.Value.TopicTypeName);
        var topicNameMap = topics.ToDictionary(pair => pair.Key, pair =>
            DialogueTopicLabels.IsGreeting(pair.Value.EditorId) ? pair.Value.EditorId! :
                pair.Value.FullName ?? pair.Value.EditorId ?? $"0x{pair.Key:X8}");
        // Morrowind: each line's conditions, choices and journal entries follow its text.
        var tes3 = result.IsTes3 ? Tes3DialogueContext.For(result) : null;

        foreach (var questGroup in questGroups)
        {
            var questFormId = questGroup.Key;
            var questName = questFormId > 0
                ? lookup.GetValueOrDefault(questFormId, $"0x{questFormId:X8}")
                : "(No Quest)";

            AnsiConsole.Write(new Rule(
                $"[yellow]Quest: {Markup.Escape(questName)} (0x{questFormId:X8})[/]").LeftJustified());
            AnsiConsole.WriteLine();

            // Group by topic within quest
            var topicGroups = questGroup
                .GroupBy(d => d.TopicFormId ?? 0)
                .OrderBy(g =>
                {
                    // By topic type: Conversation first, then Topic, then the others (or, where the game stores a
                    // category, its second, its first and the others).
                    return topics.GetValueOrDefault(g.Key)?.TopicType switch
                    {
                        1 => 0,
                        0 => 1,
                        _ => 2
                    };
                })
                .ThenBy(g => g.Key)
                .ToList();

            foreach (var topicGroup in topicGroups)
            {
                var topicFormId = topicGroup.Key;
                var topicName = topicFormId > 0
                    ? topicNameMap.GetValueOrDefault(topicFormId, $"0x{topicFormId:X8}")
                    : "(Unlinked)";
                var topicType = topicFormId > 0
                    ? topicTypeMap.GetValueOrDefault(topicFormId, "?")
                    : "?";

                AnsiConsole.MarkupLine(
                    $"  [cyan]Topic: {Markup.Escape(topicName)} [[{Markup.Escape(topicType)}]] (0x{topicFormId:X8})[/]");

                var infos = topicGroup.ToList();
                if (result.Game == BethesdaGame.Starfield)
                {
                    DialogueInfoOrder.Sort(infos, topics.GetValueOrDefault(topicFormId)?.StarfieldInfoOrder);
                }
                else
                {
                    infos = DialogueCommand.OrderInfoChain(infos);
                }
                var index = 1;

                foreach (var info in infos)
                {
                    var (speakerLabel, speakerColor) =
                        DialogueCommand.ResolveSpeakerDisplay(info, lookup, topicTypeMap);
                    // In NPC tree context, fallback to the NPC name if no specific speaker
                    if (info.SpeakerFormId is not > 0 && speakerColor == "dim")
                    {
                        speakerLabel = npcName;
                        speakerColor = "green";
                    }

                    if (result.Game == BethesdaGame.Starfield && info.SharedInfoFormId is > 0)
                    {
                        AnsiConsole.WriteLine($"    Shared INFO (DNAM): 0x{info.SharedInfoFormId.Value:X8}");
                    }

                    var responses = StarfieldSharedResponses.For(info, sharedTargets);
                    foreach (var resp in responses)
                    {
                        var text = resp.Text ?? "(no text)";
                        var flags = DialogueCommand.BuildFlagString(info, result.Game);
                        AnsiConsole.MarkupLine(
                            $"    [dim][[{index}]][/] [{speakerColor}]{Markup.Escape(speakerLabel)}:[/] \"{Markup.Escape(text)}\"{flags}");
                    }

                    if (responses.Count == 0)
                    {
                        var flags = DialogueCommand.BuildFlagString(info, result.Game);
                        AnsiConsole.MarkupLine(
                            $"    [dim][[{index}]][/] [{speakerColor}]{Markup.Escape(speakerLabel)}:[/] [dim](no response text)[/]{flags}");
                    }

                    if (tes3?.Dialogue.FindInfo(info.FormId) is { } tes3Node)
                    {
                        foreach (var line in Tes3DialogueTextWriter.WriteInfoSummary(tes3Node, tes3))
                        {
                            AnsiConsole.WriteLine("        " + line);
                        }
                    }

                    // Show links
                    if (info.LinkToTopics.Count > 0)
                    {
                        var linkNames = info.LinkToTopics
                            .Select(id => topicNameMap.GetValueOrDefault(id, $"0x{id:X8}"))
                            .ToList();
                        AnsiConsole.MarkupLine(
                            $"        [dim]-> Links to: {Markup.Escape(string.Join(", ", linkNames))}[/]");
                    }

                    if (info.AddTopics.Count > 0)
                    {
                        var addNames = info.AddTopics
                            .Select(id => topicNameMap.GetValueOrDefault(id, $"0x{id:X8}"))
                            .ToList();
                        AnsiConsole.MarkupLine(
                            $"        [dim]+ Unlocks: {Markup.Escape(string.Join(", ", addNames))}[/]");
                    }

                    index++;
                }

                AnsiConsole.WriteLine();
            }
        }
    }
}
