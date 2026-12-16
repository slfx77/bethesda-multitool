// Pending migration: unattributed/debug/verify commands will move to analysis tools

#pragma warning disable IDE0051, S1144

using System.CommandLine;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Semantic;
using Slfx77.Multitool.Core.Localization;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     CLI command for dialogue parsing diagnostics.
///     Entry point and shared utilities used by subcommand classes.
/// </summary>
public static class DialogueCommand
{
    public static Command Create()
    {
        var command = new Command("dialogue", CliText.Get("Cli_DialogueCommand_Create_command_Help"));

        command.Subcommands.Add(DialogueStatsCommand.CreateStatsCommand());
        command.Subcommands.Add(DialogueTreeCommand.CreateTreeCommand());
        command.Subcommands.Add(CreateTopicCommand());
        command.Subcommands.Add(DialogueTreeCommand.CreateNpcCommand());
        command.Subcommands.Add(DialoguePlayerLinesCommand.CreatePlayerLinesCommand());
        command.Subcommands.Add(DialogueProvenanceCommand.CreateProvenanceCommand());
        command.Subcommands.Add(DialogueViewsCommand.Create());
        command.Subcommands.Add(DialogueAudioCommand.Create());
        command.Subcommands.Add(DialogueAudioCatalogCommand.Create());
        command.Subcommands.Add(DialogueSpeakCommand.Create());
        command.Subcommands.Add(DialogueSceneCommand.Create());

        return command;
    }

    #region Shared Utilities

    /// <summary>
    ///     A plugin or dump file. A folder is refused here: only <see cref="LoadFileOrDataFilesAsync" /> reads one.
    /// </summary>
    /// <param name="input">The plugin or dump to load.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <param name="whileOpen">
    ///     Runs on the loaded records before the file is closed: what reads a record's stored bytes on demand (its
    ///     Papyrus script data) must read them here, since the load is disposed when this method returns.
    /// </param>
    internal static async Task<(RecordCollection result, Dictionary<uint, string> formIdMap)?> LoadAndParseAsync(
        string input, CancellationToken cancellationToken, Action<RecordCollection>? whileOpen = null)
    {
        if (Directory.Exists(input))
        {
            if (FalloutDialogueRoute.RefuseInstall(input))
            {
                return null;
            }

            AnsiConsole.MarkupLine("[red]Error:[/] Only dialogue topic, tree and npc read a folder: {0}",
                Markup.Escape(input));
            return null;
        }

        using var loaded = await CliSemanticLoader.TryLoadAsync(
            input,
            Path.GetExtension(input).Equals(".dmp", StringComparison.OrdinalIgnoreCase)
                ? "Loading dialogue from memory dump..."
                : "Loading dialogue from ESM...",
            null,
            cancellationToken);
        if (loaded == null)
        {
            return null;
        }

        whileOpen?.Invoke(loaded.Records);
        return (loaded.Records, loaded.RawResult.FormIdMap);
    }

