using System.Buffers.Binary;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Reads <see cref="LoadOrderStartFacts" /> from a parse: the typed Fallout 3 and New Vegas records, or Oblivion's
///     stored subrecords (Oblivion is read by the schema parser, which fills no typed quest, global or NPC list). A
///     FormID seen twice keeps its first record.
/// </summary>
internal static class LoadOrderStartFactsReader
{
    /// <summary>
    ///     Fallout 3 and New Vegas: QuestRecord.Flags (QUST DATA flags), QuestRecord.Conditions (the quest's top-level
    ///     CTDAs), GlobalRecord.Value (GLOB FLTV), NpcRecord and CreatureRecord (SNAM, RNAM, CNAM, VTCK, NPC_ ACBS
    ///     flags bit 0x01 Female per xEdit, CNTO, TPLT and the ACBS template flags), the leveled lists. A CREA's ACBS
    ///     bit 0x01 is Biped, never read as female. For a record with a TPLT each group a condition reads (Use Traits,
    ///     Use Factions, Use Inventory) is walked by <see cref="ActorTemplateResolver" />, the chain the Actor details
    ///     show, over these same records (a merged load order: a template in another loaded plugin is found).
    /// </summary>
    internal static LoadOrderStartFacts FromTyped(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var quests = new Dictionary<uint, byte>();
        var questConditions = new Dictionary<uint, IReadOnlyList<DialogueCondition>>();
        foreach (var quest in records.Quests)
        {
            if (quests.TryAdd(quest.FormId, quest.Flags))
            {
                questConditions.Add(quest.FormId, quest.Conditions);
            }
        }

        var globals = new Dictionary<uint, float>();
        foreach (var global in records.Globals)
        {
            globals.TryAdd(global.FormId, global.Value);
        }

        var actors = new Dictionary<uint, ActorStartFacts>();
        var resolver = new ActorTemplateResolver(records);
        foreach (var npc in records.Npcs)
        {
            actors.TryAdd(npc.FormId, new ActorStartFacts(
                false,
                npc.Factions.GroupBy(f => f.FactionFormId).ToDictionary(g => g.Key, g => g.First().Rank),
                npc.Race,
                npc.Class,
                npc.VoiceType,
                ((npc.Stats?.Flags ?? 0) & 0x01) != 0,
                npc.Inventory.GroupBy(i => i.ItemFormId).ToDictionary(g => g.Key, g => g.Sum(i => i.Count)),
                TemplateSources(resolver, npc.FormId, false, npc.Stats?.TemplateFlags, npc.Template)));
        }

        foreach (var creature in records.Creatures)
        {
            actors.TryAdd(creature.FormId, new ActorStartFacts(
                true,
                creature.Factions.GroupBy(f => f.FactionFormId).ToDictionary(g => g.Key, g => g.First().Rank),
                null,
                null,
                creature.VoiceType,
                false,
                creature.Inventory.GroupBy(i => i.ItemFormId).ToDictionary(g => g.Key, g => g.Sum(i => i.Count)),
                TemplateSources(resolver, creature.FormId, true, creature.Stats?.TemplateFlags, creature.Template)));
        }

        return new LoadOrderStartFacts(quests, questConditions, globals, actors,
            records.LeveledLists.Select(list => list.FormId).ToHashSet());
    }

    /// <summary>
    ///     A typed record's template: no TPLT (or 0), every group its own whatever its flags (New Vegas's program
    ///     copies nothing without a template: TESNPC::CopyFromTemplateForm returns at once; Fallout 3: ours, its
    ///     program was not read); else each group as the resolver walks it, without a player level, so a chain that
    ///     reaches a leveled list stays "LeveledTemplate".
    /// </summary>
    private static ActorTemplateSources TemplateSources(ActorTemplateResolver resolver, uint formId, bool creature,
        ushort? flags, uint? template)
    {
        if (template is not > 0)
        {
            return new ActorTemplateSources(flags, null, ActorGroupSource.Own, ActorGroupSource.Own,
                ActorGroupSource.Own);
        }

        return new ActorTemplateSources(flags, template,
            Source(resolver.Resolve(formId, creature, ActorTemplateGroup.UseTraits)),
            Source(resolver.Resolve(formId, creature, ActorTemplateGroup.UseFactions)),
            Source(resolver.Resolve(formId, creature, ActorTemplateGroup.UseInventory)));
    }

    /// <summary>
    ///     The resolver's answer for one group: "Authored" (own), "Inherited" (the supplying actor), or the reason
    ///     there is none, through the default arm. The other statuses ActorTemplateResolver and ActorSourceIdentity
    ///     return, all Unknown here: LeveledTemplate, TemplateCycle, Truncated, TemplateFlagsMissing,
    ///     TemplateMissing, TemplateWrongType, TemplateDeleted, TemplateTypeConflict, TemplateNotParsed,
    ///     TemplateAmbiguous, MasterNotLoaded, NotInCapture, UnsupportedGame and any reason a caller's
    ///     ResolveMissingReason gives.
    /// </summary>
    private static ActorGroupSource Source(ActorTemplateGroupResolution resolution) => resolution.Status switch
    {
        "Authored" => ActorGroupSource.Own,
        "Inherited" when resolution.SourceActor is { } actor => new ActorGroupSource("Inherited", actor),
        _ => new ActorGroupSource(resolution.Status, null)
    };

