using System.Buffers.Binary;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name (as in
// DialogueRecordDetailBuilderTests).
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: what the plugins store that a condition reads at a new game, from Oblivion's
///     stored subrecords and from the typed Fallout 3 and New Vegas records. Synthetic records only.
/// </summary>
public sealed class LoadOrderStartFactsReaderTests
{
    /// <summary>
    ///     Oblivion's layouts: QUST DATA byte 0 and the quest's own CTDAs (those before its first INDX; the stage's
    ///     CTDA after it is not one), GLOB FLTV, NPC_ SNAM (faction, i8 rank, 3 unused), RNAM, CNAM, ACBS flags, CNTO
    ///     summed per item, a CREA without race whose ACBS bit 0x01 (Biped) is not read as female, an LVLI. Near
    ///     misses: reading the SNAM rank as a u32 (the unused bytes are 0xFF, so the rank would read 0xFFFFFF02);
    ///     taking every CTDA of the QUST (two conditions); reading a CREA's bit 0x01 as female.
    /// </summary>
    [Fact]
    public void Oblivion_subrecords_are_read()
    {
        var records = new List<(string Type, uint FormId, IReadOnlyList<RawSubrecord> Subrecords)>
        {
            ("QUST", 0x10, new[]
            {
                new RawSubrecord("DATA", [0x01, 0x32]),
                new RawSubrecord("CTDA", Ctda(0x3A, 0x35715)),
                new RawSubrecord("INDX", [0x0A, 0x00]),
                new RawSubrecord("CTDA", Ctda(0x48, 0x14))
            }),
            ("GLOB", 0x20, new[] { new RawSubrecord("FLTV", Single(3.5f)) }),
            ("NPC_", 0x30, new[]
            {
                new RawSubrecord("SNAM", [0x40, 0x00, 0x00, 0x00, 0x02, 0xFF, 0xFF, 0xFF]),
                new RawSubrecord("RNAM", UInt32(0x50)),
                new RawSubrecord("CNAM", UInt32(0x60)),
                new RawSubrecord("ACBS", UInt32(0x01)),
                new RawSubrecord("CNTO", [.. UInt32(0x70), .. UInt32(3)]),
                new RawSubrecord("CNTO", [.. UInt32(0x70), .. UInt32(2)])
            }),
            ("CREA", 0x31, new[]
            {
                new RawSubrecord("SNAM", [0x40, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF]),
                new RawSubrecord("ACBS", UInt32(0x01))
            }),
            ("LVLI", 0x80, Array.Empty<RawSubrecord>())
        };
        var facts = LoadOrderStartFactsReader.FromOblivionSubrecords(records);

        Assert.Equal(0x01, facts.QuestFlags[0x10]);
        var questCondition = Assert.Single(facts.QuestConditions[0x10]);
        Assert.Equal(0x3A, questCondition.FunctionIndex);
        Assert.Equal(0x35715u, questCondition.Parameter1);
        Assert.Equal(3.5f, facts.Globals[0x20]);
        var npc = facts.Actors[0x30];
        Assert.False(npc.IsCreature);
        Assert.True(npc.IsFemale);
        Assert.Equal(0x50u, npc.Race);
        Assert.Equal(0x60u, npc.Class);
        Assert.Null(npc.VoiceType);
        Assert.Equal(2, npc.Factions[0x40]);
        Assert.Equal(5, npc.Items[0x70]);
        Assert.Same(ActorTemplateSources.None, npc.Template);
        var creature = facts.Actors[0x31];
        Assert.True(creature.IsCreature);
        Assert.False(creature.IsFemale);
        Assert.Null(creature.Race);
        Assert.Contains(0x80u, facts.LeveledLists);
    }

    /// <summary>
    ///     A record whose subrecords cannot be read (here: no descriptor) is left out, so what it would decide stays
    ///     unknown. Near miss: reading it as an empty record (an NPC in no faction: GetInFaction decided False).
    /// </summary>
    [Fact]
    public void Unreadable_oblivion_record_is_left_out()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Oblivion,
            GenericRecords =
            [
                new GenericEsmRecord { RecordType = "QUST", FormId = 0x10 },
                new GenericEsmRecord { RecordType = "NPC_", FormId = 0x30 }
            ]
        };
        var facts = LoadOrderStartFactsReader.FromOblivion(records);
        Assert.Empty(facts.QuestFlags);
        Assert.Empty(facts.Actors);
    }

    /// <summary>
    ///     Fallout 3 and New Vegas typed records: quest flags and conditions, a global's value, an NPC that names a
    ///     template (TPLT 0x99, not in the records) with ACBS template flags 0x0000, so every group is its own (the
    ///     game copies a group only when its flag is set), ACBS flags bit 0x01 Female on the NPC and not on a creature
    ///     (Biped). Near misses: any TPLT read as hiding the facts (the old UsesTemplate); a template that is not
    ///     loaded read as Unknown though no flag asks for it; a creature's bit read as female.
    /// </summary>
    [Fact]
    public void Typed_records_are_read()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Quests = [new QuestRecord { FormId = 0x10, Flags = 0x15, Conditions = [new DialogueCondition()] }],
            Globals = [new GlobalRecord { FormId = 0x20, Value = 7 }],
            Npcs =
            [
                new NpcRecord
                {
                    FormId = 0x30,
                    Template = 0x99,
                    Stats = new ActorBaseSubrecord(0x01, 0, 0, 1, 0, 0, 100, 0, 0, 0, 0, false),
                    Factions = [new FactionMembership(0x40, 1)],
                    VoiceType = 0x70
                }
            ],
            Creatures =
            [
                new CreatureRecord
                {
                    FormId = 0x31,
                    Stats = new ActorBaseSubrecord(0x01, 0, 0, 1, 0, 0, 100, 0, 0, 0, 0, false)
                }
            ]
        };
        var facts = LoadOrderStartFactsReader.FromTyped(records);
        Assert.Equal(0x15, facts.QuestFlags[0x10]);
        Assert.Equal(7f, facts.Globals[0x20]);
        var npc = facts.Actors[0x30];
        Assert.Equal((ushort)0, npc.Template.Flags);
        Assert.Equal(0x99u, npc.Template.Template);
        Assert.True(npc.Template.Traits.IsOwn && npc.Template.Factions.IsOwn && npc.Template.Inventory.IsOwn);
        Assert.True(npc.IsFemale);
        Assert.Equal(1, npc.Factions[0x40]);
        Assert.Equal(0x70u, npc.VoiceType);
        Assert.Single(facts.QuestConditions[0x10]);
        Assert.False(facts.Actors[0x31].IsFemale);
    }

    /// <summary>A 24-byte Oblivion CTDA: == 1 on the given function and first parameter.</summary>
    private static byte[] Ctda(ushort function, uint parameter1)
    {
        var bytes = new byte[24];
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), 1f);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), function);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), parameter1);
        return bytes;
    }

    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Single(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }
}
