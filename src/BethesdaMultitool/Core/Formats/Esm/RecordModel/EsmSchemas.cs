using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.RecordModel;

/// <summary>
///     Registry mapping a <see cref="BethesdaGame" /> to its generated record-layout schema (the per-game
///     <c>*Schema.g.cs</c> in <see cref="Generated" />). The schema-driven reader looks the game up here
///     to decode records with the right layout. Games without a generated schema return null and fall back
///     to the hand-written typed handlers; new games light up by emitting their schema and adding a case.
/// </summary>
public static class EsmSchemas
{
    // Each game's schema is built on its first use: a plugin of one game never pays for the other seven (the
    // Fallout 76, Starfield and Fallout 4 tables alone took most of a second when they were built together).
    // Morrowind's named enums (wbSkillEnum and the rest) get their tables and its NPC_ skill bytes their index-order
    // names (Tes3NamedEnums); the generated schema writes no table for a named enum.
    private static readonly Lazy<IReadOnlyList<RecordDef>> Tes3Records =
        new(() => Tes3NamedEnums.Apply(Tes3Schema.Records));
    private static readonly Lazy<Dictionary<string, RecordDef>> Tes3ByType = new(() => Index(Tes3Records.Value));
    private static readonly Lazy<IReadOnlyList<RecordDef>> OblivionRecords = new(() =>
        OblivionSchema.Records.Select(record => record.Signature == "CELL" ? AddOblivionCellOwner(record) : record)
            .ToArray());

    private static readonly Lazy<Dictionary<string, RecordDef>> OblivionByType =
        new(() => Index(OblivionRecords.Value));

    private static readonly Lazy<IReadOnlyList<RecordDef>> SkyrimRecords = new(() =>
        VerifiedRecordEnums.Apply(BethesdaGame.Skyrim,
            SkyrimNpcSchema.CompleteKnownSkillCounts(
                SkyrimWaterSchema.CompleteKnownFloatWidths(SkyrimSchema.Records))));

    private static readonly Lazy<Dictionary<string, RecordDef>> SkyrimByType =
        new(() => Index(SkyrimRecords.Value));
    private static readonly Lazy<Dictionary<string, RecordDef>> Fallout3ByType =
        new(() => Index(Fallout3Schema.Records));
    private static readonly Lazy<Dictionary<string, RecordDef>> FalloutNvByType =
        new(() => Index(FalloutNvSchema.Records));
    private static readonly Lazy<IReadOnlyList<RecordDef>> Fallout4Records = new(() =>
        VerifiedRecordEnums.Apply(BethesdaGame.Fallout4, Fallout4Schema.Records));
    private static readonly Lazy<Dictionary<string, RecordDef>> Fallout4ByType =
        new(() => Index(Fallout4Records.Value));
    private static readonly Lazy<IReadOnlyList<RecordDef>> Fallout76Records = new(() => Fallout76Schema.Records
        .Select(record => record.Signature == "QUST" ? AddFallout76ObjectiveField(record) : record)
        .ToArray());
    private static readonly Lazy<Dictionary<string, RecordDef>> Fallout76ByType =
        new(() => Index(Fallout76Records.Value));

    // Starfield serves only the gated types (StarfieldSchemaGate, SF-SCHEMA R-G1): every other Starfield type has no
    // RecordDef here, so it lists by EditorID and name with no field tree.
    private static readonly Lazy<IReadOnlyList<RecordDef>> StarfieldRecords = new(() =>
        VerifiedRecordEnums.Apply(BethesdaGame.Starfield,
            StarfieldSchema.Records.Where(record => StarfieldSchemaGate.Types.Contains(record.Signature)).ToList()));

    private static readonly Lazy<Dictionary<string, RecordDef>> StarfieldByType =
        new(() => Index(StarfieldRecords.Value));