    /// <summary>
    ///     Oblivion: from each QUST, GLOB, NPC_, CREA and LVLI GenericEsmRecord's stored subrecords. A record whose
    ///     subrecords cannot be read (no descriptor, or the file is closed), or a big-endian one, is left out, so what
    ///     it would decide stays unknown. Call it while the plugin is open.
    /// </summary>
    internal static LoadOrderStartFacts FromOblivion(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var read = new List<(string Type, uint FormId, IReadOnlyList<RawSubrecord> Subrecords)>();
        foreach (var record in records.GenericRecords)
        {
            // The layouts below are read little-endian: a big-endian record is left out, never misread.
            if (record.IsBigEndian || record.RecordType is not ("QUST" or "GLOB" or "NPC_" or "CREA" or "LVLI"))
            {
                continue;
            }

            if (record.ReadSubrecords() is { } subrecords)
            {
                read.Add((record.RecordType, record.FormId, subrecords));
            }
        }

        return FromOblivionSubrecords(read);
    }

    /// <summary>
    ///     Oblivion's layouts (xEdit wbDefinitionsTES4.pas, little-endian): QUST DATA byte 0 flags, and the quest's own
    ///     conditions, the CTDAs before its first INDX (stage) or QSTA (target), decoded by CtdaParser; GLOB FLTV f32;
    ///     NPC_ and CREA SNAM u32 faction + i8 rank (+ 3 unused), RNAM u32 and CNAM u32 (NPC_ only), ACBS u32 flags
    ///     (bit 0x01 Female on an NPC_; Biped on a CREA, never read as female), CNTO u32 item + i32 count; an LVLI is a
    ///     leveled list. A FormID seen twice keeps its first record.
    /// </summary>
    internal static LoadOrderStartFacts FromOblivionSubrecords(
        IEnumerable<(string Type, uint FormId, IReadOnlyList<RawSubrecord> Subrecords)> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var quests = new Dictionary<uint, byte>();
        var questConditions = new Dictionary<uint, IReadOnlyList<DialogueCondition>>();
        var globals = new Dictionary<uint, float>();
        var actors = new Dictionary<uint, ActorStartFacts>();
        var leveled = new HashSet<uint>();
        foreach (var (type, formId, subrecords) in records)
        {
            switch (type)
            {
                case "QUST":
                    if (subrecords.FirstOrDefault(s => s.Signature == "DATA") is { Data.Length: >= 1 } data &&
                        quests.TryAdd(formId, data.Data[0]))
                    {
                        questConditions.Add(formId, ReadOblivionQuestConditions(subrecords));
                    }

                    break;
                case "GLOB":
                    if (subrecords.FirstOrDefault(s => s.Signature == "FLTV") is { Data.Length: >= 4 } value)
                    {
                        globals.TryAdd(formId, BinaryPrimitives.ReadSingleLittleEndian(value.Data));
                    }

                    break;
                case "LVLI":
                    leveled.Add(formId);
                    break;
                case "NPC_" or "CREA":
                    actors.TryAdd(formId, ReadOblivionActor(type == "CREA", subrecords));
                    break;
            }
        }

        return new LoadOrderStartFacts(quests, questConditions, globals, actors, leveled);
    }

    /// <summary>The quest's own conditions: the CTDAs before the first INDX or QSTA (stage and target conditions
    ///     follow those).</summary>
    private static List<DialogueCondition> ReadOblivionQuestConditions(IReadOnlyList<RawSubrecord> subrecords)
    {
        var conditions = new List<DialogueCondition>();
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature is "INDX" or "QSTA")
            {
                break;
            }

            if (subrecord.Signature == "CTDA" &&
                CtdaParser.TryDecode(subrecord.Data, false, out var condition, out _))
            {
                conditions.Add(condition);
            }
        }

        return conditions;
    }

    private static ActorStartFacts ReadOblivionActor(bool isCreature, IReadOnlyList<RawSubrecord> subrecords)
    {
        var factions = new Dictionary<uint, sbyte>();
        var items = new Dictionary<uint, int>();
        uint? race = null;
        uint? cls = null;
        var female = false;
        foreach (var subrecord in subrecords)
        {
            var data = subrecord.Data;
            switch (subrecord.Signature)
            {
                case "SNAM" when data.Length >= 5:
                    factions.TryAdd(BinaryPrimitives.ReadUInt32LittleEndian(data), unchecked((sbyte)data[4]));
                    break;
                case "RNAM" when data.Length >= 4 && !isCreature:
                    race = BinaryPrimitives.ReadUInt32LittleEndian(data);
                    break;
                case "CNAM" when data.Length >= 4 && !isCreature:
                    cls = BinaryPrimitives.ReadUInt32LittleEndian(data);
                    break;
                case "ACBS" when data.Length >= 4 && !isCreature:
                    female = (BinaryPrimitives.ReadUInt32LittleEndian(data) & 0x01) != 0;
                    break;
                case "CNTO" when data.Length >= 8:
                    var item = BinaryPrimitives.ReadUInt32LittleEndian(data);
                    items[item] = items.GetValueOrDefault(item) +
                                  BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
                    break;
            }
        }

        return new ActorStartFacts(isCreature, factions, race, cls, null, female, items, ActorTemplateSources.None);
    }
}
