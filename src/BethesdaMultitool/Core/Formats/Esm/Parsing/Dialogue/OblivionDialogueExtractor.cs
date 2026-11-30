using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>
///     Builds the typed dialogue models (<see cref="DialogTopicRecord" /> / <see cref="DialogueRecord" />)
///     from Oblivion (TES4) DIAL and INFO subrecords, so the schema-driven reader can feed the shared,
///     game-agnostic <see cref="Handlers.DialogueTreeBuilder" /> and the Dialogue tab works for Oblivion.
///     Oblivion's INFO layout differs from FNV's: response text is NAM1, emotion is TRDT, and the DATA
///     flag bits sit at different positions than the <see cref="DialogueRecord" /> model's FNV layout
///     (remapped in <see cref="RemapInfoFlags" />). PC plugins are little-endian.
///     <para>
///         An INFO's result script (xEdit's TES4 "Result Script": SCHR, SCDA "Compiled result script", SCTX "Result
///         script source", then SCRO and SCRV) is read into <see cref="DialogueRecord.ResultScripts" /> as the New
///         Vegas INFO walk reads it (DialogueConditionParser), its bytecode decoded with Oblivion's own command table
///         (<see cref="DialogueResultScriptParser.BuildResultScriptsWithTable" />, as QuestStageEntryReader decodes a
///         stage's script): the SCTX text as stored, never trimmed or re-wrapped. Measured on Steam's Oblivion.esm
///         (TestOutput/matrix-plan-20261116/OB-INFO-SCRIPTS/measure): 5,718 of 19,278 INFO hold a source, 5,552 of
///         them compiled code; every SCHR agrees with its SCDA length and reference count; no INFO stores NEXT, SLSD
///         or SCVR, and SCTX never comes before SCHR or SCDA. SCHD, an older header 47 INFO store instead of SCHR (3
///         of them with a source), is not read, as the New Vegas walk does not read it.
///     </para>
///     <para>
///         <see cref="DialogueRecord.HasResultScript" /> stays false. New Vegas sets it on any SCHR (every one of its
///         23,247 INFO stores one), and 19,231 of Oblivion's 19,278 INFO store an SCHR, most of them empty; the
///         Dialogue tab's end line reads the flag ("Runs a result script; no replies stored") in place of its
///         loop-back reading, so Oblivion's conversation keeps the end lines it had. The script itself is in the
///         response's Details.
///     </para>
/// </summary>
internal sealed class OblivionDialogueExtractor : IDialogueExtractor
{
    public static readonly OblivionDialogueExtractor Instance = new();

    private OblivionDialogueExtractor()
    {
    }

    /// <summary>Builds a DIAL topic record from its raw subrecords.</summary>
    /// <remarks>Oblivion dialogue text is inline (no localized-string tables), so the context is unused.</remarks>
    public DialogTopicRecord BuildTopic(
        uint formId, string? editorId, IReadOnlyList<RawSubrecord> subs, bool isBigEndian,
        RecordParserContext context)
    {
        string? fullName = null;
        byte topicType = 0;
        uint? questFormId = null;

        foreach (var sub in subs)
        {
            switch (sub.Signature)
            {
                case "FULL":
                    fullName = ReadString(sub.Data);
                    break;
                case "DATA" when sub.Data.Length >= 1:
                    topicType = sub.Data[0];
                    break;
                case "QSTI" when sub.Data.Length >= 4 && questFormId is null:
                    questFormId = BinaryPrimitives.ReadUInt32LittleEndian(sub.Data);
                    break;
            }
        }

        return new DialogTopicRecord
        {
            FormId = formId,
            EditorId = editorId,
            FullName = fullName,
            TopicType = topicType,
            QuestFormId = questFormId is > 0 ? questFormId : null
        };
    }

