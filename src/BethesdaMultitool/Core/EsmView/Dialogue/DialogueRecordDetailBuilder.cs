using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Formats.Subtitles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Builds detail row data for dialogue record and topic detail panels.
///     Pure computation — produces structured data that the UI layer renders into grids.
///     <para>
///         In <c>Core/</c> rather than <c>App/Helpers</c> precisely because it is pure: while it
///         sat under <c>App/**</c> it was excluded from the <c>net10.0</c> target framework, so
///         none of its identity/subtitle/flag/quest-variable logic could be unit-tested and the
///         only coverage was a source pin over one method's text.
///     </para>
/// </summary>
internal static class DialogueRecordDetailBuilder
{
    /// <summary>
    ///     Follows the quest name on the INFO panel's Quest row when the INFO takes its topic's quest (Skyrim,
    ///     Fallout 4, Fallout 76): our rule, not read in an executable, so the row says where the quest came from.
    /// </summary>
    internal const string TopicQuestSuffix = " (from its topic, DIAL QNAM)";

    /// <summary>
    ///     Builds the detail rows for a dialogue INFO record, including identity, subtitle enrichment,
    ///     relationships, flags, linking, response detail, and location.
    /// </summary>
    /// <param name="info">The dialogue record to describe.</param>
    /// <param name="csvSubtitle">Optional subtitle CSV entry for enrichment.</param>
    /// <param name="resolveFormName">Delegate to resolve a FormID to a display name.</param>
    /// <param name="resolveSpeakerName">Delegate to resolve a speaker FormID to a display name.</param>
    /// <param name="topicQuestFormId">
    ///     The quest the INFO takes from its topic (DialogueQuestOwnership.TopicQuestFor), shown with its source when
    ///     the INFO has no quest of its own.
    /// </param>
    /// <param name="tes3">
    ///     The Morrowind context of the displayed records: a TES3 INFO (one with <see cref="DialogueRecord.Tes3" />)
    ///     then shows its Morrowind view (<see cref="Tes3DialogueRecordViews.BuildInfo" />) instead of these rows.
    ///     A classic view row (<see cref="DialogueRecord.Classic" />: Fallout, Fallout 2, Battlespire) shows its own
    ///     rows instead (<see cref="ClassicDialogueLine.Details" />): it is a view row, with no stored fields.
    /// </param>
    public static List<DetailRow> BuildRecordDetailRows(
        DialogueRecord info,
        SubtitleEntry? csvSubtitle,
        Func<uint, string> resolveFormName,
        Func<uint?, string> resolveSpeakerName,
        string? topicEditorId = null,
        Func<uint, string>? resolveEditorId = null,
        Func<uint, uint, string?>? resolveQuestVariable = null,
        BethesdaGame game = GameProfiles.DefaultGame,
        uint? topicQuestFormId = null,
        Tes3DialogueContext? tes3 = null)
    {
        if (info.Classic is { } classic)
        {
            return classic.Details();
        }

        if (info.Tes3 is not null && tes3 is not null)
        {
            return Tes3DialogueRecordViews.Flatten(Tes3DialogueRecordViews.BuildInfo(info, tes3));
        }

        var rows = new List<DetailRow>();

        // Identity
        rows.Add(new DetailRow("FormID", $"0x{info.FormId:X8}"));
        AddIfNotEmpty(rows, "EditorID", info.EditorId);

        // Subtitle CSV enrichment
        if (csvSubtitle != null)
        {
            AddIfNotEmpty(rows, "CSV Subtitle", csvSubtitle.Text);
            AddIfNotEmpty(rows, "CSV Speaker", csvSubtitle.Speaker);
            AddIfNotEmpty(rows, "CSV Quest", csvSubtitle.Quest);
            AddIfNotEmpty(rows, "CSV VoiceType", csvSubtitle.VoiceType);
            AddIfNotEmpty(rows, "CSV Source", csvSubtitle.Source);
        }

        // Relationships (with navigable links)
        if (info.TopicFormId is > 0)
        {
            var topicDisplay = resolveFormName(info.TopicFormId.Value);
            rows.Add(new DetailRow("Topic", topicDisplay, info.TopicFormId.Value));
        }

        AddIfNotEmpty(rows, "Topic EditorID", topicEditorId);

        if (info.QuestFormId is > 0)
        {
            var questName = resolveFormName(info.QuestFormId.Value);
            rows.Add(new DetailRow("Quest", questName, info.QuestFormId.Value));
        }
        else if (topicQuestFormId is > 0)
        {
            // Ours, not read in an executable: the INFO has no quest field; its topic's DIAL QNAM is shown.
            var questName = resolveFormName(topicQuestFormId.Value);
            rows.Add(new DetailRow("Quest", $"{questName}{TopicQuestSuffix}", topicQuestFormId.Value));
        }

        // A speaker named by voice alone has the voice type's row below.
        if (info.SpeakerFormId is > 0 && !info.SpeakerIsVoiceType)
        {
            var speakerDisplay = resolveSpeakerName(info.SpeakerFormId);
            rows.Add(new DetailRow("Speaker",
                $"{speakerDisplay} (0x{info.SpeakerFormId.Value:X8})", info.SpeakerFormId.Value));
        }

        if (info.SpeakerAnimationFormId is > 0)
        {
            var animDisplay = resolveFormName(info.SpeakerAnimationFormId.Value);
            rows.Add(new DetailRow("Speaker Animation",
                $"{animDisplay} (0x{info.SpeakerAnimationFormId.Value:X8})", info.SpeakerAnimationFormId.Value));
        }

        if (info.SpeakerFactionFormId is > 0)
        {
            var factionDisplay = resolveFormName(info.SpeakerFactionFormId.Value);
            rows.Add(new DetailRow("Speaker Faction",
                $"{factionDisplay} (0x{info.SpeakerFactionFormId.Value:X8})", info.SpeakerFactionFormId.Value));
        }

        if (info.SpeakerRaceFormId is > 0)
        {
            var raceDisplay = resolveFormName(info.SpeakerRaceFormId.Value);
            rows.Add(new DetailRow("Speaker Race",
                $"{raceDisplay} (0x{info.SpeakerRaceFormId.Value:X8})", info.SpeakerRaceFormId.Value));
        }

        if (info.SpeakerVoiceTypeFormId is > 0)
        {
            var voiceDisplay = resolveFormName(info.SpeakerVoiceTypeFormId.Value);
            rows.Add(new DetailRow("Speaker Voice Type",
                $"{voiceDisplay} (0x{info.SpeakerVoiceTypeFormId.Value:X8})", info.SpeakerVoiceTypeFormId.Value));
        }

        if (info.Conditions.Count > 0)
        {
            for (var i = 0; i < info.Conditions.Count; i++)
            {
                // A condition row is in script terms (GetItemCount(FGC03Tankard) == 95): the code face (R2-1).
                var conditionRow = new DetailRow(
                    info.Conditions.Count > 1 ? $"Condition {i + 1}" : "Condition",
                    DialogueConditionDisplayFormatter.FormatCondition(
                        info.Conditions[i], resolveFormName, resolveEditorId, game))
                {
                    Code = CodeRole.Phrase
                };
                rows.Add(conditionRow);
            }

            // Condition Refs — one per line with navigable links
            var conditionRefs = CollectConditionFormRefs(info.Conditions, game);
            var refIndex = 0;
            foreach (var formId in conditionRefs)
            {
                refIndex++;
                var refLabel = conditionRefs.Count > 1 ? $"Condition Ref {refIndex}" : "Condition Ref";
                rows.Add(new DetailRow(refLabel, $"{resolveFormName(formId)} (0x{formId:X8})", formId));
            }

            // Quest Variable resolution for GetQuestVariable conditions
            if (resolveQuestVariable != null)
            {
                AddQuestVariableRows(rows, info.Conditions, resolveEditorId ?? resolveFormName,
                    resolveQuestVariable);
            }
        }

        // Flags: the ones the response stores, read per game (StoredInfoFlags), named by the one word list.
        rows.Add(new DetailRow("Info Index", info.InfoIndex.ToString()));
        var stored = StoredInfoFlags.For(info, game);
        if (stored.Flags1 != 0)
        {
            rows.Add(new DetailRow("Flags", $"0x{stored.Flags1:X2} ({string.Join(", ", stored.Flags1Words(game))})"));
        }

        if (stored.Flags2 != 0)
        {
            rows.Add(new DetailRow("Extended Flags",
                $"0x{stored.Flags2:X2} ({string.Join(", ", stored.Flags2Words(game))})"));
        }

        if (info.Difficulty > 0)
        {
            rows.Add(new DetailRow("Difficulty", info.DifficultyName));
        }

        if (info.Starfield is { } native)
        {
            rows.AddRange(StarfieldInfoRows(native));
        }

        // Linking
        if (info.PreviousInfo is > 0)
        {
            rows.Add(new DetailRow("Previous INFO", $"0x{info.PreviousInfo.Value:X8}", info.PreviousInfo.Value));
        }

        if (info.LinkToTopics.Count > 0)
        {
            rows.Add(new DetailRow("Link To Topics",
                string.Join(", ", info.LinkToTopics.Select(id => $"0x{id:X8}"))));
        }

        if (info.LinkFromTopics.Count > 0)
        {
            rows.Add(new DetailRow("Link From Topics",
                string.Join(", ", info.LinkFromTopics.Select(id => $"0x{id:X8}"))));
        }

        if (info.AddTopics.Count > 0)
        {
            rows.Add(new DetailRow("Add Topics",
                string.Join(", ", info.AddTopics.Select(id => $"0x{id:X8}"))));
        }

        if (info.FollowUpInfos.Count > 0)
        {
            rows.Add(new DetailRow("Follow-Up INFOs",
                string.Join(", ", info.FollowUpInfos.Select(id => $"0x{id:X8}"))));
        }

        if (info.ResultScripts.Count > 0)
        {
            for (var i = 0; i < info.ResultScripts.Count; i++)
            {
                var script = info.ResultScripts[i];
                string label;
                if (info.ResultScripts.Count == 1 && !script.HasNextSeparator)
                    label = "Result Script";
                else if (i == 0)
                    label = "Result Script Start";
                else
                    label = "Result Script End";
                var scriptText = script.SourceText ?? script.DecompiledText;
                if (!string.IsNullOrWhiteSpace(scriptText))
                {
                    rows.Add(new DetailRow(label, scriptText) { Code = CodeRole.Block });
                }
                else if (script.CompiledData is { Length: > 0 })
                {
                    rows.Add(new DetailRow(label, $"Compiled only ({script.CompiledData.Length} bytes)"));
                }

                for (var r = 0; r < script.ReferencedObjects.Count; r++)
                {
                    var refFormId = script.ReferencedObjects[r];
                    var refLabel = script.ReferencedObjects.Count > 1
                        ? $"{label} Ref {r + 1}"
                        : $"{label} Ref";
                    rows.Add(new DetailRow(refLabel,
                        $"{resolveFormName(refFormId)} (0x{refFormId:X8})", refFormId));
                }
            }
        }

        // Response detail
        for (var i = 0; i < info.Responses.Count; i++)
        {
            var r = info.Responses[i];
            var prefix = info.Responses.Count > 1 ? $"Response {i + 1}" : "Response";
            if (game == BethesdaGame.Starfield)
            {
                rows.AddRange(StarfieldResponseRows(r, resolveFormName, prefix + " "));
                continue;
            }

            rows.Add(new DetailRow($"{prefix} Emotion", $"{r.EmotionName} ({r.EmotionValue:+#;-#;0})"));
            rows.Add(new DetailRow($"{prefix} Number", r.ResponseNumber.ToString()));
            if (r.SoundFormId is > 0)
            {
                rows.Add(new DetailRow($"{prefix} Sound",
                    $"{resolveFormName(r.SoundFormId.Value)} (0x{r.SoundFormId.Value:X8})",
                    r.SoundFormId.Value));
            }
        }

        // Location: only when the load carries it (look 27's L5: a record whose offset the load does not carry read
        // "0x00000000"; no INFO starts a file, so 0 is never a real offset).
        if (info.Offset > 0)
        {
            rows.Add(new DetailRow("Offset", $"0x{info.Offset:X8}"));
        }

        rows.Add(new DetailRow("Endianness",
            info.IsBigEndian ? "Big-Endian (Xbox 360)" : "Little-Endian (PC)"));

        return rows;
    }

