using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue scene &lt;plugin&gt; &lt;scene&gt;</c>: one Fallout 4 scene as text lines, its phases in index order
///     (Fallout 4 rule 3), under each the actions that start in it, and each Player Dialogue action's four options in
///     slot order (rule 8): the slot word, the button text (rule 31), the player's line, the NPC's answer, and where
///     the answer leads (rules 13 and 32, and the stored flag 0x40). Every male and female pair is printed as both
///     versions, labelled [M] and [F] from the INFO's GetIsSex condition on the player as stored: the command decides
///     no condition (every condition is Unknown until TESCondition::IsTrue is read for Fallout 4).
///     <para>
///         Plain lines, not a bordered table, so a line is the same at every console width and a test can pin it.
///         Starfield lists its stored aliases, phase ranges, topics and variable player choices. Fallout 76 lists its
///         choices with the player's words, the NPC's line and the scene each starts, as stored: its program is not
///         read, so none of Fallout 4's rules is applied to it.
///     </para>
///     <para>
///         Not read, and printed as such: the order of actions that start in one phase ("At the same time; order not
///         read."), what the game does when a line with flag 0x40 is spoken, whether the speaker is Optional in a scene
///         when rule 13's exception could hold. Which INFO of a slot the game says is not decided: every INFO of the
///         slot topic is listed in stored order.
///     </para>
/// </summary>
internal static class DialogueSceneCommand
{
    /// <summary>The line an answer whose INFO stores flag 0x40 gets in place of "then phase n".</summary>
    internal const string EndsRunningSceneLine =
        "Ends the running scene (the line's flag; what the game does then is not read)";

    /// <summary>
    ///     The line under a phase heading when two or more speaking actions start in that phase (rule 7).
    /// </summary>
    internal const string SameTimeLine = "At the same time; order not read.";

    private const ushort GetIsSexFunction = 70;
    private const uint PlayerReference = 0x14;
    private static readonly string[] SlotWords = ["Positive", "Negative", "Neutral", "Question"];