    /// <summary>
    ///     `dialogue topic`, `tree` and `npc`: a file as <see cref="LoadAndParseAsync" /> reads it, or Morrowind's Data
    ///     Files folder as one load order (another game's folder is refused from its headers, before any load).
    /// </summary>
    /// <param name="input">A plugin or dump file, or Morrowind's Data Files folder.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <param name="whileOpen">
    ///     For a file, as <see cref="LoadAndParseAsync" /> runs it; a Morrowind folder has no Papyrus script data and
    ///     never runs it.
    /// </param>
    internal static async Task<(RecordCollection result, Dictionary<uint, string> formIdMap)?>
        LoadFileOrDataFilesAsync(string input, CancellationToken cancellationToken,
            Action<RecordCollection>? whileOpen = null)
    {
        if (!Directory.Exists(input))
        {
            return await LoadAndParseAsync(input, cancellationToken, whileOpen);
        }

        // The headers decide before anything is loaded: a folder is Morrowind's Data Files or nothing (a Fallout or
        // Fallout 2 install is named: dialogue tree and dialogue stats read one).
        if (FalloutDialogueRoute.RefuseInstall(input))
        {
            return null;
        }

        if (!await EsmLoadOrderResolver.IsTes3DirectoryAsync(input, cancellationToken))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] A folder is read for Morrowind's Data Files only: {0}",
                Markup.Escape(input));
            return null;
        }

        // Morrowind's Data Files folder: the whole load order, its dialogue merged by topic name. The order is
        // printed first (our rule, Tes3LoadOrderRule; what the game's loader does is unread, R5).
        var order = await EsmLoadOrderResolver.ResolveDirectoryAsync(input, cancellationToken);
        var missing = order
            .SelectMany(file => file.Header.Masters)
            .Where(master => !order.Any(file =>
                string.Equals(file.FileName, master, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        AnsiConsole.MarkupLine("Load order (ours: dependency, then modification time in whole seconds, then release " +
                               "order of the game's own masters, then name): {0}{1}",
            Markup.Escape(string.Join(", ", order.Select(file => file.FileName))),
            missing.Count == 0 ? "" : Markup.Escape("; missing master: " + string.Join(", ", missing)));
        var merged = await SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync(input,
            cancellationToken: cancellationToken);
        if (merged is not { Records.IsTes3: true })
        {
            AnsiConsole.MarkupLine("[red]Error:[/] A folder is read for Morrowind's Data Files only: {0}",
                Markup.Escape(input));
            return null;
        }

        return (merged.Records, new Dictionary<uint, string>(merged.Records.FormIdToEditorId));
    }

    internal static Dictionary<uint, string> DialogueNames(RecordCollection records, Dictionary<uint, string> fileNames,
        bool includeDisplayNames = false)
    {
        var names = new Dictionary<uint, string>(fileNames);
        foreach (var (id, name) in records.FormIdToEditorId)
        {
            names.TryAdd(id, name);
        }
        if (records.Game == BethesdaGame.Starfield)
        {
            foreach (var (id, name) in records.FormIdToDisplayName)
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    names[id] = name;
                }
            }
        }
        else if (includeDisplayNames)
        {
            foreach (var (id, name) in records.FormIdToDisplayName)
            {
                names.TryAdd(id, name);
            }
        }
        return names;
    }

    internal static string FormatPct(int count, int total)
    {
        return total > 0 ? $"{100.0 * count / total:F1}%" : "N/A";
    }

    internal static bool HasAnySpeakerAttribution(DialogueRecord d)
    {
        return d.SpeakerFormId is > 0 || d.SpeakerFactionFormId is > 0 ||
               d.SpeakerRaceFormId is > 0 || d.SpeakerVoiceTypeFormId is > 0;
    }

    /// <summary>
    ///     Resolve the best display label for a dialogue line's speaker.
    ///     Returns (label, spectre_color) for rendering.
    /// </summary>
    internal static (string Label, string Color) ResolveSpeakerDisplay(
        DialogueRecord info,
        Dictionary<uint, string> lookup,
        Dictionary<uint, string> topicTypeMap)
    {
        // Named NPC speaker
        if (info.SpeakerFormId is > 0)
        {
            var name = lookup.GetValueOrDefault(info.SpeakerFormId.Value, $"0x{info.SpeakerFormId.Value:X8}");
            return (name, "green");
        }

        // Radio topic -> radio glyph + station name
        if (info.TopicFormId is > 0 &&
            topicTypeMap.GetValueOrDefault(info.TopicFormId.Value) == "Radio")
        {
            var stationName = info.QuestFormId is > 0
                ? lookup.GetValueOrDefault(info.QuestFormId.Value, "Radio Station")
                : "Radio Station";
            return ($"\U0001F4FB {stationName}", "yellow");
        }

        // Faction/voice type/race speaker -> generic response
        if (info.SpeakerFactionFormId is > 0 || info.SpeakerVoiceTypeFormId is > 0 ||
            info.SpeakerRaceFormId is > 0)
        {
            return ("Generic Response", "dim");
        }

        // No speaker data at all
        return ("Generic Response", "dim");
    }

    /// <summary>
    ///     The flag words a response's line ends with in <c>dialogue npc</c>, as Spectre markup (empty when none):
    ///     <see cref="FlagWords" />, then for a speech challenge with a stored difficulty that difficulty
    ///     ("Difficulty: Hard"), which no other slot of that line prints.
    /// </summary>
    internal static string BuildFlagString(DialogueRecord info, BethesdaGame game)
    {
        var flags = FlagWords(info, game);
        if (flags.Count == 0)
        {
            return "";
        }

        var text = string.Join(", ", flags);
        if (StoredInfoFlags.For(info, game).IsSpeechChallenge && info.Difficulty > 0)
        {
            text += $"; Difficulty: {info.DifficultyName}";
        }

        return $" [dim]({Markup.Escape(text)})[/]";
    }

    /// <summary>
    ///     The flag words of a response: the one word list (<see cref="StoredInfoFlags.Words" />: every set bit by the
    ///     Fallout 3 or New Vegas schema's name, read per game; a Fallout 3 or New Vegas plugin's from its DATA
    ///     subrecord). <c>dialogue npc</c> prints them after the line, <c>dialogue topic</c> as the Flags row.
    /// </summary>
    internal static IReadOnlyList<string> FlagWords(DialogueRecord info, BethesdaGame game)
    {
        return StoredInfoFlags.For(info, game).Words(game);
    }

    internal static List<DialogueRecord> OrderInfoChain(List<DialogueRecord> infos)
    {
        if (infos.Count <= 1)
        {
            return infos;
        }

        // Build PNAM chain: find the head (no PreviousInfo or PreviousInfo not in this group)
        var byFormId = infos.ToDictionary(i => i.FormId);
        var heads = infos.Where(i => i.PreviousInfo is not > 0 || !byFormId.ContainsKey(i.PreviousInfo!.Value))
            .ToList();

        if (heads.Count == 0)
        {
            return infos.OrderBy(i => i.InfoIndex).ToList();
        }

        // Walk each chain
        var ordered = new List<DialogueRecord>();
        var visited = new HashSet<uint>();

        foreach (var head in heads)
        {
            var current = head;
            while (current != null && visited.Add(current.FormId))
            {
                ordered.Add(current);
                // Find next: the INFO whose PreviousInfo points to current
                current = infos.FirstOrDefault(i =>
                    i.PreviousInfo == current.FormId && !visited.Contains(i.FormId));
            }
        }

        // Add any remaining that weren't in chains
        ordered.AddRange(infos.Where(info => visited.Add(info.FormId)));

        return ordered;
    }

    #endregion

    #region Topic Command

    private static Command CreateTopicCommand()
    {
        var command = new Command("topic", CliText.Get("Cli_DialogueCommand_CreateTopicCommand_command_Help"));

        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_DialogueCommand_CreateTopicCommand_inputArg_Help") };
        var formIdArg = new Argument<string>("formid") { Description = CliText.Get("Cli_DialogueCommand_CreateTopicCommand_formIdArg_Help") };

        command.Arguments.Add(inputArg);
        command.Arguments.Add(formIdArg);

        command.SetAction((parseResult, cancellationToken) =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var formIdStr = parseResult.GetValue(formIdArg)!;
            return RunTopicAsync(input, formIdStr, cancellationToken);
        });

        return command;
    }

    private static async Task<int> RunTopicAsync(string input, string formIdStr, CancellationToken cancellationToken)
    {
        // A line's Papyrus fragments are read from the stored INFO records while the file is still open.
        var fragmentRows = new Dictionary<uint, List<(string Label, string Value)>>();
        IStringCatalog whenStrings = ApplicationStrings.Create(CultureInfo.CurrentUICulture);
        var whenBox = new StrongBox<ResponseWhenContext?>();
        var modelBox = new StrongBox<RecordDetailModel?>();
        var loaded = await LoadFileOrDataFilesAsync(input, cancellationToken,
            records =>
            {
                modelBox.Value = BuildTopicModel(records, CliHelpers.ParseFormId(formIdStr) ?? 0);
                AddTopicFragmentRows(records, formIdStr, fragmentRows);
                whenBox.Value = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), whenStrings);
            });
        var whenContext = whenBox.Value;
        if (loaded == null)
        {
            return 1;
        }

        var (result, formIdMap) = loaded.Value;

        if (result.IsTes3)
        {
            // Morrowind: a topic is named by its text (a FormID still works), and its lines are the merged view's.
            var context = Tes3DialogueContext.For(result);
            var node = (CliHelpers.ParseFormId(formIdStr) is { } id and > 0 ? context.Dialogue.FindTopic(id) : null)
                       ?? context.Dialogue.FindTopic(formIdStr);
            if (node == null)
            {
                AnsiConsole.MarkupLine("[yellow]Topic {0} not found.[/]", Markup.Escape(formIdStr));
                return 1;
            }

            foreach (var line in Tes3DialogueTextWriter.WriteTopic(node, context))
            {
                await Console.Out.WriteLineAsync(line);
            }

            return 0;
        }

        var formId = CliHelpers.ParseFormId(formIdStr) ?? 0;
        if (formId == 0)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] Invalid FormID: {0}", DialogueCliMarkup.Literal(formIdStr));
            return 1;
        }

        var topic = result.DialogTopics.FirstOrDefault(t => t.FormId == formId);
        if (topic == null)
        {
            AnsiConsole.MarkupLine("[yellow]Topic 0x{0:X8} not found.[/]", formId);
            return 1;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule($"[blue]Topic 0x{formId:X8}[/]").LeftJustified());

        // Topic details
        if (result.Game == BethesdaGame.Starfield)
        {
            formIdMap = DialogueNames(result, formIdMap);
        }

        if (modelBox.Value is { } topicModel)
        {
            SharedRecordDetailShowRenderer.Render(AnsiConsole.Console, topicModel);
        }
        else
        {
            AnsiConsole.WriteLine();
            AnsiConsole.Write(BuildTopicTable(topic, formIdMap));
        }

        AnsiConsole.WriteLine();

        // Child INFO records
        var childInfos = result.Dialogues
            .Where(d => d.TopicFormId == formId)
            .ToList();
        DialogueInfoOrder.Sort(childInfos, topic.StarfieldInfoOrder);
        var sharedTargets = StarfieldSharedResponses.Index(result, childInfos);

        if (childInfos.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No INFO records linked to this topic.[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"[blue]{childInfos.Count} INFO record(s):[/]");
        if (whenContext?.Rules is not null)
        {
            AnsiConsole.WriteLine(whenStrings.GetString("Dialogue_NewGame_Meaning") + " " +
                                  whenStrings.GetString("Dialogue_NewGame_Assumption"));
        }

        // The quest block every response of the topic shares is printed once (ResponseListLayout.SharedQuestBlock).
        var sharedBlock = ResponseListLayout.SharedQuestBlock(childInfos
            .Select(child => whenContext is null
                ? ResponseWhen.None
                : DialogueResponseWhen.Describe(child, whenContext))
            .ToList());
        if (sharedBlock is not null)
        {
            AnsiConsole.WriteLine(whenStrings.GetString("Dialogue_SharedQuestBlock"));
            foreach (var line in sharedBlock)
            {
                AnsiConsole.WriteLine("  " + WhenGlyph(line.Truth) + line.Text);
            }
        }

        static string WhenGlyph(ConditionTruth? truth) => truth switch
        {
            ConditionTruth.True => "+ ",
            ConditionTruth.False => "- ",
            ConditionTruth.Unknown => "? ",
            _ => ""
        };

        AnsiConsole.WriteLine();

        foreach (var info in childInfos)
        {
            var infoTable = new Table().Border(TableBorder.Simple).HideHeaders();
            infoTable.AddColumn("Property");
            infoTable.AddColumn("Value");
            AddInfoRecordRows(infoTable, info, result.Game, formIdMap, sharedTargets);

            var responseWhen = whenContext is null
                ? ResponseWhen.None
                : DialogueResponseWhen.Describe(info, whenContext);
            if (sharedBlock is not null)
            {
                responseWhen = responseWhen.WithoutQuestBlock();
            }

            foreach (var line in responseWhen.Lines)
            {
                infoTable.AddRow(Markup.Escape(whenStrings.GetString("Dialogue_Cli_When")),
                    Markup.Escape(WhenGlyph(line.Truth) + line.Text));
            }

            if (responseWhen.Mark is not null)
            {
                infoTable.AddRow(Markup.Escape(whenStrings.GetString("Dialogue_Cli_NewGame")),
                    Markup.Escape($"{responseWhen.MarkText}. {responseWhen.Reason}"));
            }

            if (fragmentRows.TryGetValue(info.FormId, out var scriptRows))
            {
                foreach (var (label, value) in scriptRows)
                {
                    infoTable.AddRow(Markup.Escape(label), Markup.Escape(value));
                }
            }

            if (info.PreviousInfo is > 0)
            {
                infoTable.AddRow("Previous INFO", $"0x{info.PreviousInfo:X8}");
            }

            if (info.LinkToTopics.Count > 0)
            {
                infoTable.AddRow("Link-To Topics (TCLT)",
                    string.Join(", ", info.LinkToTopics.Select(id => $"0x{id:X8}")));
            }

            if (info.LinkFromTopics.Count > 0)
            {
                infoTable.AddRow("Link-From Topics (TCLF)",
                    string.Join(", ", info.LinkFromTopics.Select(id => $"0x{id:X8}")));
            }

            if (info.AddTopics.Count > 0)
            {
                infoTable.AddRow("Add Topics (NAME)",
                    string.Join(", ", info.AddTopics.Select(id => $"0x{id:X8}")));
            }

            if (info.FollowUpInfos.Count > 0)
            {
                infoTable.AddRow("Follow-Up INFOs (runtime)",
                    string.Join(", ", info.FollowUpInfos.Select(id => $"0x{id:X8}")));
            }

            if (info.Difficulty > 0)
            {
                infoTable.AddRow("Difficulty", $"{info.Difficulty}");
            }

            AnsiConsole.Write(infoTable);
            AnsiConsole.WriteLine();
        }

        return 0;
    }

    /// <summary>
    ///     A topic of Oblivion, Skyrim, Fallout 4 or Fallout 76 with the fields its own game stores, as <c>show</c>
    ///     prints it, without the list of INFO records that <c>dialogue topic</c> prints in full below it. Null for the
    ///     games <see cref="BuildTopicTable" /> describes: Fallout 3 and New Vegas, whose fields the table holds, and
    ///     Starfield, whose subtype it adds.
    /// </summary>
    /// <param name="records">The loaded records, their file still open: the topic is decoded here.</param>
    /// <param name="topicFormId">The topic's FormID.</param>
    internal static RecordDetailModel? BuildTopicModel(RecordCollection records, uint topicFormId)
    {
        if (records.Game == BethesdaGame.Starfield || RecordProfiles.Get("DIAL") is not { } profile)
        {
            return null;
        }

        var record = records.GenericRecords.FirstOrDefault(candidate =>
            candidate.FormId == topicFormId && candidate.RecordType == "DIAL" && candidate.Tes3 is null);
        if (record?.DecodedTree is not { Count: > 0 } tree)
        {
            return null;
        }

        var model = profile.Build(record.FormId, record.EditorId, record.FullName, tree, records.Game,
            records.CreateResolver(), records);
        return model with
        {
            Sections = [.. model.Sections.Where(section => section.Title != RecordDetailBuilders.TopicInfoSectionTitle)]
        };
    }

    /// <summary>
    ///     The topic table of <c>dialogue topic</c>. Every stored text (EditorID, Display Name, the speaker and quest
    ///     names) and the Flags cell are literal (<see cref="DialogueCliMarkup" />): a stored "[" prints as itself
    ///     instead of ending the command. Bracket-free text prints as before.
    /// </summary>
    /// <param name="topic">The topic.</param>
    /// <param name="formIdMap">Names by FormID for the speaker and quest cells.</param>
    /// <returns>The table, its rows in the command's order.</returns>
    internal static Table BuildTopicTable(DialogTopicRecord topic, Dictionary<uint, string> formIdMap)
    {
        var detailTable = new Table().Border(TableBorder.Rounded).HideHeaders();
        detailTable.AddColumn("Property");
        detailTable.AddColumn("Value");

        detailTable.AddRow("FormID", $"0x{topic.FormId:X8}");
        detailTable.AddRow("EditorID", DialogueCliMarkup.Literal(topic.EditorId ?? "(none)"));
        detailTable.AddRow("Display Name", DialogueCliMarkup.Literal(topic.FullName ?? "(none)"));
        detailTable.AddRow("Type", DialogueCliMarkup.Literal(topic.TopicTypeName));
        detailTable.AddRow("Flags", DialogueCliMarkup.TopicFlags(topic));
        if (topic.StarfieldSubtype is { } subtype)
        {
            detailTable.AddRow("Subtype (DATA)", subtype.ToString(CultureInfo.InvariantCulture));
            if (topic.Subtype4CC is { } signature)
            {
                detailTable.AddRow("Subtype (SNAM)", DialogueCliMarkup.Literal(signature));
            }
        }
        detailTable.AddRow("Speaker",
            topic.SpeakerFormId is > 0 ? FormRefCell(topic.SpeakerFormId.Value, formIdMap) : "(none)");
        detailTable.AddRow("Quest",
            topic.QuestFormId is > 0 ? FormRefCell(topic.QuestFormId.Value, formIdMap) : "(none)");
        detailTable.AddRow("Priority", $"{topic.Priority:F1}");
        detailTable.AddRow("Response Count", $"{topic.ResponseCount}");
        detailTable.AddRow("Offset", $"0x{topic.Offset:X}");
        detailTable.AddRow("Endianness", topic.IsBigEndian ? "Big-Endian (Xbox 360)" : "Little-Endian (PC)");
        return detailTable;
    }

    /// <summary>
    ///     An INFO's record rows in <c>dialogue topic</c>, before its When, script and link rows: FormID, EditorID,
    ///     speaker, prompt, flags and each response with its emotion and sound. Record text is literal
    ///     (<see cref="DialogueCliMarkup" />), so a prompt such as "[Speech 30] ..." prints with its brackets.
    /// </summary>
    /// <param name="infoTable">The INFO's table, its two columns added.</param>
    /// <param name="info">The INFO.</param>
    /// <param name="game">The game whose stored flag words are printed.</param>
    /// <param name="formIdMap">Names by FormID for the speaker and sound cells.</param>
    internal static void AddInfoRecordRows(Table infoTable, DialogueRecord info, BethesdaGame game,
        Dictionary<uint, string> formIdMap, IReadOnlyDictionary<uint, DialogueRecord>? sharedTargets = null)
    {
        infoTable.AddRow("FormID", $"0x{info.FormId:X8}");
        infoTable.AddRow("EditorID", DialogueCliMarkup.Literal(info.EditorId ?? "(none)"));

        if (info.SpeakerFormId is > 0)
        {
            infoTable.AddRow(info.SpeakerIsVoiceType ? "Speaker Voice Type" : "Speaker",
                FormRefCell(info.SpeakerFormId.Value, formIdMap));
        }

        if (!string.IsNullOrEmpty(info.PromptText))
        {
            infoTable.AddRow("Prompt", DialogueCliMarkup.Literal(info.PromptText));
        }

        if (FlagWords(info, game) is { Count: > 0 } flagWords)
        {
            infoTable.AddRow("Flags", Markup.Escape(string.Join(", ", flagWords)));
        }

        if (info.SharedInfoFormId is > 0)
        {
            infoTable.AddRow("Shared INFO (DNAM)", $"0x{info.SharedInfoFormId.Value:X8}");
        }

        if (game == BethesdaGame.Starfield)
        {
            if (info.Starfield is { } native)
            {
                foreach (var row in DialogueRecordDetailBuilder.StarfieldInfoRows(native))
                {
                    infoTable.AddRow(row.Label, DialogueCliMarkup.Literal(row.Value));
                }
            }

            var responses = StarfieldSharedResponses.For(info, sharedTargets);
            for (var i = 0; i < responses.Count; i++)
            {
                var response = responses[i];
                infoTable.AddRow($"Response #{i + 1}", DialogueCliMarkup.Literal(response.Text ?? "(empty)"));
                foreach (var row in DialogueRecordDetailBuilder.StarfieldResponseRows(response,
                             id => formIdMap.GetValueOrDefault(id, "?")))
                {
                    infoTable.AddRow(row.Label, DialogueCliMarkup.Literal(row.Value));
                }
            }
            return;
        }

        foreach (var resp in info.Responses)
        {
            var emotionStr = resp.EmotionType != 0
                ? $" [dim](Emotion: {resp.EmotionName}, Value: {resp.EmotionValue})[/]"
                : "";
            var soundStr = resp.SoundFormId is > 0
                ? $" [dim](Sound: 0x{resp.SoundFormId.Value:X8} " +
                  $"{DialogueCliMarkup.Literal(formIdMap.GetValueOrDefault(resp.SoundFormId.Value, "?"))})[/]"
                : "";
            infoTable.AddRow($"Response #{resp.ResponseNumber}",
                DialogueCliMarkup.Literal(resp.Text ?? "(empty)") + emotionStr + soundStr);
        }
    }

    /// <summary>"0x0010ABCD (Name)", the name literal: the speaker, quest and INFO speaker cells.</summary>
    private static string FormRefCell(uint formId, Dictionary<uint, string> formIdMap)
    {
        return $"0x{formId:X8} ({DialogueCliMarkup.Literal(formIdMap.GetValueOrDefault(formId, "?"))})";
    }

    /// <summary>
    ///     The Papyrus fragment rows of each line of topic <paramref name="formIdStr" />, by INFO FormID, read
    ///     while the loaded file is open; a line whose bytes cannot be read gets the stated "not read here" row, and a
    ///     Partial read its "Not decoded" row. Nothing is read for a game without VMAD (Fallout 3, New Vegas,
    ///     Morrowind), so their output is unchanged.
    /// </summary>
    internal static void AddTopicFragmentRows(RecordCollection records, string formIdStr,
        Dictionary<uint, List<(string Label, string Value)>> rows)
    {
        if (records.IsTes3 || VmadLayout.For(records.Game) is null ||
            CliHelpers.ParseFormId(formIdStr) is not { } topicFormId || topicFormId == 0)
        {
            return;
        }

        var infoRecords = records.GenericRecords.Where(record => record.RecordType == "INFO").ToList();
        foreach (var info in records.Dialogues.Where(line => line.TopicFormId == topicFormId))
        {
            if (!rows.ContainsKey(info.FormId) &&
                RecordScriptData.FindByFormId(infoRecords, info.FormId, records.Game) is { } script)
            {
                rows[info.FormId] = PapyrusScriptSections.InfoRows(script.Read, CliText.Catalog);
            }
        }
    }

    #endregion
}