    internal static IEnumerable<DetailRow> StarfieldInfoRows(StarfieldInfoData data)
    {
        yield return new DetailRow("INFO Record Flags", $"0x{data.RecordFlags:X8}");
        if (data.Flags != 0)
        {
            yield return new DetailRow("Response Flags (ENAM)", $"0x{data.Flags:X4}");
        }
        if (data.ResetWord != 0)
        {
            yield return new DetailRow("Reset Word (ENAM)", $"0x{data.ResetWord:X4}");
        }
        if (data.GroupFormId is { } group)
        {
            yield return new DetailRow("INFO Group", $"0x{group:X8}", group);
        }
    }

    internal static IEnumerable<DetailRow> StarfieldResponseRows(DialogueResponse response,
        Func<uint, string> resolveFormName, string prefix = "")
    {
        if (response.Starfield is not { } data)
        {
            yield break;
        }
        if (data.EmotionKeywordFormId != 0)
        {
            var id = data.EmotionKeywordFormId;
            yield return new DetailRow(prefix + "Emotion Keyword", $"{resolveFormName(id)} (0x{id:X8})", id);
        }
        yield return new DetailRow(prefix + "WEM File ID", $"0x{data.WemFileId:X8}");
        yield return new DetailRow(prefix + "Emotion Out", data.EmotionOut.ToString("G9",
            System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     Builds the detail rows for a linked topic (player choice detail panel).
    /// </summary>
    /// <param name="linkedTopic">The target topic.</param>
    /// <param name="sourceInfo">The INFO record that links to this topic.</param>
    /// <param name="resolveFormName">Delegate to resolve a FormID to a display name.</param>
    public static List<DetailRow> BuildTopicDetailRows(
        TopicDialogueNode linkedTopic,
        InfoDialogueNode sourceInfo,
        Func<uint, string> resolveFormName,
        Func<uint, string>? resolveEditorId = null,
        BethesdaGame game = GameProfiles.DefaultGame)
    {
        // A classic view choice (a Fallout option or candidate, a Battlespire reply): its own rows, as its row reads it.
        if (linkedTopic.Topic?.Classic is { } classic)
        {
            return classic.ChoiceDetails(sourceInfo.Info.Classic);
        }

        // A Morrowind Choice step is a synthetic topic (ours): no stored topic rows (its FormID, a Fallout type).
        if (linkedTopic.TopicFormId >= Tes3DialogueTreeBuilder.FirstChoiceStepFormId &&
            sourceInfo.Info.Tes3 is not null)
        {
            return
            [
                new DetailRow("Choice Step",
                    "Synthetic, ours: this topic's responses whose conditions include Choice = n"),
                new DetailRow("Choice", linkedTopic.Topic?.FullName),
                new DetailRow("Topic", linkedTopic.TopicName),
                new DetailRow("Responses", $"{linkedTopic.InfoChain.Count}"),
                new DetailRow("Source INFO", $"0x{sourceInfo.Info.FormId:X8}", sourceInfo.Info.FormId)
            ];
        }

        var rows = new List<DetailRow>();

        // Topic metadata
        rows.Add(new DetailRow("Topic FormID", $"0x{linkedTopic.TopicFormId:X8}"));
        AddIfNotEmpty(rows, "Topic EditorID", linkedTopic.Topic?.EditorId);
        AddIfNotEmpty(rows, "Topic Name", linkedTopic.Topic?.FullName);
        AddIfNotEmpty(rows, "Topic Type", linkedTopic.Topic?.TopicTypeName);
        if (linkedTopic.Topic != null)
        {
            rows.Add(new DetailRow("Priority", linkedTopic.Topic.Priority.ToString("F0")));
        }

        if (linkedTopic.Topic is { JournalIndex: not 0 })
        {
            rows.Add(new DetailRow("Journal Index", linkedTopic.Topic.JournalIndex.ToString()));
        }

        rows.Add(new DetailRow("INFO Count", linkedTopic.InfoChain.Count.ToString()));
        if (linkedTopic.InfoChain.Count == 0)
        {
            rows.Add(new DetailRow("Status",
                "DIAL topic preserved; no linked INFO records were recovered."));
        }

        // Quest link
        if (linkedTopic.Topic?.QuestFormId is > 0)
        {
            var questName = resolveFormName(linkedTopic.Topic.QuestFormId.Value);
            rows.Add(new DetailRow("Quest", questName, linkedTopic.Topic.QuestFormId.Value));
        }

        // Source INFO that leads here
        rows.Add(new DetailRow("Source INFO", $"0x{sourceInfo.Info.FormId:X8}"));
        AddIfNotEmpty(rows, "Source EditorID", sourceInfo.Info.EditorId);

        // Conditions from the linked topic's INFO records
        var allConditions = linkedTopic.InfoChain
            .SelectMany(i => i.Info.Conditions)
            .ToList();
        if (allConditions.Count > 0)
        {
            for (var i = 0; i < allConditions.Count; i++)
            {
                rows.Add(new DetailRow(
                    allConditions.Count > 1 ? $"Condition {i + 1}" : "Condition",
                    DialogueConditionDisplayFormatter.FormatCondition(
                        allConditions[i], resolveFormName, resolveEditorId, game)));
            }
        }

        return rows;
    }

    /// <summary>
    ///     Builds detail rows for a DIAL topic record itself (used when no INFO records are available), its Quest row
    ///     by <see cref="TopicQuestRow" /> under the step's quest (<paramref name="stepQuest" />, null for none). A
    ///     classic view topic (Fallout, Fallout 2, Battlespire) gives its own rows as a step
    ///     (<see cref="ClassicDialogueTopic.StepDetails" />).
    /// </summary>
    public static List<DetailRow> BuildDialTopicDetailRows(
        DialogTopicRecord topic, Func<uint, string> resolveFormName, uint? stepQuest = null)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (topic.Classic is { } classic)
        {
            return classic.StepDetails();
        }

        var rows = new List<DetailRow>();
        rows.Add(new DetailRow("FormID", $"0x{topic.FormId:X8}"));
        AddIfNotEmpty(rows, "EditorID", topic.EditorId);
        AddIfNotEmpty(rows, "Full Name", topic.FullName);
        rows.Add(new DetailRow("Topic Type", topic.TopicTypeName));
        if (topic.StarfieldSubtype is { } subtype)
        {
            rows.Add(new DetailRow("Subtype (DATA)", subtype.ToString()));
            AddIfNotEmpty(rows, "Subtype (SNAM)", topic.Subtype4CC);
            if (topic.TopicFlags.HasValue)
            {
                rows.Add(new DetailRow("Flags", $"0x{topic.TopicFlags.Value:X2}"));
            }
        }

        if (TopicQuestRow(topic, stepQuest) is { } quest)
        {
            var questName = resolveFormName(quest);
            rows.Add(new DetailRow("Quest", questName, quest));
        }

        if (topic.ResponseCount > 0)
        {
            rows.Add(new DetailRow("Expected Responses", topic.ResponseCount.ToString()));
        }

        if (topic.Priority is not 0f)
        {
            rows.Add(new DetailRow("Priority", topic.Priority.ToString("F0")));
        }

        if (topic.JournalIndex != 0)
        {
            rows.Add(new DetailRow("Journal Index", topic.JournalIndex.ToString()));
        }

        AddIfNotEmpty(rows, "Dummy Prompt", topic.DummyPrompt);

        var flags = new List<string>();
        if (topic.IsRumors) flags.Add("Rumors");
        if (topic.IsTopLevel) flags.Add("TopLevel");
        if (flags.Count > 0)
        {
            rows.Add(new DetailRow("Flags", string.Join(", ", flags)));
        }

        return rows;
    }

    /// <summary>
    ///     The quest the DIAL rows' Quest row names, or null for no row. A DIAL several quests share keeps one of its
    ///     QSTIs as its quest (Fallout 3 and New Vegas the last, each QSTI also in QuestOrder; Oblivion's reader the
    ///     first, with no QuestOrder): New Vegas's GREETING names VERSewers01, the last of 209 (measured). Under a
    ///     step's quest: that quest when the topic's quests include it (QuestOrder holds it; without a QuestOrder,
    ///     the topic's one quest is it), else none. With no step quest (the NPC picker's topic rows): the topic's
    ///     quest only when it belongs to one quest (without a QuestOrder, its one stored quest, as before).
    /// </summary>
    private static uint? TopicQuestRow(DialogTopicRecord topic, uint? stepQuest)
    {
        if (stepQuest is { } quest)
        {
            var included = topic.QuestOrder.Count > 0
                ? topic.QuestOrder.Contains(quest)
                : topic.QuestFormId == quest;
            return included ? quest : null;
        }

        return topic.QuestFormId is > 0 && topic.QuestOrder.Count <= 1 ? topic.QuestFormId : null;
    }

    /// <summary>
    ///     Collects metadata tag strings for a dialogue INFO record (emotions, flags, etc.).
    /// </summary>
    public static List<string> CollectMetadataTags(DialogueRecord info)
    {
        var tags = new List<string>();

        foreach (var response in info.Responses)
        {
            if (response.EmotionType != 0) // Not Neutral
            {
                var sign = response.EmotionValue >= 0 ? "+" : "";
                tags.Add($"Emotion: {response.EmotionName} {sign}{response.EmotionValue}");
            }
        }

        if (info.IsGoodbye)
        {
            tags.Add("Goodbye");
        }

        if (info.IsSayOnce)
        {
            tags.Add("Say Once");
        }

        if (info.IsSpeechChallenge)
        {
            tags.Add($"Speech {info.DifficultyName}");
        }

        return tags;
    }

    /// <summary>
    ///     Collects unique FormID references from condition parameters and references.
    /// </summary>
    private static HashSet<uint> CollectConditionFormRefs(List<DialogueCondition> conditions, BethesdaGame game)
    {
        var refs = new HashSet<uint>();
        foreach (var cond in conditions)
        {
            if (cond.ComparisonGlobalFormId != 0)
            {
                refs.Add(cond.ComparisonGlobalFormId);
            }

            if (cond.Parameter1 != 0 && DialogueConditionDisplayFormatter.IsFormReference(cond, 0, game))
            {
                refs.Add(cond.Parameter1);
            }

            if (cond.Parameter2 != 0 && DialogueConditionDisplayFormatter.IsFormReference(cond, 1, game))
            {
                refs.Add(cond.Parameter2);
            }

            if (DialogueConditionReferencePolicy.TryGetSemanticReference(cond, game, out var reference))
            {
                refs.Add(reference);
            }
        }

        return refs;
    }

    /// <summary>
    ///     Adds "Condition Variable" rows for GetQuestVariable conditions with resolved variable names.
    /// </summary>
    private static void AddQuestVariableRows(
        List<DetailRow> rows,
        List<DialogueCondition> conditions,
        Func<uint, string> resolveEditorId,
        Func<uint, uint, string?> resolveQuestVariable)
    {
        const ushort getQuestVariableFunctionIndex = 0x004F;
        var questVarRefs = new List<(uint QuestFormId, uint VarIndex, string? VarName)>();

        foreach (var cond in conditions)
        {
            if (cond.FunctionIndex == getQuestVariableFunctionIndex && cond.Parameter1 != 0)
            {
                var varName = resolveQuestVariable(cond.Parameter1, cond.Parameter2);
                questVarRefs.Add((cond.Parameter1, cond.Parameter2, varName));
            }
        }

        for (var i = 0; i < questVarRefs.Count; i++)
        {
            var (questId, varIdx, varName) = questVarRefs[i];
            var label = questVarRefs.Count > 1 ? $"Condition Variable {i + 1}" : "Condition Variable";
            var display = varName != null
                ? $"{resolveEditorId(questId)}.{varName} (index {varIdx})"
                : $"{resolveEditorId(questId)}[{varIdx}]";
            rows.Add(new DetailRow(label, display, questId));
        }
    }

    private static void AddIfNotEmpty(List<DetailRow> rows, string label, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            rows.Add(new DetailRow(label, value));
        }
    }

    /// <summary>
    ///     A single row in a record detail panel: label, display value, and optional link target; <see cref="Code" />
    ///     says whether the value is code (a condition in script terms, a result script) and how it is drawn.
    /// </summary>
    internal readonly record struct DetailRow(string Label, string? Value, uint? LinkFormId = null)
    {
        /// <summary>Whether the value is code: a phrase in the code face, or a script's text as a code block.</summary>
        public CodeRole Code { get; init; }
    }

    /// <summary>
    ///     The rows of <paramref name="rows" /> that <paramref name="shown" /> does not hold already (the same label,
    ///     value and link): a Details section says each stored fact once (look 27's L4).
    /// </summary>
    internal static List<DetailRow> NotShown(IReadOnlyList<DetailRow> rows, IReadOnlyList<DetailRow> shown)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(shown);
        var seen = shown.ToHashSet();
        return rows.Where(row => !seen.Contains(row)).ToList();
    }

    /// <summary>
    ///     The lead rows whose label the stored rows do not hold: the response's speaker is said by its stored
    ///     "Speaker" row, so the lead row that says it again goes (look 27's L4).
    /// </summary>
    internal static List<DetailRow> LeadNotStored(IReadOnlyList<DetailRow> lead, IReadOnlyList<DetailRow> stored)
    {
        ArgumentNullException.ThrowIfNull(lead);
        ArgumentNullException.ThrowIfNull(stored);
        var labels = stored.Select(row => row.Label).ToHashSet(StringComparer.Ordinal);
        return lead.Where(row => !labels.Contains(row.Label)).ToList();
    }
}