    /// <summary>Creates the <c>scene</c> subcommand of <c>dialogue</c>.</summary>
    /// <returns>The command.</returns>
    internal static Command Create()
    {
        var command = new Command("scene", CliText.Get("Cli_DialogueSceneCommand_Create_command_Help"));
        var input = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_DialogueSceneCommand_Create_input_Help")
        };
        var scene = new Argument<string>("scene")
        {
            Description = CliText.Get("Cli_DialogueSceneCommand_Create_scene_Help")
        };
        command.Arguments.Add(input);
        command.Arguments.Add(scene);
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            try
            {
                var path = parseResult.GetValue(input)!;
                if (DumpRefusal(path) is { } refusal)
                {
                    await Console.Out.WriteLineAsync(refusal);
                    return 1;
                }

                var loaded = await DialogueCommand.LoadAndParseAsync(path, cancellationToken);
                if (loaded is null)
                {
                    return 1;
                }

                var lines = Lines(loaded.Value.result, parseResult.GetValue(scene)!, out var found);
                foreach (var line in lines)
                {
                    await Console.Out.WriteLineAsync(line);
                }

                return found ? 0 : 1;
            }
            catch (OperationCanceledException)
            {
                return 130;
            }
        });
        return command;
    }

    /// <summary>
    ///     The one line <c>dialogue scene</c> prints, before loading anything, for a memory dump (a .dmp file): a dump
    ///     holds no scenes here (the SCEN reader reads plugin records only); null for any other path.
    /// </summary>
    /// <param name="input">The input argument.</param>
    /// <returns>The refusal line, or null.</returns>
    internal static string? DumpRefusal(string input) =>
        Path.GetExtension(input).Equals(".dmp", StringComparison.OrdinalIgnoreCase)
            ? CliText.Get("Cli_DialogueSceneCommand_Dump")
            : null;

    /// <summary>
    ///     The lines <c>dialogue scene</c> prints for <paramref name="sceneArgument" /> (a hex FormID, else an editor
    ///     ID, case-insensitive): the scene, or one refusal line for another game, or one not-found line.
    /// </summary>
    /// <param name="records">The loaded plugin.</param>
    /// <param name="sceneArgument">The scene's FormID or editor ID.</param>
    /// <param name="found">Whether a scene was found and printed.</param>
    /// <returns>The lines, in order.</returns>
    internal static IReadOnlyList<string> Lines(RecordCollection records, string sceneArgument, out bool found)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(sceneArgument);
        found = false;
        if (records.Game is not (BethesdaGame.Fallout4 or BethesdaGame.Fallout76 or BethesdaGame.Starfield))
        {
            return
            [
                records.Game == BethesdaGame.Unknown
                    ? CliText.Get("Cli_DialogueSceneCommand_NotAPlugin")
                    : CliText.Format("Cli_DialogueSceneCommand_OtherGame",
                        CliText.Get(GameSourceText.GameKey(records.Game)))
            ];
        }

        var table = new SceneTable(records);
        var scene = table.Find(sceneArgument);
        if (scene is null)
        {
            return [CliText.Format("Cli_DialogueSceneCommand_NotFound", sceneArgument)];
        }

        found = true;
        return table.Lines(scene);
    }

    /// <summary>The loaded plugin's lookups and the line rules of one scene.</summary>
    private sealed class SceneTable
    {
        private readonly Dictionary<uint, DialogueRecord> _infos = [];
        private readonly Dictionary<uint, List<DialogueRecord>> _infosByTopic = [];
        private readonly RecordCollection _records;
        private readonly Dictionary<uint, SceneRecord> _scenes = [];
        private readonly Dictionary<uint, DialogTopicRecord> _topics = [];
        private readonly ScriptFunctionSet _functions;

        internal SceneTable(RecordCollection records)
        {
            _records = records;
            _functions = ScriptFunctionTables.For(records.Game);
            foreach (var info in records.Dialogues)
            {
                _infos.TryAdd(info.FormId, info);
            }

            foreach (var topic in records.DialogTopics)
            {
                _topics.TryAdd(topic.FormId, topic);
            }

            foreach (var group in records.Dialogues.Where(info => info.TopicFormId is > 0)
                         .GroupBy(info => info.TopicFormId!.Value))
            {
                var infos = group.ToList();
                var order = records.Game == BethesdaGame.Starfield
                    ? _topics.GetValueOrDefault(group.Key)?.StarfieldInfoOrder
                    : null;
                DialogueInfoOrder.Sort(infos, order);

                _infosByTopic[group.Key] = infos;
            }

            foreach (var scene in records.Scenes)
            {
                _scenes.TryAdd(scene.FormId, scene);
            }
        }

        internal SceneRecord? Find(string argument)
        {
            if (CliHelpers.ParseFormId(argument) is { } formId && _scenes.TryGetValue(formId, out var byId))
            {
                return byId;
            }

            return _records.Scenes.FirstOrDefault(scene =>
                string.Equals(scene.EditorId, argument.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        internal List<string> Lines(SceneRecord scene)
        {
            var header = $"SCEN {scene.FormId:X8} {scene.EditorId ?? "(no editor ID)"}";
            if (scene.QuestFormId is { } quest)
            {
                var questName = _records.FormIdToEditorId.GetValueOrDefault(quest) ?? "(no editor ID)";
                header += $"  quest {quest:X8} {questName}";
            }

            header += $"  FNAM 0x{scene.Flags:X}";
            var lines = new List<string> { header };
            foreach (var actor in scene.Actors)
            {
                lines.Add($"Actor alias {actor.AliasId} {actor.AliasName}  LNAM {actor.Flags:X}  DNAM {actor.BehaviourFlags:X}");
            }

            foreach (var phase in scene.Phases)
            {
                var heading = _records.Game == BethesdaGame.Fallout4 && phase.IsWalkAway
                    ? $"If the player walks away (phase {phase.Index})"
                    : $"Phase {phase.Index}";
                if (phase.Name is { Length: > 0 } name)
                {
                    heading += "  " + name;
                }

                lines.Add(heading);
                if (phase.StartConditions.Count > 0)
                {
                    lines.Add("  only if " + ConditionsText(phase.StartConditions));
                }

                if (phase.CompletionConditions.Count > 0)
                {
                    lines.Add("  ends when " + ConditionsText(phase.CompletionConditions));
                }

                var starting = scene.Actions.Where(action => (action.StartPhase ?? 0) == (uint)phase.Index).ToList();
                if (_records.Game == BethesdaGame.Fallout4 && starting.Count(IsSpeaking) >= 2)
                {
                    lines.Add("  " + SameTimeLine);
                }

                foreach (var action in starting)
                {
                    lines.AddRange(ActionLines(scene, action));
                }
            }

            var past = scene.Actions.Where(action => (action.StartPhase ?? 0) >= (uint)scene.Phases.Count).ToList();
            if (past.Count > 0)
            {
                lines.Add("Actions that start past the last phase");
                foreach (var action in past)
                {
                    lines.AddRange(ActionLines(scene, action));
                }
            }

            return lines;
        }

        private static bool IsSpeaking(SceneAction action) => action.Type is SceneActionType.Dialogue or
            SceneActionType.PlayerDialogue or SceneActionType.NpcResponse;

        private static string Speaker(SceneAction action)
        {
            if (action.AliasId is not { } alias || alias < 0)
            {
                return "(no actor)";
            }

            return action.AliasName ?? $"(alias {alias})";
        }

        private static string Span(SceneAction action)
        {
            var start = action.StartPhase ?? 0;
            var end = action.EndPhase ?? start;
            return end != start ? $", phases {start}..{end}" : "";
        }

        private static string NextPhaseText(SceneRecord scene, uint after)
        {
            var limit = Math.Min(scene.Phases.Count, (long)after + 1000);
            for (var index = (long)after + 1; index < limit; index++)
            {
                if (!scene.Phases[(int)index].IsWalkAway)
                {
                    return $"phase {index}";
                }
            }

            return "the scene's end";
        }

        private static string Number(float value)
        {
            var text = ((double)value).ToString("F6", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
            return text is "-0" or "" ? "0" : text;
        }

        private List<string> StarfieldActionLines(SceneAction action)
        {
            var lines = new List<string>
            {
                $"  Action {action.StoredIndex} {action.Type} ({action.StoredType}), alias {action.AliasId} {action.AliasName}, phases {action.StartPhase}..{action.EndPhase}"
            };
            if (action.TopicFormId is { } topic)
            {
                AppendStarfieldTopic(lines, "Topic", topic);
            }

            for (var index = 0; index < action.StarfieldChoices.Count; index++)
            {
                var choice = action.StarfieldChoices[index];
                lines.Add($"    Choice {index + 1}");
                AppendStarfieldTopic(lines, "Player", choice.PlayerTopicFormId);
                AppendStarfieldTopic(lines, "NPC", choice.NpcTopicFormId);
                if (choice.PlayerSubtypeFormId is { } playerSubtype)
                {
                    lines.Add($"      Player subtype {playerSubtype:X8}");
                }

                if (choice.NpcSubtypeFormId is { } npcSubtype)
                {
                    lines.Add($"      NPC subtype {npcSubtype:X8}");
                }

                if (choice.StartSceneFormId is { } target)
                {
                    var phase = choice.PhaseIndex is { } number ? $"  phase {number}" : "";
                    var name = string.IsNullOrEmpty(choice.PhaseName) ? "" : $"  {choice.PhaseName}";
                    lines.Add($"      Linked scene {SceneName(target)}{phase}{name}");
                }
            }

            foreach (var linked in action.StartSceneFormIds)
            {
                lines.Add($"    Linked scene {SceneName(linked)}");
            }

            return lines;
        }

        private void AppendStarfieldTopic(List<string> lines, string role, uint? topic)
        {
            if (topic is not { } id)
            {
                lines.Add($"      {role} (no topic)");
                return;
            }

            var model = _topics.GetValueOrDefault(id);
            lines.Add($"      {role} {id:X8} {model?.FullName ?? model?.EditorId}");
            foreach (var info in TopicInfos(id))
            {
                var (words, source) = Words(info, 0);
                lines.Add($"        INFO {info.FormId:X8} {words}{source}");
                if (info.PromptText is { Length: > 0 } prompt)
                {
                    lines.Add($"          Prompt {prompt}");
                }

                if (info.Conditions.Count > 0)
                {
                    lines.Add($"          Conditions {ConditionsText(info.Conditions)}");
                }
            }
        }

        private List<string> ActionLines(SceneRecord scene, SceneAction action)
        {
            if (_records.Game == BethesdaGame.Starfield)
            {
                return StarfieldActionLines(action);
            }

            if (_records.Game == BethesdaGame.Fallout76 && Fallout76ActionLines(scene, action) is { } spoken)
            {
                return spoken;
            }

            var end = action.EndPhase ?? action.StartPhase ?? 0;
            var next = NextPhaseText(scene, end);
            switch (action.Type)
            {
                case SceneActionType.Dialogue:
                    {
                        var head = "  Dialogue, " + Speaker(action) + Span(action);
                        if (action.TopicFormId is not { } topic)
                        {
                            return [head + ": (no topic)"];
                        }

                        if (TopicInfos(topic).Count == 0)
                        {
                            return [head + ": (no line)"];
                        }

                        var body = AnswerLines(scene, action, topic, "    ", null);
                        if (body.Count == 1)
                        {
                            return [head + ": " + body[0].Trim()];
                        }

                        return [head, .. body];
                    }
                case SceneActionType.PlayerDialogue:
                    return PlayerDialogueLines(scene, action, next);
                case SceneActionType.NpcResponse:
                    {
                        var lines = new List<string> { "  NPC Response, " + Speaker(action) + Span(action) };
                        var topics = action.NpcTopicFormIds.Any(topic => topic != 0)
                            ? action.NpcTopicFormIds
                            : action.PlayerTopicFormIds;
                        for (var slot = 0; slot < SlotWords.Length; slot++)
                        {
                            lines.Add("    " + SlotWords[slot]);
                            lines.AddRange(AnswerLines(scene, action, Slot(topics, slot), "      ", null));
                        }

                        return lines;
                    }
                case SceneActionType.StartScene:
                    if (action.StartSceneFormIds.Count == 0)
                    {
                        return ["  Start Scene: (no scene)"];
                    }

                    return [.. action.StartSceneFormIds.Select(started => "  Start Scene: " + SceneName(started))];
                case SceneActionType.Package:
                    return ["  Package, " + Speaker(action) + Span(action)];
                case SceneActionType.Timer:
                    return ["  Timer" + Span(action)];
                case SceneActionType.Radio:
                    return ["  Radio, " + Speaker(action) + Span(action)];
                default:
                    return [$"  Action type {(ushort)action.Type}"];
            }
        }

        /// <summary>
        ///     A Fallout 76 action that speaks, as stored: a Dialogue or Radio action's lines, or a Player Dialogue or
        ///     NPC Response action's choices, each with what the player picks, what the NPC says to it and the scene
        ///     that starts. Null for an action of another kind.
        /// </summary>
        private List<string>? Fallout76ActionLines(SceneRecord scene, SceneAction action)
        {
            var head = $"  {(action.Type == SceneActionType.PlayerDialogue ? "Player Dialogue" : action.Type)}, " +
                       Speaker(action) + Span(action);
            if (action.Type is SceneActionType.Dialogue or SceneActionType.Radio)
            {
                if (action.TopicFormId is not { } topic)
                {
                    return [head + ": (no topic)"];
                }

                var body = TopicInfos(topic).SelectMany(info => Fallout76InfoLines("    ", scene, info, null)).ToList();
                return body.Count switch
                {
                    0 => [head + ": (no line)"],
                    1 => [head + ": " + body[0].Trim()],
                    _ => [head, .. body]
                };
            }

            if (action.Type is not (SceneActionType.PlayerDialogue or SceneActionType.NpcResponse))
            {
                return null;
            }

            var lines = new List<string> { head };
            for (var index = 0; index < action.Fallout76Choices.Count; index++)
            {
                var choice = action.Fallout76Choices[index];
                var infos = TopicInfos(choice.ChoiceTopicFormId ?? 0);
                var prompts = infos.Select(info => info.PromptText).Distinct(StringComparer.Ordinal).ToList();
                var one = prompts.Count == 1 ? prompts[0] : null;
                lines.Add($"    Choice {index + 1}" + (one is null ? "" : $"  \"{one}\"") +
                          (infos.Count == 0 ? ": (no line)" : ""));
                lines.AddRange(infos.SelectMany(info => Fallout76InfoLines("      ", scene, info, one)));
                lines.AddRange(TopicInfos(choice.ExitTopicFormId ?? 0)
                    .SelectMany(info => Fallout76InfoLines("      Exit: ", scene, info, null)));
            }

            return lines;
        }

        /// <summary>
        ///     One Fallout 76 INFO: its prompt unless the heading already says it, its conditions as stored, its words,
        ///     then the scene it starts and the stored flag 0x40.
        /// </summary>
        private IEnumerable<string> Fallout76InfoLines(string indent, SceneRecord scene, DialogueRecord info,
            string? headingPrompt)
        {
            var (words, note) = info.Fallout76?.IsGroup == true ? ("(an INFO group)", "") : Words(info, 0);
            var prompt = info.PromptText is { Length: > 0 } text && text != headingPrompt ? $"\"{text}\": " : "";
            var condition = info.Conditions.Count > 0 ? "if " + ConditionsText(info.Conditions) + ": " : "";
            yield return indent + prompt + condition + words + note;
            var under = new string(' ', indent.Length - indent.TrimStart().Length + 2);
            if (info.Fallout76 is { StartSceneFormId: { } started } data)
            {
                var target = started == scene.FormId ? "this scene again" : SceneName(started);
                yield return under + "starts " + target + Fallout76PhaseText(started, data);
            }

            if (((info.Fallout76?.Flags ?? 0) & Fallout4InfoFlags.EndRunningScene) != 0)
            {
                yield return under + "flag 0x40 is set (End Running Scene in Fallout 4; not read in Fallout 76)";
            }
        }

        /// <summary>The phase a Fallout 76 scene link names, with its index in that scene; empty without one.</summary>
        private string Fallout76PhaseText(uint started, Fallout76InfoData data)
        {
            if (data.StartScenePhaseName is not { } name)
            {
                return data.StartScenePhase is { } index ? $" at phase {index}" : "";
            }

            var phase = _scenes.GetValueOrDefault(started)?.Phases
                .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
            return phase is null ? $" at phase \"{name}\" (not in that scene)" : $" at phase {phase.Index}, \"{name}\"";
        }

        private List<string> PlayerDialogueLines(SceneRecord scene, SceneAction action, string next)
        {
            var lines = new List<string> { "  Player Dialogue, " + Speaker(action) + Span(action) };
            for (var slot = 0; slot < SlotWords.Length; slot++)
            {
                var playerTopic = Slot(action.PlayerTopicFormIds, slot);
                List<DialogueRecord> playerInfos = playerTopic == 0 ? [] : TopicInfos(playerTopic);
                var head = "    " + SlotWords[slot].PadRight(10);
                if (playerInfos.Count > 0)
                {
                    var buttons = playerInfos.Select(info => (Mark: SplitSex(info, true).Mark, Text: ButtonText(info,
                        slot))).ToList();
                    var distinct = buttons.Select(button => button.Text).Distinct(StringComparer.Ordinal).ToList();
                    head += distinct.Count == 1
                        ? $"\"{distinct[0]}\""
                        : string.Join(" / ", buttons.Select(button =>
                            (button.Mark.Length > 0 ? button.Mark + " " : "") + $"\"{button.Text}\""));
                    var levels = playerInfos.Select(info => info.Fallout4?.ChallengeLevel ?? 0)
                        .Where(level => level != 0).Distinct().ToList();
                    if (levels.Count > 0)
                    {
                        head += "  speech challenge level " +
                                string.Join(", ", levels.Select(level => level.ToString(CultureInfo.InvariantCulture)));
                    }
                }

                lines.Add(head.TrimEnd());
                if (playerTopic == 0)
                {
                    lines.Add("      You: (no topic)");
                }
                else if (playerInfos.Count == 0)
                {
                    lines.Add("      You: (no line)");
                }
                else
                {
                    lines.AddRange(playerInfos.Select(info => InfoLine("      ", info, true)));
                }

                lines.AddRange(AnswerLines(scene, action, Slot(action.NpcTopicFormIds, slot), "      ", next));
            }

            return lines;
        }

        /// <summary>
        ///     The answer topic's INFOs in stored order, each followed by where it leads; consecutive INFOs that lead
        ///     to the same place share one lead line after the last of them. No INFO: "(no answer)" (rule 32 ends only
        ///     the action), then where the scene goes when <paramref name="next" /> is given.
        /// </summary>
        private List<string> AnswerLines(SceneRecord scene, SceneAction action, uint topic, string indent,
            string? next)
        {
            List<DialogueRecord> infos = topic == 0 ? [] : TopicInfos(topic);
            if (infos.Count == 0)
            {
                return [next is null ? indent + "(no answer)" : indent + "(no answer), then " + next];
            }

            var runs = new List<(List<DialogueRecord> Members, List<string> Lead)>();
            foreach (var info in infos)
            {
                var lead = LeadLines(scene, action, info, topic, next);
                if (runs.Count > 0 && runs[^1].Lead.SequenceEqual(lead, StringComparer.Ordinal))
                {
                    runs[^1].Members.Add(info);
                }
                else
                {
                    runs.Add(([info], lead));
                }
            }

            var lines = new List<string>();
            foreach (var (members, lead) in runs)
            {
                lines.AddRange(members.Select(info => InfoLine(indent, info, false)));
                lines.AddRange(lead.Select(line => indent + line));
            }

            return lines;
        }

        /// <summary>
        ///     Where a spoken line leads (rule 13 for TSCE, the stored 0x40 named, else <paramref name="next" />): the
        ///     same scene at the action's own phase "asks again", at another phase "goes to phase n"; another scene
        ///     ends this one when the new one is not a player dialogue scene or both are (FNAM bit 5), else this one
        ///     gets the speaker's Dialogue Pause or End; when rule 13's exception could hold (the topic's category is
        ///     not 2 and this scene lacks bit 5 or has Prevent Player Exit) the Optional flag decides, which is not
        ///     read. The category is the subtype table's (rule 12): only subtype SCEN has category 2; the DIAL DATA
        ///     byte is not read for it (628 SCEN topics store 0 there).
        /// </summary>
        private List<string> LeadLines(SceneRecord scene, SceneAction action, DialogueRecord info, uint topic,
            string? next)
        {
            var lines = new List<string>();
            var data = info.Fallout4;
            if (data?.StartSceneFormId is { } started)
            {
                var here = action.StartPhase ?? 0;
                var phase = data.StartScenePhase;
                var stored = phase is { } stored0
                    ? $"TSCE {started:X8} INTV {stored0}"
                    : $"TSCE {started:X8}, no INTV: phase 0";
                if (started == scene.FormId)
                {
                    var target = phase ?? 0;
                    lines.Add(target == here ? $"asks again ({stored})" : $"goes to phase {target} ({stored})");
                }
                else
                {
                    var at = phase is { } atPhase ? $" at phase {atPhase}" : "";
                    string text;
                    if (!_scenes.TryGetValue(started, out var newScene))
                    {
                        text = "starts " + SceneName(started) + at;
                    }
                    else if (!newScene.IsPlayerDialogueScene || scene.IsPlayerDialogueScene)
                    {
                        text = "ends this scene and starts " + SceneName(started) + at;
                    }
                    else
                    {
                        text = "starts " + SceneName(started) + at +
                               "; this scene gets the speaker's Dialogue Pause or End";
                    }

                    var sceneCategory = _topics.GetValueOrDefault(topic)?.Subtype4CC == "SCEN";
                    if (!sceneCategory && (!scene.IsPlayerDialogueScene || scene.PreventsPlayerExit))
                    {
                        text += "; not if the speaker is Optional in this scene (not read)";
                    }

                    lines.Add(text);
                }
            }

            if (data is not null && Fallout4InfoFlags.EndsRunningScene(data))
            {
                lines.Add(EndsRunningSceneLine);
            }

            if (lines.Count == 0 && next is not null)
            {
                lines.Add("then " + next);
            }

            return lines;
        }

        private string InfoLine(string indent, DialogueRecord info, bool player)
        {
            var (mark, condition) = SplitSex(info, player);
            var (words, note) = Words(info, 0);
            if (info.Fallout4?.IsGroup == true)
            {
                words = "(an INFO group; its members follow)";
                note = "";
            }

            var flagWords = Fallout4InfoFlags.Words(info.Fallout4?.Flags ?? 0);
            var tail = note + (flagWords.Count > 0 ? "  (" + string.Join(", ", flagWords) + ")" : "");
            if (player)
            {
                return indent + "You" + (mark.Length > 0 ? " " + mark : "") +
                       (condition.Length > 0 ? ", if " + condition : "") + ": " + words + tail;
            }

            return indent + (mark.Length > 0 ? mark + " " : "") +
                   (condition.Length > 0 ? "if " + condition + ": " : "") + words + tail;
        }

        /// <summary>
        ///     The INFO's words: its own NAM1 texts joined by a space (with a note when it also stores DNAM), else the
        ///     words of its DNAM INFO with the "words of {id}, shared" note (depth bounded at four), else "(no text)".
        /// </summary>
        private (string Words, string Note) Words(DialogueRecord info, int depth)
        {
            var parts = info.Responses
                .Select(response => response.Text?.Trim() ?? "")
                .Where(text => text.Length > 0)
                .ToList();
            if (parts.Count > 0)
            {
                var note = info.SharedInfoFormId is { } also ? $"  (DNAM {also:X8} stored too)" : "";
                return (string.Join(" ", parts), note);
            }

            if (info.SharedInfoFormId is { } shared)
            {
                var words = "(no text)";
                if (depth < 4)
                {
                    words = _infos.TryGetValue(shared, out var source) ? Words(source, depth + 1).Words : "(missing)";
                }

                return (words, $"  (words of {shared:X8}, shared)");
            }

            return ("(no text)", "");
        }

        /// <summary>
        ///     The INFO's sex mark and its other conditions: the first GetIsSex condition on the PLAYER (as subject in
        ///     a player slot, as target elsewhere, or on PlayerRef 00000014; rule 30's roles) that names one sex gives
        ///     [M] or [F]; every other condition is printed as stored.
        /// </summary>
        private (string Mark, string Conditions) SplitSex(DialogueRecord info, bool playerIsSubject)
        {
            var mark = "";
            var rest = new List<DialogueCondition>();
            foreach (var condition in info.Conditions)
            {
                var found = mark.Length == 0 ? SexMark(condition, playerIsSubject) : null;
                if (found is not null)
                {
                    mark = found;
                }
                else
                {
                    rest.Add(condition);
                }
            }

            return (mark, ConditionsText(rest));
        }

        private static string? SexMark(DialogueCondition condition, bool playerIsSubject)
        {
            if (condition.FunctionIndex != GetIsSexFunction || condition.UsesGlobalComparison ||
                condition.Parameter1 > 1)
            {
                return null;
            }

            var onPlayer = (condition.RunOn == 0 && playerIsSubject) || (condition.RunOn == 1 && !playerIsSubject) ||
                           (condition.RunOn == 2 && condition.Reference == PlayerReference);
            if (!onPlayer)
            {
                return null;
            }

            var op = (condition.Type >> 5) & 0x7;
            bool female;
            if ((op == 0 && condition.ComparisonValue == 1f) || (op == 1 && condition.ComparisonValue == 0f))
            {
                female = condition.Parameter1 == 1;
            }
            else if ((op == 0 && condition.ComparisonValue == 0f) || (op == 1 && condition.ComparisonValue == 1f))
            {
                female = condition.Parameter1 == 0;
            }
            else
            {
                return null;
            }

            return female ? "[F]" : "[M]";
        }

        private string ConditionsText(List<DialogueCondition> conditions)
        {
            var text = "";
            for (var index = 0; index < conditions.Count; index++)
            {
                if (index > 0)
                {
                    text += conditions[index - 1].IsOr ? " OR " : " AND ";
                }

                text += ConditionText(conditions[index]);
            }

            return text;
        }

        private string ConditionText(DialogueCondition condition)
        {
            var name = _functions.GetConditionFunction(condition.FunctionIndex)?.Name ??
                       $"function {condition.FunctionIndex}";
            if (condition.Parameter2 != 0)
            {
                name += $"({Parameter(condition, 0)}, {Parameter(condition, 1)})";
            }
            else if (condition.Parameter1 != 0)
            {
                name += $"({Parameter(condition, 0)})";
            }

            var value = condition.UsesGlobalComparison
                ? $"global {condition.ComparisonGlobalFormId:X8}"
                : Number(condition.ComparisonValue);
            return $"{name} {condition.ComparisonOperator} {value}";
        }

        /// <summary>
        ///     A condition parameter as text: decimal when the condition table classifies it as a number (the
        ///     context-aware ConditionFunctionTable.TryClassifyParam the app's other condition texts use, with the
        ///     condition's type byte, Run On and parameter #1), else (a FormID, or not classified) its eight hex
        ///     digits.
        /// </summary>
        private string Parameter(DialogueCondition condition, int index)
        {
            var value = index == 0 ? condition.Parameter1 : condition.Parameter2;
            var numeric = ConditionFunctionTable.For(_records.Game).TryClassifyParam(condition.FunctionIndex,
                index, condition.Type, condition.RunOn, condition.Parameter1, out var kind) &&
                kind == ConditionParamKind.Numeric;
            return numeric ? unchecked((int)value).ToString(CultureInfo.InvariantCulture) : value.ToString("X8",
                CultureInfo.InvariantCulture);
        }

        /// <summary>Button text by rule 31: the INFO's prompt, else its group's prompt, else the slot word.</summary>
        private string ButtonText(DialogueRecord info, int slot)
        {
            if (info.PromptText is { Length: > 0 } prompt)
            {
                return prompt;
            }

            if (info.Fallout4?.GroupFormId is { } group && _infos.TryGetValue(group, out var groupInfo) &&
                groupInfo.PromptText is { Length: > 0 } groupPrompt)
            {
                return groupPrompt;
            }

            return SlotWords[slot];
        }

        private List<DialogueRecord> TopicInfos(uint topic) =>
            _infosByTopic.TryGetValue(topic, out var infos) ? infos : [];

        private string SceneName(uint formId) => _scenes.TryGetValue(formId, out var scene)
            ? $"{formId:X8} {scene.EditorId ?? "(no editor ID)"}"
            : $"{formId:X8} (not a scene of this file)";

        private static uint Slot(List<uint> topics, int slot) => slot < topics.Count ? topics[slot] : 0;
    }
}
