using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Every label gate of <see cref="Tes3ReferenceFields.Targets" /> names a field the generated schema has under that
///     record and subrecord, so a gate cannot silently leave its field unlinked.
/// </summary>
public sealed class Tes3ReferenceFieldsTests
{
    /// <summary>The gated rows of Tes3ReferenceFields.Targets: (record, subrecord, label).</summary>
    private static readonly (string Record, string Signature, string Label)[] Gates =
    [
        ("NPC_", "NPCO", "Item"),
        ("CREA", "NPCO", "Item"),
        ("CONT", "NPCO", "Item"),
        ("NPC_", "AI_F", "Target"),
        ("NPC_", "AI_E", "Target"),
        ("NPC_", "AI_A", "Target"),
        ("CREA", "AI_F", "Target"),
        ("CREA", "AI_E", "Target"),
        ("CREA", "AI_A", "Target"),
        ("REGN", "SNAM", "Sound")
    ];

    /// <summary>
    ///     Near miss: a misspelled gate ("Items", "Sound Name"), which Targets would answer with null for the schema's
    ///     own label, or a label the schema does not have under that subrecord.
    /// </summary>
    [Fact]
    public void EveryGateNamesALabelTheSchemaHas()
    {
        Assert.All(Gates, gate =>
        {
            Assert.NotNull(Tes3ReferenceFields.Targets(gate.Record, gate.Signature, gate.Label));
            var record = Assert.Single(Tes3Schema.Records, candidate => candidate.Signature == gate.Record);
            var owners = Walk(record.Members).Where(member => member.Signature == gate.Signature).ToList();
            Assert.NotEmpty(owners);
            Assert.Contains(Walk(owners).OfType<FieldDef>(), field => field.Name == gate.Label);
        });
    }

    /// <summary>A label beside the gate is no reference (Targets is gated, not by subrecord alone).</summary>
    [Fact]
    public void ALabelBesideTheGateIsNoReference()
    {
        Assert.Null(Tes3ReferenceFields.Targets("NPC_", "NPCO", "Count"));
        Assert.Null(Tes3ReferenceFields.Targets("REGN", "SNAM", "Chance"));
    }

    private static IEnumerable<MemberDef> Walk(IEnumerable<MemberDef> members)
    {
        foreach (var member in members)
        {
            yield return member;
            IReadOnlyList<MemberDef> children = member switch
            {
                StructDef structDef => structDef.Members,
                ArrayDef arrayDef => [arrayDef.Element],
                UnionDef unionDef => unionDef.Variants,
                _ => []
            };
            foreach (var child in Walk(children))
            {
                yield return child;
            }
        }
    }
}