    /// <inheritdoc cref="BuildTopic" />
    public DialogueRecord BuildInfo(
        uint formId, string? editorId, uint? topicFormId, ushort infoIndex,
        IReadOnlyList<RawSubrecord> subs, bool isBigEndian, RecordParserContext context)
    {
        uint? questFormId = null;
        uint? previousInfo = null;
        byte infoFlags = 0;
        var responses = new List<DialogueResponse>();
        var addTopics = new List<uint>();
        var linkToTopics = new List<uint>();
        var conditionFunctions = new List<ushort>();
        var conditions = new List<DialogueCondition>();
        uint? speakerFormId = null;
        uint? speakerFactionFormId = null;
        uint? speakerRaceFormId = null;

        // Each response is a TRDT (emotion) followed by NAM1 (text); emit on NAM1 using the last TRDT.
        var haveTrdt = false;
        uint emotionType = 0;
        var emotionValue = 0;
        byte responseNumber = 0;

        // The result script's blocks: an SCHR starts one; an SCDA, SCTX, SCRO or SCRV with no block open starts one
        // without a header. Oblivion's INFO is little-endian on PC and on the Xbox 360 master alike, its bytecode too
        // (a block's IsBigEndianBytecode stays false).
        var resultScriptBlocks = new List<DialogueResultScriptParser.DialogueResultScriptBuilder>();
        DialogueResultScriptParser.DialogueResultScriptBuilder? resultScript = null;

        foreach (var sub in subs)
        {
            switch (sub.Signature)
            {
                case "SCHR":
                    resultScript = DialogueResultScriptParser.StartSerializedResultScript(
                        resultScriptBlocks, resultScript, sub.Data, false);
                    break;
                case "SCDA":
                    resultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    DialogueResultScriptParser.AttachCompiledData(resultScript, sub.Data);
                    break;
                case "SCTX":
                    resultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    DialogueResultScriptParser.AttachSourceText(resultScript,
                        EsmStringUtils.ReadNullTermString(sub.Data));
                    break;
                case "SCRO" or "SCRV":
                    resultScript ??= DialogueResultScriptParser.StartImplicitResultScript(resultScriptBlocks);
                    if (sub.Data.Length < 4)
                    {
                        resultScript.IsAmbiguous = true;
                    }
                    else
                    {
                        // The bytecode addresses this mixed table by 1-based slot, so the stored order is kept; an SCRV
                        // (a local variable's index) carries the high-bit marker every result-script reader sets.
                        var value = BinaryPrimitives.ReadUInt32LittleEndian(sub.Data);
                        resultScript.ReferencedObjects.Add(sub.Signature == "SCRV" ? 0x80000000 | value : value);
                    }

                    break;
                case "DATA" when sub.Data.Length >= 3:
                    infoFlags = RemapInfoFlags(sub.Data[2]);
                    break;
                case "QSTI" when sub.Data.Length >= 4:
                    questFormId = BinaryPrimitives.ReadUInt32LittleEndian(sub.Data);
                    break;
                case "PNAM" when sub.Data.Length >= 4:
                    previousInfo = BinaryPrimitives.ReadUInt32LittleEndian(sub.Data);
                    break;
                case "NAME" when sub.Data.Length >= 4:
                    addTopics.Add(BinaryPrimitives.ReadUInt32LittleEndian(sub.Data));
                    break;
                case "TCLT" when sub.Data.Length >= 4:
                    linkToTopics.Add(BinaryPrimitives.ReadUInt32LittleEndian(sub.Data));
                    break;
                case "TRDT" when sub.Data.Length >= 16:
                    emotionType = BinaryPrimitives.ReadUInt32LittleEndian(sub.Data);
                    emotionValue = BinaryPrimitives.ReadInt32LittleEndian(sub.Data.AsSpan(4));
                    responseNumber = sub.Data[12];
                    haveTrdt = true;
                    break;
                case "NAM1":
                    responses.Add(new DialogueResponse
                    {
                        Text = ReadString(sub.Data),
                        EmotionType = haveTrdt ? emotionType : 0,
                        EmotionValue = haveTrdt ? emotionValue : 0,
                        ResponseNumber = haveTrdt ? responseNumber : (byte)0
                    });
                    haveTrdt = false;
                    break;
                // 20 OR 24 — see ParseCondition. Retail Oblivion.esm is entirely 24, and pinning
                // this at 20 meant the case never matched on the shipping game: no condition was
                // ever parsed, so no INFO attributed a speaker.
                case "CTDA" when sub.Data.Length is 20 or 24:
                    ParseCondition(sub.Data, conditions, conditionFunctions,
                        ref speakerFormId, ref speakerFactionFormId, ref speakerRaceFormId);
                    break;
            }
        }

        return new DialogueRecord
        {
            FormId = formId,
            EditorId = editorId,
            TopicFormId = topicFormId,
            QuestFormId = questFormId is > 0 ? questFormId : null,
            PreviousInfo = previousInfo is > 0 ? previousInfo : null,
            InfoFlags = infoFlags,
            InfoIndex = infoIndex,
            Responses = responses,
            AddTopics = addTopics,
            LinkToTopics = linkToTopics,
            ConditionFunctions = conditionFunctions,
            Conditions = conditions,
            SpeakerFormId = speakerFormId,
            SpeakerFactionFormId = speakerFactionFormId,
            SpeakerRaceFormId = speakerRaceFormId,
            ResultScripts = BuildResultScripts(resultScriptBlocks, editorId, formId, context)
        };
    }

