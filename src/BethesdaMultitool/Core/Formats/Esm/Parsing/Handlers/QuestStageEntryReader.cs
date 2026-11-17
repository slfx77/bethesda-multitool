using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Reads a QUST record's stages as stored: each INDX, each of its log entries (QSDT starts one; its CTDA, with
///     their CIS1/CIS2 strings, are its conditions; CNAM is its log text) and the entry's embedded result script
///     (SCHR, SCDA, SCTX, SLSD/SCVR, SCRO/SCRV), until QOBJ or QSTA ends the stages (xEdit's Oblivion, Fallout 3
///     and New Vegas QUST definitions). Bytecode decodes with the game's own command table
///     (<see cref="ScriptGame" />). Used by the typed parse at load and by the Records view for Oblivion's schema
///     records, so both show the same rows.
/// </summary>
internal static class QuestStageEntryReader
{
    /// <summary>
    ///     The command-table game a stage's embedded script decodes with, or null when the game stores no stage
    ///     script in the QUST record (Skyrim, Fallout 4, Fallout 76 and Starfield name a Papyrus fragment in VMAD;
    ///     Morrowind has no QUST). An unknown game takes New Vegas's table, as inline INFO scripts do
    ///     (<see cref="DialogueResultScriptParser.InlineScriptGame" />).
    /// </summary>
    internal static BethesdaGame? ScriptGame(BethesdaGame game) => game switch
    {
        BethesdaGame.Oblivion => BethesdaGame.Oblivion,
        BethesdaGame.Fallout3 => BethesdaGame.Fallout3,
        BethesdaGame.FalloutNewVegas or BethesdaGame.Unknown => BethesdaGame.FalloutNewVegas,
        _ => null
    };

