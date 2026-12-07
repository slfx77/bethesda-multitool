using System.Buffers;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Parses INFO records from ESM data, handling CTDA conditions, subrecord iteration,
///     and split INFO record merging (Xbox 360 splits INFO into Base + Response records).
/// </summary>
internal sealed class DialogueConditionParser(RecordParserContext context) : RecordHandlerBase(context)
{
    /// <summary>
    ///     Parse all INFO records into DialogueRecord instances.
    ///     Uses accessor-based subrecord parsing when available, otherwise falls back to scan result.
    /// </summary>
    internal List<DialogueRecord> ParseAllInfoRecords()
    {
        var infoRecords = Context.GetRecordListByType("INFO");
        var dialogues = new List<DialogueRecord>(infoRecords.Count);
        var log = Logger.Instance;

        if (Context.Accessor == null)
        {
            foreach (var record in infoRecords)
            {
                var dialogue = ParseDialogueFromScanResult(record);
                if (dialogue != null)
                {
                    dialogues.Add(dialogue);
                }
            }

            log.Info("  [Dialogue] ParseAllInfoRecords: {0} INFO records (scan-only path, no accessor)",
                infoRecords.Count);
        }
        else
        {
            var buffer = ArrayPool<byte>.Shared.Rent(8192);
            try
            {
                foreach (var record in infoRecords)
                {
                    var dialogue = ParseDialogueFromAccessor(record, buffer);
                    if (dialogue != null)
                    {
                        dialogues.Add(dialogue);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        return dialogues;
    }

    /// <summary>
    ///     Merges split INFO records that share the same FormID.
    ///     Xbox 360 splits INFO into Base (CTDA, ANAM, PNAM, TCLT, TCLF, NAME, DNAM, QSTI)
    ///     and Response (TRDT, NAM1) records. This combines them into a single DialogueRecord.
    ///     <para>
    ///         The merged record keeps the <see cref="DialogueRecord.Offset" /> of the record it started from (the
    ///         one with the most lines) and, as before, the lowest stored offset as its
    ///         <see cref="DialogueRecord.RawRecordOffset" />. When every record of the FormID was read big-endian, it
    ///         names the other stored records, every one but the header at its Offset, in
    ///         <see cref="DialogueRecord.MergedRecordOffsets" /> (with any a member had already merged), so the
    ///         load-order selection view indexes the FormID once, by the header at the INFO's own Offset
    ///         (ConsoleSplitInfo.MergedRecordOffsets; FalloutDialogueSpeakers requires the two to agree). Measured on
    ///         the Fallout 3 Xbox 360 master (22,327 INFO FormIDs) and the New Vegas Xbox 360 and PS3 masters
    ///         (23,247): every INFO is two big-endian records, the one at the lower offset in its topic's group and
    ///         holding no TRDT or NAM1, the other at the top level or in TOFT data, with the same record flags
    ///         (TestOutput/matrix-plan-20261116/CONSOLE-DIAL-SELECTION/measure); no PC master stores an INFO twice.
    ///         A little-endian INFO stored twice names nothing: the view keeps it an ambiguous winner, since no read
    ///         of that plugin gives this field-by-field merge.
    ///     </para>
    /// </summary>
    internal static List<DialogueRecord> MergeSplitInfoRecords(List<DialogueRecord> dialogues)
    {
        return dialogues
            .GroupBy(d => d.FormId)
            .Select(g =>
            {
                // Start with the record that has the most response data
                var best = g.OrderByDescending(d => d.Responses.Count)
                    .ThenByDescending(d => d.Responses.Sum(r => r.Text?.Length ?? 0))
                    .First();

                // Merge missing fields from other records with the same FormID
                foreach (var other in g)
                {
                    if (ReferenceEquals(other, best))
                    {
                        continue;
                    }

                    if (best.SpeakerFormId is null or 0 && other.SpeakerFormId is not null and not 0)
                    {
                        best = best with { SpeakerFormId = other.SpeakerFormId };
                    }

                    if (best.SpeakerFactionFormId is null or 0 && other.SpeakerFactionFormId is not null and not 0)
                    {
                        best = best with { SpeakerFactionFormId = other.SpeakerFactionFormId };
                    }

                    if (best.SpeakerRaceFormId is null or 0 && other.SpeakerRaceFormId is not null and not 0)
                    {
                        best = best with { SpeakerRaceFormId = other.SpeakerRaceFormId };
                    }

                    if (best.SpeakerVoiceTypeFormId is null or 0 && other.SpeakerVoiceTypeFormId is not null and not 0)
                    {
                        best = best with { SpeakerVoiceTypeFormId = other.SpeakerVoiceTypeFormId };
                    }

                    if (best.SpeakerAnimationFormId is null or 0 && other.SpeakerAnimationFormId is not null and not 0)
                    {
                        best = best with { SpeakerAnimationFormId = other.SpeakerAnimationFormId };
                    }

                    if (best.QuestFormId is null or 0 && other.QuestFormId is not null and not 0)
                    {
                        best = best with { QuestFormId = other.QuestFormId };
                    }

                    if (best.TopicFormId is null or 0 && other.TopicFormId is not null and not 0)
                    {
                        best = best with { TopicFormId = other.TopicFormId };
                    }

                    if (best.PreviousInfo is null or 0 && other.PreviousInfo is not null and not 0)
                    {
                        best = best with { PreviousInfo = other.PreviousInfo };
                    }

                    if (best.Difficulty == 0 && other.Difficulty != 0)
                    {
                        best = best with { Difficulty = other.Difficulty };
                    }

                    // DATA lives in one half of a split Xbox 360 INFO; the first half that carried it wins.
                    if (best.SerializedInfoData is null && other.SerializedInfoData is not null)
                    {
                        best = best with { SerializedInfoData = other.SerializedInfoData };
                    }

                    if (string.IsNullOrEmpty(best.EditorId) && !string.IsNullOrEmpty(other.EditorId))
                    {
                        best = best with { EditorId = other.EditorId };
                    }

                    if (best.LinkToTopics.Count == 0 && other.LinkToTopics.Count > 0)
                    {
                        best = best with { LinkToTopics = other.LinkToTopics };
                    }

                    if (best.LinkFromTopics.Count == 0 && other.LinkFromTopics.Count > 0)
                    {
                        best = best with { LinkFromTopics = other.LinkFromTopics };
                    }

                    if (best.AddTopics.Count == 0 && other.AddTopics.Count > 0)
                    {
                        best = best with { AddTopics = other.AddTopics };
                    }

                    if (best.FollowUpInfos.Count == 0 && other.FollowUpInfos.Count > 0)
                    {
                        best = best with { FollowUpInfos = other.FollowUpInfos };
                    }

                    if (best.Responses.Count == 0 && other.Responses.Count > 0)
                    {
                        best = best with { Responses = other.Responses };
                    }

                    if (string.IsNullOrEmpty(best.PromptText) && !string.IsNullOrEmpty(other.PromptText))
                    {
                        best = best with { PromptText = other.PromptText };
                    }

                    if (other.ConditionFunctions.Count > 0)
                    {
                        var merged = new HashSet<ushort>(best.ConditionFunctions);
                        merged.UnionWith(other.ConditionFunctions);
                        best = best with { ConditionFunctions = merged.ToList() };
                    }

                    if (other.Conditions.Count > 0)
                    {
                        best = best with
                        {
                            Conditions = best.Conditions
                                .Concat(other.Conditions)
                                .Distinct()
                                .ToList()
                        };
                    }

                    if (other.ResultScripts.Count > 0)
                    {
                        best = best with
                        {
                            ResultScripts = DialogueResultScriptParser.MergeResultScripts(
                                best.ResultScripts, other.ResultScripts),
                            HasResultScript = best.HasResultScript || other.HasResultScript
                        };
                    }
                }

                var rawRecordOffset = g
                    .Select(dialogue => dialogue.RawRecordOffset)
                    .Where(offset => offset > 0)
                    .DefaultIfEmpty(best.RawRecordOffset)
                    .Min();
                var runtimeStructOffset = g
                    .Select(dialogue => dialogue.RuntimeStructOffset)
                    .FirstOrDefault(offset => offset > 0);
                var tesFileOffset = g
                    .Select(dialogue => dialogue.TesFileOffset)
                    .FirstOrDefault(offset => offset > 0);
                var members = g.ToList();

                best = best with
                {
                    RawRecordOffset = rawRecordOffset > 0 ? rawRecordOffset : best.RawRecordOffset,
                    MergedRecordOffsets = OtherStoredOffsets(members, best.Offset),
                    RuntimeStructOffset = best.RuntimeStructOffset > 0
                        ? best.RuntimeStructOffset
                        : runtimeStructOffset,
                    TesFileOffset = best.TesFileOffset != 0
                        ? best.TesFileOffset
                        : tesFileOffset,
                    ResultScriptBlocks = ChooseResultScriptBlocks(members, best.ResultScripts.Count)
                };

                return best;
            })
            .ToList();
    }

    /// <summary>
    ///     The stored records of one FormID that the merged record does not stand for: each member's
    ///     <see cref="DialogueRecord.RawRecordOffset" /> and the offsets it had already merged, but
    ///     <paramref name="ownOffset" />, the <see cref="DialogueRecord.Offset" /> the merged record keeps (the header
    ///     the load-order selection view then indexes), each once, in file order. Named only when every member was
    ///     read big-endian (the console masters' split INFO) and the merged record has an offset: a little-endian
    ///     INFO stored twice, the duplicate xEdit reports in a PC plugin, names nothing and stays an ambiguous winner
    ///     in the view, as it was. Empty for a FormID stored once, so a record merged again keeps what it named.
    /// </summary>
    private static long[] OtherStoredOffsets(List<DialogueRecord> members, long ownOffset)
    {
        if (ownOffset <= 0 || !members.TrueForAll(dialogue => dialogue.IsBigEndian))
        {
            return [];
        }

        var offsets = members
            .SelectMany(dialogue => dialogue.MergedRecordOffsets.Prepend(dialogue.RawRecordOffset))
            .Where(offset => offset > 0 && offset != ownOffset)
            .Distinct()
            .Order()
            .ToArray();
        return offsets.Length == 0 ? [] : offsets;
    }

    /// <summary>
    ///     Picks the result-script block list that still describes the merged <see cref="DialogueRecord.ResultScripts" />.
    ///     When exactly one half carried result scripts, the merged list IS that half's list, so its blocks apply.
    ///     When two halves both did, the scripts were merged by position and no half's slot map can be proven
    ///     to describe the result, so none is kept (presenters fall back to the scripts alone). When no half
    ///     carried scripts, the first non-empty list (all empty SCHR blocks) applies unchanged.
    /// </summary>
    private static List<InfoResultScriptBlock> ChooseResultScriptBlocks(
        List<DialogueRecord> halves,
        int mergedResultScriptCount)
    {
        var contributors = halves.Where(dialogue => dialogue.ResultScripts.Count > 0).ToList();
        if (contributors.Count > 1)
        {
            return [];
        }

        var source = contributors.Count == 1
            ? contributors[0]
            : halves.FirstOrDefault(dialogue => dialogue.ResultScriptBlocks.Count > 0);
        if (source is null || source.ResultScriptBlocks.Count == 0)
        {
            return [];
        }

        var mapped = source.ResultScriptBlocks.Count(block => block.ResultScriptIndex is not null);
        return mapped == mergedResultScriptCount ? source.ResultScriptBlocks : [];
    }

    /// <summary>
    ///     Describes every serialized result-script block in record order, including the SCHR-only blocks
    ///     <see cref="DialogueResultScriptParser.BuildResultScripts" /> drops, and maps each block that carries
    ///     content to its index in the built list. The mapping mirrors the builder's own content test; if the
    ///     two ever disagree on the count, no mapping is recorded rather than a guessed one.
    /// </summary>
    private static List<InfoResultScriptBlock> DescribeResultScriptBlocks(
        List<DialogueResultScriptParser.DialogueResultScriptBuilder> blocks,
        int resultScriptCount)
    {
        if (blocks.Count == 0)
        {
            return [];
        }

        var summaries = new List<InfoResultScriptBlock>(blocks.Count);
        var nextIndex = 0;
        for (var slot = 0; slot < blocks.Count; slot++)
        {
            var block = blocks[slot];
            int? resultScriptIndex = BlockCarriesContent(block) ? nextIndex++ : null;
            summaries.Add(new InfoResultScriptBlock
            {
                Slot = slot,
                HasSchrHeader = block.HasSerializedHeader || block.HasMalformedSerializedHeader,
                DeclaredCompiledSize = block.HasSerializedHeader ? block.ExpectedCompiledSize : null,
                DeclaredReferenceCount = block.HasSerializedHeader ? block.ExpectedReferenceCount : null,
                DeclaredVariableCount = block.HasSerializedHeader ? block.ExpectedVariableCount : null,
                HasNextSeparator = block.HasNextSeparator,
                ResultScriptIndex = resultScriptIndex
            });
        }

        return nextIndex == resultScriptCount ? summaries : [];
    }

    /// <summary>
    ///     Whether <see cref="DialogueResultScriptParser.BuildResultScripts" /> keeps this block: it keeps a block
    ///     with source, bytecode, locals or references, and one it marks as an incomplete executable bundle
    ///     (an ambiguous or malformed component, or an SCHR that declares content the block does not hold).
    /// </summary>
    private static bool BlockCarriesContent(DialogueResultScriptParser.DialogueResultScriptBuilder block)
    {
        return !string.IsNullOrEmpty(block.SourceText)
               || block.CompiledData is { Length: > 0 }
               || block.Variables.Count > 0
               || block.ReferencedObjects.Count > 0
               || block.IsAmbiguous
               || block.HasMalformedSerializedHeader
               || block.SerializedLocals.IsMalformed
               || block.ExpectedCompiledSize != 0
               || block.ExpectedVariableCount != 0
               || block.ExpectedReferenceCount != 0;
    }

    private DialogueRecord? ParseDialogueFromScanResult(DetectedMainRecord record)
    {
        // Find response texts strictly within this INFO record's data bounds
        var dataStart = record.Offset + 24; // Skip main record header
        var dataEnd = dataStart + record.DataSize;
        var responseTexts = Context.ScanResult.ResponseTexts
            .Where(r => r.Offset >= dataStart && r.Offset < dataEnd)
            .ToList();

        var responses = responseTexts.Select(rt => new DialogueResponse
        {
            Text = rt.Text
        }).ToList();

        return new DialogueRecord
        {
            FormId = record.FormId,
            EditorId = Context.GetEditorId(record.FormId),
            Responses = responses,
            Offset = record.Offset,
            RawRecordOffset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    private DialogueRecord? ParseDialogueFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return ParseDialogueFromScanResult(record);
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        uint? topicFormId = null;
        uint? questFormId = null;
        uint? speakerFormId = null;
        uint? previousInfo = null;
        uint difficulty = 0;
        var hasResultScript = false;
        var responses = new List<DialogueResponse>();
        var linkToTopics = new List<uint>();
        var linkFromTopics = new List<uint>();
        var addTopics = new List<uint>();
        var followUpInfos = new List<uint>();
        string? promptText = null;
        InfoSerializedData? serializedInfoData = null;

        // CTDA condition-based speaker tracking
        uint? conditionSpeaker = null;
        uint? conditionFaction = null;
        uint? conditionRace = null;
        uint? conditionVoiceType = null;
        uint? speakerAnimationFormId = null;
        var conditionFunctions = new List<ushort>();
        var conditions = new List<DialogueCondition>();
        var conditionStrings = new ConditionStringSiblingBinder();

        // Result scripts
        var resultScriptBlocks = new List<DialogueResultScriptParser.DialogueResultScriptBuilder>();
        DialogueResultScriptParser.DialogueResultScriptBuilder? currentResultScript = null;

        // Track current response being built
        string? currentResponseText = null;
        uint currentEmotionType = 0;
        var currentEmotionValue = 0;
        byte currentResponseNumber = 0;
        uint? currentSoundFormId = null;
        uint? currentSpeakerIdle = null;
        uint? currentListenerIdle = null;
        var currentHasTrdt = false;

        void FlushCurrentResponse()
        {
            if (currentResponseText == null)
            {
                return;
            }

            responses.Add(new DialogueResponse
            {
                Text = currentResponseText,
                EmotionType = currentEmotionType,
                EmotionValue = currentEmotionValue,
                ResponseNumber = currentResponseNumber,
                SoundFormId = currentSoundFormId,
                SpeakerAnimationFormId = currentSpeakerIdle,
                ListenerAnimationFormId = currentListenerIdle
            });
            currentResponseText = null;
            currentEmotionType = 0;
            currentEmotionValue = 0;
            currentResponseNumber = 0;
            currentSoundFormId = null;
            currentSpeakerIdle = null;
            currentListenerIdle = null;
            currentHasTrdt = false;
        }

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);
            if (conditionStrings.TryConsume(sub.Signature, subData))
            {
                continue;
            }

            if (currentResultScript is not null)
            {
                currentResultScript.SerializedLocals.ObserveSubrecord(
                    sub.Signature, subData, record.IsBigEndian);
            }
            else if (sub.Signature is "SLSD" or "SCVR")
            {
                currentResultScript =
                    DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                currentResultScript.SerializedLocals.ObserveSubrecord(
                    sub.Signature, subData, record.IsBigEndian);
            }

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    if (!string.IsNullOrEmpty(editorId))
                        Context.FormIdToEditorId[record.FormId] = editorId;
                    break;
                case "QSTI" when sub.DataLength == 4:
                    questFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "DATA" when serializedInfoData is null:
                    // Four u8 fields (type, next speaker, Flags 1, Flags 2): no byte order to apply.
                    // Presentation-only; InfoFlags/InfoFlagsExt stay as they were.
                    serializedInfoData = InfoSerializedData.TryRead(subData);
                    break;
                case "NAM1":
                    FlushCurrentResponse();
                    currentResponseText = Context.ReadDialogueText(subData);
                    break;
                case "RNAM":
                    // RNAM (Prompt) is inline text on a non-localized plugin, but a 4-byte .STRINGS index on
                    // a localized one (Skyrim/FO4/FO76) — read it table-aware so the topic prompt that
                    // BackfillDialogTopicPromptText surfaces as the display name resolves instead of rendering
                    // the index bytes as mojibake.
                    promptText = Context.ReadPromptText(subData);
                    break;
                case "TRDT" when sub.DataLength is 16 or 20 or >= 24:
                    {
                        // Fallout 3 also stores the response data cut short, at 16 and at 20 bytes
                        // (SubrecordDialogueSchemas): those forms hold the response number too.
                        // Canonical FNV order is TRDT then NAM1, but some recovered blocks can
                        // present NAM1 before TRDT. If a prior response already has TRDT data,
                        // a new TRDT starts the next response; otherwise it completes the
                        // current text-only response.
                        if (currentHasTrdt)
                        {
                            FlushCurrentResponse();
                            // An incomplete preceding group may have no NAM1 to flush.
                            currentSpeakerIdle = null;
                            currentListenerIdle = null;
                        }

                        if (SubrecordSchemaView.TryRead("TRDT", null, subData, record.IsBigEndian) is { } v)
                        {
                            currentEmotionType = v.UInt32("EmotionType");
                            currentEmotionValue = v.Int32("EmotionValue");
                            currentResponseNumber = v.Byte("ResponseNumber");
                            var soundFormId = v.UInt32("Sound");
                            currentSoundFormId = soundFormId != 0 ? soundFormId : null;
                            currentHasTrdt = true;
                        }
                    }

                    break;
                case "PNAM" when sub.DataLength == 4:
                    previousInfo = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "ANAM" when sub.DataLength == 4:
                    speakerFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "SNAM" when sub.DataLength == 4:
                    speakerAnimationFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (currentHasTrdt) currentSpeakerIdle = speakerAnimationFormId is > 0 ? speakerAnimationFormId : null;
                    break;
                case "LNAM" when sub.DataLength == 4 && currentHasTrdt:
                    var listener = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    currentListenerIdle = listener != 0 ? listener : null;
                    break;
                case "TPIC" when sub.DataLength == 4:
                    topicFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "TCLT" when sub.DataLength == 4:
                {
                    var tcltFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (tcltFormId != 0)
                    {
                        linkToTopics.Add(tcltFormId);
                    }

                    break;
                }
                case "TCLF" when sub.DataLength == 4:
                {
                    var tclfFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (tclfFormId != 0)
                    {
                        linkFromTopics.Add(tclfFormId);
                    }

                    break;
                }
                case "NAME" when sub.DataLength == 4:
                {
                    var nameFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (nameFormId != 0)
                    {
                        addTopics.Add(nameFormId);
                    }

                    break;
                }
                case "TCFU" when sub.DataLength == 4:
                {
                    var followUpFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (followUpFormId != 0)
                    {
                        followUpInfos.Add(followUpFormId);
                    }

                    break;
                }
                case "DNAM" when sub.DataLength >= 4:
                    difficulty = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    if (difficulty > 10)
                    {
                        difficulty = 0;
                    }

                    break;
                case "SCHR":
                    hasResultScript = true;
                    currentResultScript = DialogueResultScriptParser.StartSerializedResultScript(
                        resultScriptBlocks, currentResultScript, subData, record.IsBigEndian);
                    break;
                case "SCTX":
                {
                    var sourceText = EsmStringUtils.ReadNullTermString(subData);
                    currentResultScript ??=
                        DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    DialogueResultScriptParser.AttachSourceText(currentResultScript, sourceText);

                    break;
                }
                case "SCDA":
                    currentResultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    DialogueResultScriptParser.AttachCompiledData(currentResultScript, subData);
                    currentResultScript.IsBigEndianBytecode = record.IsBigEndian;
                    break;
                case "SCRO":
                    currentResultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    if (sub.DataLength < 4)
                    {
                        currentResultScript.IsAmbiguous = true;
                    }
                    else
                    {
                        currentResultScript.ReferencedObjects.Add(
                            RecordParserContext.ReadFormId(subData, record.IsBigEndian));
                    }

                    break;
                case "SLSD":
                    break;
                case "SCVR":
                    break;
                case "SCRV":
                    currentResultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    if (sub.DataLength < 4)
                    {
                        currentResultScript.IsAmbiguous = true;
                    }
                    else
                    {
                        var variableIndex = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                        currentResultScript.ReferencedObjects.Add(0x80000000 | variableIndex);
                    }

                    break;
                case "NEXT":
                    currentResultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    currentResultScript.SerializedLocals.Complete();
                    currentResultScript.HasNextSeparator = true;
                    currentResultScript = null;
                    break;
                case "CTDA" when CtdaParser.IsSupportedBodyLength(sub.DataLength):
                {
                    var condition = ParseCtdaCondition(subData, record.IsBigEndian, conditionFunctions,
                        ref conditionSpeaker, ref conditionFaction, ref conditionRace, ref conditionVoiceType);
                    if (condition != null)
                    {
                        conditions.Add(condition);
                        conditionStrings.Begin(conditions);
                    }

                    break;
                }
            }
        }

        currentResultScript?.SerializedLocals.Complete();

        // Add final response if any.
        FlushCurrentResponse();

        var resultScripts = DialogueResultScriptParser.BuildResultScripts(
            resultScriptBlocks,
            editorId ?? Context.GetEditorId(record.FormId),
            record.FormId,
            Context.ResolveFormName,
            Context.MinidumpInfo is not null,
            Context.ExternalScriptVariables,
            Context.Game);
        if (resultScripts.Count > 0)
        {
            hasResultScript = true;
        }

        var resultScriptBlockSummaries = DescribeResultScriptBlocks(resultScriptBlocks, resultScripts.Count);

        return new DialogueRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            TopicFormId = topicFormId,
            QuestFormId = questFormId,
            SpeakerFormId = speakerFormId ?? conditionSpeaker,
            SpeakerFactionFormId = conditionFaction,
            SpeakerRaceFormId = conditionRace,
            SpeakerVoiceTypeFormId = conditionVoiceType,
            SpeakerAnimationFormId = speakerAnimationFormId,
            ConditionFunctions = conditionFunctions,
            Conditions = conditions,
            Responses = responses,
            PromptText = promptText,
            PreviousInfo = previousInfo,
            Difficulty = difficulty,
            LinkToTopics = linkToTopics,
            LinkFromTopics = linkFromTopics,
            AddTopics = addTopics,
            FollowUpInfos = followUpInfos,
            HasResultScript = hasResultScript,
            ResultScripts = resultScripts,
            ResultScriptBlocks = resultScriptBlockSummaries,
            SerializedInfoData = serializedInfoData,
            Offset = record.Offset,
            RawRecordOffset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse a CTDA condition subrecord, extracting speaker-related function parameters.
    /// </summary>
    internal static DialogueCondition? ParseCtdaCondition(
        Span<byte> subData,
        bool isBigEndian,
        List<ushort> conditionFunctions,
        ref uint? conditionSpeaker,
        ref uint? conditionFaction,
        ref uint? conditionRace,
        ref uint? conditionVoiceType)
    {
        if (!CtdaParser.TryDecode(subData, isBigEndian, out var condition, out _))
        {
            return null;
        }

        var functionIndex = condition.FunctionIndex;
        conditionFunctions.Add(functionIndex);

        var param1 = condition.Parameter1;
        var runOn = condition.RunOn;
        var typeByte = condition.Type;
        var usesGlobal = (typeByte & 0x04) != 0;
        var compValue = condition.ComparisonValue;

        var compOp = (typeByte >> 5) & 0x7;

        var isPositive = !usesGlobal &&
                         runOn == 0 &&
                         ((compOp is 0 or 3 && compValue >= 0.99f) ||
                          (compOp is 1 && compValue < 0.01f) ||
                          (compOp is 2 && compValue < 0.01f));

        if (isPositive)
        {
            switch (functionIndex)
            {
                case 0x48:
                    conditionSpeaker ??= param1;
                    break;
                case 0x47:
                    conditionFaction ??= param1;
                    break;
                case 0x45:
                    conditionRace ??= param1;
                    break;
                case 0x1AB:
                    conditionVoiceType ??= param1;
                    break;
            }
        }

        return condition;
    }
}
