using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Morrowind record views (<see cref="Tes3RecordViews" />) and the Data tab's rows for them
///     (<see cref="Tes3RecordPropertyAdapter" />): references are links in their field's types, a reference that
///     resolves nowhere says so without a link, an auto-calculated NPC says what it stores, and a record that is not
///     its id's winner names the one that is. Near miss caught throughout: the New Vegas NpcProfile path, whose
///     output for a TES3 NPC_ has no Faction row and its Race as a plain string.
/// </summary>
public sealed class Tes3RecordViewsTests
{
    [Fact]
    public void NpcReferencesAreLinksInTheirTypes()
    {
        var npc = Npc(0x00000010, "caius cosades", new Tes3ActorData
        {
            Race = "Imperial",
            Class = "Monk Service",
            Faction = "Nowhere",
            Rank = 9,
            Flags = 0x0A,
            NpcDataLength = 52
        });
        var records = Collection(npc, Record("RACE", 0x00000020, "Imperial", "Imperial"),
            Record("CLAS", 0x00000021, "Monk Service", "Monk"));

        var model = Tes3RecordViews.Build(npc, records);

        Assert.NotNull(model);
        var identity = Entries(model, "Identity");
        var race = Assert.Single(identity, entry => entry.Label == "Race");
        Assert.Equal(RecordDetailEntryKind.Link, race.Kind);
        Assert.Equal(0x00000020u, race.LinkedFormId);
        Assert.Equal("Imperial", race.Value);
        Assert.Equal("Monk (Monk Service)", Assert.Single(identity, entry => entry.Label == "Class").Value);
        var faction = Assert.Single(identity, entry => entry.Label == "Faction");
        Assert.Equal(RecordDetailEntryKind.Scalar, faction.Kind);
        Assert.Equal("Nowhere (not found)", faction.Value);
        Assert.Null(faction.LinkedFormId);
        Assert.Equal("9", Assert.Single(identity, entry => entry.Label == "Rank").Value);
        Assert.Equal("No", Assert.Single(identity, entry => entry.Label == "Female").Value);
        Assert.Equal("0x0000000A (Essential, Can Hold Items)",
            Assert.Single(identity, entry => entry.Label == "Flags").Value);
    }

    /// <summary>Near miss: showing the 52-byte stats sections (empty attributes, absent health) on 12 bytes.</summary>
    [Fact]
    public void AnAutoCalculatedNpcSaysWhatItStores()
    {
        var npc = Npc(0x00000005, "fargoth", new Tes3ActorData
        {
            NpcDataLength = 12,
            IsAutoCalculated = true,
            Level = 2,
            Disposition = 50,
            Gold = 9
        });

        var model = Tes3RecordViews.Build(npc, Collection(npc));

        Assert.NotNull(model);
        var stats = Entries(model, "Stats");
        Assert.Equal("Stored Stats", stats[0].Label);
        Assert.StartsWith("Auto-calculated", stats[0].Value, StringComparison.Ordinal);
        Assert.Equal("50", Assert.Single(stats, entry => entry.Label == "Disposition").Value);
        Assert.DoesNotContain(model.Sections, section => section.Title == "Attributes");
        Assert.DoesNotContain(stats, entry => entry.Label == "Health");
    }

    /// <summary>Near miss: the INDX number shown raw, or the BODY's FNAM (its skin race) shown as its name.</summary>
    [Fact]
    public void ArmorBodyPartsLinkTheirBodyRecords()
    {
        var boots = new GenericEsmRecord
        {
            FormId = 0x00000030,
            RecordType = "ARMO",
            EditorId = "netch_leather_boots",
            FullName = "Netch Leather Boots",
            Tes3 = new Tes3RecordData
            {
                Armor = new Tes3ArmorData
                {
                    DataLength = 24,
                    Type = 5,
                    ArmorRating = 5,
                    Parts = [new Tes3ArmorPart { BodyPart = 16, Male = "a_netch_m_boot_f" }]
                }
            }
        };
        var records = Collection(boots, Record("BODY", 0x00000031, "a_netch_m_boot_f", "Argonian"));

        var model = Tes3RecordViews.Build(boots, records);

        Assert.NotNull(model);
        Assert.Equal("Boots", Assert.Single(Entries(model, "Identity"), entry => entry.Label == "Type").Value);
        Assert.Equal("5", Assert.Single(Entries(model, "Data"), entry => entry.Label == "Armor Rating").Value);
        var part = Assert.Single(Assert.Single(Entries(model, "Body Parts")).Items!);
        Assert.Equal("Left Foot (male)", part.Label);
        Assert.Equal("a_netch_m_boot_f", part.Value);
        Assert.Equal(0x00000031u, part.LinkedFormId);
    }

    /// <summary>Near miss: every definition claiming to be the record shown, or the winner naming itself.</summary>
    [Fact]
    public void ARecordThatIsNotItsIdsWinnerNamesTheWinner()
    {
        var first = Npc(0x00000005, "fargoth", new Tes3ActorData());
        var last = Npc(0x01000003, "fargoth", new Tes3ActorData());
        var records = Collection(first, last);

        var overridden = Assert.Single(Entries(Tes3RecordViews.Build(first, records)!, "Identity"),
            entry => entry.Label == "Overridden By");

        Assert.Equal(0x01000003u, overridden.LinkedFormId);
        Assert.DoesNotContain(Entries(Tes3RecordViews.Build(last, records)!, "Identity"),
            entry => entry.Label == "Overridden By");
    }

    /// <summary>
    ///     A type without a curated view (CLOT) keeps its decoded tree, whose SCRI leaf becomes a link to the SCPT.
    ///     Near miss: the tree adapter without the index (no TES3 node has a FormID, so no link at all).
    /// </summary>
    [Fact]
    public void TheDecodedTreeOfAnotherTypeLinksItsReferences()
    {
        var clothing = new GenericEsmRecord
        {
            FormId = 0x00000040,
            RecordType = "CLOT",
            EditorId = "imperial_uniform",
            Tes3 = Tes3RecordData.Empty,
            DecodedTree =
            [
                new DecodedNode
                {
                    Label = "Script",
                    Signature = "SCRI",
                    Value = "LegionUniform",
                    RawValue = "LegionUniform"
                }
            ]
        };
        var records = Collection(clothing, Record("SCPT", 0x00000041, "LegionUniform", null));

        var rows = Tes3RecordPropertyAdapter.Convert(clothing, records, null);

        var script = Assert.Single(rows, row => row.Name == "Script");
        Assert.Equal(0x00000041u, script.LinkedFormId);
        Assert.Equal("LegionUniform", script.Value);
        Assert.Contains(rows, row => row.Name == "Editor ID" && row.Category == "Identity");
    }

    private static IReadOnlyList<RecordDetailEntry> Entries(RecordDetailModel model, string title)
    {
        return Assert.Single(model.Sections, section => section.Title == title).Entries;
    }

    private static RecordCollection Collection(params GenericEsmRecord[] records)
    {
        return new RecordCollection { IsTes3 = true, GenericRecords = [.. records] };
    }

    private static GenericEsmRecord Npc(uint formId, string editorId, Tes3ActorData actor)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = "NPC_",
            EditorId = editorId,
            Tes3 = new Tes3RecordData { Actor = actor }
        };
    }

    private static GenericEsmRecord Record(string type, uint formId, string editorId, string? name)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = type,
            EditorId = editorId,
            FullName = name,
            Tes3 = Tes3RecordData.Empty
        };
    }
}