    /// <summary>Reads the stage entries; empty for a game <see cref="ScriptGame" /> does not read.</summary>
    internal static List<QuestStageEntry> Read(
        IReadOnlyList<RawSubrecord> subrecords,
        bool isBigEndian,
        BethesdaGame game,
        string? questEditorId,
        uint questFormId,
        Func<uint, string?> resolveFormName,
        bool isDmpDerived = false,
        ExternalScriptVariableResolver? externalVariables = null)
    {
        var entries = new List<QuestStageEntry>();
        if (ScriptGame(game) is not { } scriptGame)
        {
            return entries;
        }

        var questName = string.IsNullOrWhiteSpace(questEditorId) ? $"QUST_{questFormId:X8}" : questEditorId;
        int? stage = null;
        var ordinal = 0;
        PendingEntry? pending = null;
        var conditionStrings = new ConditionStringSiblingBinder();

        void FlushEntry()
        {
            if (pending is null)
            {
                return;
            }

            pending.Script?.SerializedLocals.Complete();
            var scripts = DialogueResultScriptParser.BuildResultScriptsWithTable(pending.Blocks,
                $"{questName}_Stage{pending.StageIndex}_Entry{pending.Ordinal}", questFormId, resolveFormName,
                isDmpDerived, externalVariables, scriptGame);
            entries.Add(new QuestStageEntry
            {
                StageIndex = pending.StageIndex,
                EntryOrdinal = pending.Ordinal,
                Flags = pending.Flags,
                LogText = pending.LogText,
                Conditions = pending.Conditions,
                ResultScripts = scripts
            });
            pending = null;
        }

        void FlushStage()
        {
            FlushEntry();
            if (stage is { } index && ordinal == 0)
            {
                entries.Add(new QuestStageEntry { StageIndex = index });
            }

            stage = null;
            ordinal = 0;
        }

        PendingEntry StartEntry(byte flags)
        {
            FlushEntry();
            ordinal++;
            return new PendingEntry(stage!.Value, ordinal, flags);
        }

        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            if (stage is not null)
            {
                // As the INFO parser does: an open script block observes every subrecord, so an SLSD not followed
                // by its SCVR is rejected; a bare SLSD/SCVR opens an implicit block.
                if (pending?.Script is { } open)
                {
                    open.SerializedLocals.ObserveSubrecord(sub.Signature, data, isBigEndian);
                }
                else if (sub.Signature is "SLSD" or "SCVR")
                {
                    var entry = pending ??= StartEntry(0);
                    entry.Script = DialogueResultScriptParser.StartImplicitResultScript(entry.Blocks);
                    entry.Script.SerializedLocals.ObserveSubrecord(sub.Signature, data, isBigEndian);
                }
            }

            // A CIS1 or CIS2 right after an entry's CTDA is that condition's string parameter (as the typed QUST
            // parse binds it); any other subrecord ends the association.
            if (conditionStrings.TryConsume(sub.Signature, data))
            {
                continue;
            }

            switch (sub.Signature)
            {
                case "INDX":
                    FlushStage();
                    if (data.Length >= 2)
                    {
                        // QUST INDX is little-endian on PC and Xbox 360 (as DialogueRecordHandler and
                        // EsmQuestScriptReader read it).
                        stage = BinaryPrimitives.ReadInt16LittleEndian(data);
                    }

                    break;
                case "QSDT" when stage is not null:
                    pending = StartEntry(data.Length >= 1 ? data[0] : (byte)0);
                    break;
                case "CTDA" when stage is not null:
                    {
                        // The entry's own conditions, decoded as the typed QUST parse and the INFO readers decode
                        // them (CtdaParser: 20, 24, 28 or 32 bytes, in the record's byte order).
                        var entry = pending ??= StartEntry(0);
                        if (CtdaParser.TryDecode(data, isBigEndian, out var condition, out _))
                        {
                            entry.Conditions.Add(condition);
                            conditionStrings.Begin(entry.Conditions);
                        }

                        break;
                    }
                case "CNAM" when stage is not null:
                    (pending ??= StartEntry(0)).LogText = EsmStringUtils.ReadNullTermString(data);
                    break;
                case "SCHR" when stage is not null:
                    {
                        var entry = pending ??= StartEntry(0);
                        entry.Script = DialogueResultScriptParser.StartSerializedResultScript(
                            entry.Blocks, entry.Script, data, isBigEndian);
                        break;
                    }
                case "SCDA" when stage is not null:
                    {
                        var entry = pending ??= StartEntry(0);
                        entry.Script ??= DialogueResultScriptParser.StartImplicitResultScript(entry.Blocks);
                        DialogueResultScriptParser.AttachCompiledData(entry.Script, data);
                        entry.Script.IsBigEndianBytecode = isBigEndian;
                        break;
                    }
                case "SCTX" when stage is not null:
                    {
                        var entry = pending ??= StartEntry(0);
                        entry.Script ??= DialogueResultScriptParser.StartImplicitResultScript(entry.Blocks);
                        DialogueResultScriptParser.AttachSourceText(
                            entry.Script, EsmStringUtils.ReadNullTermString(data));
                        break;
                    }
                case "SCRO" or "SCRV" when stage is not null:
                    {
                        var entry = pending ??= StartEntry(0);
                        entry.Script ??= DialogueResultScriptParser.StartImplicitResultScript(entry.Blocks);
                        if (data.Length < 4)
                        {
                            entry.Script.IsAmbiguous = true;
                        }
                        else
                        {
                            var value = RecordParserContext.ReadFormId(data, isBigEndian);
                            entry.Script.ReferencedObjects.Add(sub.Signature == "SCRV" ? 0x80000000 | value : value);
                        }

                        break;
                    }
                case "QOBJ" or "QSTA":
                    FlushStage();
                    break;
            }
        }

        FlushStage();
        return entries;
    }

    private sealed class PendingEntry(int stageIndex, int ordinal, byte flags)
    {
        public int StageIndex { get; } = stageIndex;
        public int Ordinal { get; } = ordinal;
        public byte Flags { get; } = flags;
        public string? LogText { get; set; }
        public List<DialogueCondition> Conditions { get; } = [];
        public List<DialogueResultScriptParser.DialogueResultScriptBuilder> Blocks { get; } = [];
        public DialogueResultScriptParser.DialogueResultScriptBuilder? Script { get; set; }
    }
}
