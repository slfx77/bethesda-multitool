using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

/// <summary>
///     The Morrowind views. A TES3 record (one that carries <see cref="GenericEsmRecord.Tes3" />) is shown here and
///     never through another game's presentation profile: NPC_ and CREA, WEAP, ARMO, DIAL and INFO have a curated
///     view; every other type keeps its decoded field tree, whose references the same index links.
/// </summary>
internal static class Tes3RecordViews
{
    /// <summary>The Morrowind view of a TES3 record, or null for a type without one.</summary>
    internal static RecordDetailModel? Build(GenericEsmRecord record, RecordCollection records)
    {
        switch (record.RecordType)
        {
            case "NPC_":
            case "CREA":
                return Tes3ActorView.Build(record, Tes3IdIndex.For(records));
            case "WEAP":
                return Tes3ItemViews.BuildWeapon(record, Tes3IdIndex.For(records));
            case "ARMO":
                return Tes3ItemViews.BuildArmor(record, Tes3IdIndex.For(records));
            case "DIAL":
                return Tes3DialogueRecordViews.BuildTopic(record, records);
            case "INFO":
                var info = records.Dialogues.Find(dialogue => dialogue.FormId == record.FormId);
                return info?.Tes3 is null
                    ? null
                    : Tes3DialogueRecordViews.BuildInfo(info, Tes3DialogueContext.For(records));
            default:
                return null;
        }
    }
}