    /// <summary>The schema record set for the game, or null when no generated schema exists yet.</summary>
    public static IReadOnlyList<RecordDef>? ForGame(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Morrowind => Tes3Records.Value,
            BethesdaGame.Oblivion => OblivionRecords.Value,
            BethesdaGame.Skyrim => SkyrimRecords.Value,
            BethesdaGame.Fallout3 => Fallout3Schema.Records,
            BethesdaGame.FalloutNewVegas => FalloutNvSchema.Records,
            BethesdaGame.Fallout4 => Fallout4Records.Value,
            BethesdaGame.Fallout76 => Fallout76Records.Value,
            BethesdaGame.Starfield => StarfieldRecords.Value,
            _ => null
        };
    }

    /// <summary>A signature -&gt; <see cref="RecordDef" /> lookup for the game, or null when unschema'd.</summary>
    public static IReadOnlyDictionary<string, RecordDef>? IndexForGame(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Morrowind => Tes3ByType.Value,
            BethesdaGame.Oblivion => OblivionByType.Value,
            BethesdaGame.Skyrim => SkyrimByType.Value,
            BethesdaGame.Fallout3 => Fallout3ByType.Value,
            BethesdaGame.FalloutNewVegas => FalloutNvByType.Value,
            BethesdaGame.Fallout4 => Fallout4ByType.Value,
            BethesdaGame.Fallout76 => Fallout76ByType.Value,
            BethesdaGame.Starfield => StarfieldByType.Value,
            _ => null
        };
    }

    /// <summary>
    ///     Whether the schema decode is the <em>primary</em> Records-tab source for a game (it has no
    ///     complete hand-written typed handlers). True for Oblivion/Skyrim/FO4/FO76: the
    ///     <see cref="Parsing.SchemaDrivenRecordParser" /> produces the base <see cref="Models.RecordCollection" />.
    ///     False for FNV/FO3 (and Morrowind): those keep their rich typed handlers as the base and the schema
    ///     only <em>enriches</em> — every record gets a parallel DecodedTree (in
    ///     <see cref="Models.RecordCollection.DecodedTreesByFormId" />) without disturbing the typed lists. Morrowind
    ///     never reaches this gate (its own <c>Tes3RecordParser</c> returns early) but is typed-primary too.
    ///     Starfield is schema-primary over its gated set only (<see cref="StarfieldSchemaGate" />; SF-SCHEMA owner call
    ///     7.1): its gated types decode, the rest list by name, and its typed GMSTs and dialogue ride the bridge.
    /// </summary>
    public static bool IsSchemaPrimary(BethesdaGame game)
    {
        return game is
            BethesdaGame.Oblivion or BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 or
            BethesdaGame.Starfield;
    }

    private static RecordDef AddOblivionCellOwner(RecordDef cell)
    {
        // The generator leaves xEdit's wbOwnership helper opaque, but Oblivion CELL stores XOWN as a FormID.
        return cell with
        {
            Members = cell.Members.Select(member =>
                member is RawMemberDef { Builder: "wbOwnership", Signature: null }
                    ? new FormIdDef { Signature = "XOWN", Name = "Owner", Targets = ["FACT", "NPC_"] }
                    : member).ToArray()
        };
    }

    private static RecordDef AddFallout76ObjectiveField(RecordDef quest)
    {
        return quest with
        {
            Members = quest.Members.Select(member =>
                member is ArrayDef { Name: "Objectives", Element: StructDef objective } objectives
                    ? objectives with { Element = KeepFallout76Qost(objective) }
                    : member).ToArray()
        };
    }

    private static StructDef KeepFallout76Qost(StructDef objective)
    {
        // Current Fallout 76 quests store QOST before the timer and localized objective fields.
        // Keep its bytes in the objective so the reader can reach the timer, NNAM and the targets.
        var members = objective.Members.ToList();
        var timerIndex = members.FindIndex(member => member.Signature == "QOTM");
        if (timerIndex < 0 || members.Any(member => member.Signature == "QOST"))
        {
            return objective;
        }

        members.Insert(timerIndex, new RawMemberDef("QOST") { Signature = "QOST" });
        return objective with { Members = members };
    }

    private static Dictionary<string, RecordDef> Index(IReadOnlyList<RecordDef> records)
    {
        var map = new Dictionary<string, RecordDef>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            map[record.Signature] = record;
        }

        return map;
    }
}