    /// <summary>
    ///     The INFO's result scripts, each block with content kept (an SCHR declaring nothing, as 13,516 Steam INFO
    ///     store, gives none), the bytecode decoded with Oblivion's own command table. The decompiled text names
    ///     referenced forms through the context (<see cref="RecordParserContext.ResolveFormName" />) as the INFO is
    ///     read; no other script's variables are resolved, since the schema parse reads no script record's variables.
    ///     Where the plugin stores a source, the views show it, not this text.
    /// </summary>
    private static List<DialogueResultScript> BuildResultScripts(
        List<DialogueResultScriptParser.DialogueResultScriptBuilder> blocks, string? editorId, uint formId,
        RecordParserContext context)
    {
        return DialogueResultScriptParser.BuildResultScriptsWithTable(
            blocks, editorId, formId, context.ResolveFormName,
            isDmpDerived: context.MinidumpInfo is not null,
            externalVariables: null,
            scriptGame: BethesdaGame.Oblivion);
    }

    /// <summary>
    ///     Parses one Oblivion CTDA condition and, when it positively asserts the speaker's identity,
    ///     records the FormID. Oblivion CTDA layout (xEdit <c>wbConditionMembers</c>, little-endian):
    ///     Type@0 (1) + unused (3) + Comparison Value@4 (float, or a GLOB FormID when Type bit 2 is set) +
    ///     Function@8 (u16) + unused (2) + Parameter #1@12 (4) + Parameter #2@16 (4). Oblivion has no
    ///     optional TES4-family Run On/Reference tail, so a positive numeric condition asserts the subject directly.
    ///     These particular predicate indices also match FNV's; the two complete tables do not:
    ///     GetIsRace=0x45, GetInFaction=0x47, GetIsID=0x48 (Oblivion has no GetIsVoiceType).
    ///     <para>
    ///         ⚠ <b>The body is 24 bytes, not 20.</b> The 20-byte form is the pre-1.1 layout (and the
    ///         older <c>CTDT</c> subrecord); patched Oblivion appends 4 unused bytes. Measured on
    ///         retail Oblivion.esm: 20,000 of 20,000 sampled CTDA bodies are 24 bytes and not one is
    ///         20. Everything this method reads lives in the first 20, so both widths decode
    ///         identically — but the caller must admit both, or the shipping game parses no
    ///         conditions at all.
    ///     </para>
    /// </summary>
    private static void ParseCondition(
        byte[] data,
        List<DialogueCondition> conditions,
        List<ushort> conditionFunctions,
        ref uint? speaker,
        ref uint? faction,
        ref uint? race)
    {
        if (!CtdaParser.TryDecode(data, false, out var condition, out _))
        {
            return;
        }

        var typeByte = condition.Type;
        var usesGlobal = (typeByte & 0x04) != 0;
        var comparisonValue = condition.ComparisonValue;
        var functionIndex = condition.FunctionIndex;
        var param1 = condition.Parameter1;

        conditionFunctions.Add(functionIndex);
        conditions.Add(condition);

        // "Speaker is X" reads as the function equalling true (== / >= ~1) or not-false (!= / > ~0).
        // A GLOB comparison cannot be evaluated statically and therefore cannot establish a speaker.
        var compOp = (typeByte >> 5) & 0x7;
        var isPositive = !usesGlobal &&
                         ((compOp is 0 or 3 && comparisonValue >= 0.99f) ||
                          (compOp is 1 or 2 && comparisonValue < 0.01f));
        if (!isPositive || param1 == 0)
        {
            return;
        }

        switch (functionIndex)
        {
            case 0x48: // GetIsID
                speaker ??= param1;
                break;
            case 0x47: // GetInFaction
                faction ??= param1;
                break;
            case 0x45: // GetIsRace
                race ??= param1;
                break;
        }
    }

    /// <summary>
    ///     Remaps Oblivion INFO DATA flag bits onto the <see cref="DialogueRecord" /> model's FNV bit
    ///     layout so its computed properties (IsGoodbye/IsSayOnce/...) read correctly. Oblivion bits:
    ///     Goodbye(0x01) Random(0x02) SayOnce(0x04) RunImmediately(0x08) InfoRefusal(0x10) RandomEnd(0x20)
    ///     RunForRumors(0x40).
    /// </summary>
    private static byte RemapInfoFlags(byte oblivion)
    {
        byte flags = 0;
        if ((oblivion & 0x01) != 0) flags |= 0x01; // Goodbye
        if ((oblivion & 0x02) != 0) flags |= 0x02; // Random
        if ((oblivion & 0x04) != 0) flags |= DialogueRecord.SayOnceFlag;
        if ((oblivion & 0x08) != 0) flags |= DialogueRecord.RunImmediatelyFlag;
        if ((oblivion & 0x10) != 0) flags |= DialogueRecord.InfoRefusalFlag;
        if ((oblivion & 0x20) != 0) flags |= DialogueRecord.RandomEndFlag;
        if ((oblivion & 0x40) != 0) flags |= DialogueRecord.RunForRumorsFlag;
        return flags;
    }

    private static string? ReadString(byte[] data)
    {
        return data.Length == 0 ? null : EsmStringUtils.ReadNullTermString(data);
    }
}
