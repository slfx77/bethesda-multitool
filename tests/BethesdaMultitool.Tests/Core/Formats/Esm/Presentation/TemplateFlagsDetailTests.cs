using System.Buffers.Binary;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     TEMPLATE-FLAGS-PANEL: a Fallout 3 or New Vegas NPC_ or CREA shows its ACBS Template Flags (the u16 at offset 22)
///     by the names the Actor details give, right after the Actor Flags, and a creature its TPLT as a Template link,
///     on all three routes: the Records tab's typed route (TryBuildForRecord, the one these games' records take), the
///     CLI lookup (TryBuildForLookup) and the schema profile (NpcProfile, CreatureProfile) over a tree the game's own
///     schema decodes. The values are the look's actors as measured in the installed masters (Mags, Grouse, Lily,
///     Sawbones). Near miss: before this package no route has a Template Flags row for these games, and no creature
///     route a Template link; a name list other than the Actor details' (Fallout 4's "Stats", "Spells") fails the
///     exact text.
/// </summary>
public sealed class TemplateFlagsDetailTests
{
    private const uint ActorFormId = 0x800;

    [Theory]
    // Mags (FalloutNV.esm 0x104315): flags 0x0016, TPLT NCRTrooperAAMTEMPLATE 0x08D423.
    [InlineData(BethesdaGame.FalloutNewVegas, "NPC_", 0x0016, 0x08D423u,
        "Use Stats, Use Factions, Use AI Data (0x0016)", 0x08D423u)]
    // Grouse (Fallout3.esm 0x015698): flags 0x0002, TPLT LvlSlaver 0x01C49C.
    [InlineData(BethesdaGame.Fallout3, "NPC_", 0x0002, 0x01C49Cu, "Use Stats (0x0002)", 0x01C49Cu)]
    // Lily (FalloutNV.esm 0x13D834, a creature): flags 0x0008, TPLT CrSuperMutant1MeleeA 0x03A147.
    [InlineData(BethesdaGame.FalloutNewVegas, "CREA", 0x0008, 0x03A147u, "Use Actor Effect List (0x0008)", 0x03A147u)]
    // Sawbones (Fallout3.esm 0x02131F, a creature): flags 0x004B, TPLT CrMisterGutsySteel 0x021EC1.
    [InlineData(BethesdaGame.Fallout3, "CREA", 0x004B, 0x021EC1u,
        "Use Traits, Use Stats, Use Actor Effect List, Use Model/Animation (0x004B)", 0x021EC1u)]
    // Doc Mitchell (FalloutNV.esm 0x104C0C): flags 0 with TPLT DocAATEMPLATE 0x0A060F: no row, the link stays.
    [InlineData(BethesdaGame.FalloutNewVegas, "NPC_", 0, 0x0A060Fu, null, 0x0A060Fu)]
    // Flags without a template (two New Vegas creatures store this): the row, no link.
    [InlineData(BethesdaGame.FalloutNewVegas, "CREA", 0x0100, null, "Use Inventory (0x0100)", null)]
    // Other games unchanged: a memory dump (Unknown) and Skyrim show no row; an NPC_ keeps the link it had, a dump's
    // creature still has none.
    [InlineData(BethesdaGame.Unknown, "NPC_", 0x0016, 0x08D423u, null, 0x08D423u)]
    [InlineData(BethesdaGame.Unknown, "CREA", 0x0008, 0x03A147u, null, null)]
    [InlineData(BethesdaGame.Skyrim, "NPC_", 0x0016, 0x08D423u, null, 0x08D423u)]
    public void Fallout3_and_new_vegas_actors_show_their_template_flags_by_name_on_every_route(
        BethesdaGame game, string signature, int flags, uint? template, string? expectedFlags, uint? expectedLink)
    {
        foreach (var model in Models(game, signature, (ushort)flags, template))
        {
            var row = Entry(model, "Template Flags");
            Assert.Equal(expectedFlags, row?.Value);
            if (expectedFlags is not null)
            {
                // Right after the Actor Flags in Identity, where the Fallout 4 branch puts its row.
                var identity = Assert.Single(model.Sections, section => section.Title == "Identity").Entries.ToList();
                var actorFlags = identity.FindIndex(entry => entry.Label == "Actor Flags");
                Assert.InRange(actorFlags, 0, identity.Count - 2);
                Assert.Same(row, identity[actorFlags + 1]);
                Assert.Equal(RecordDetailEntryKind.Scalar, row!.Kind);
            }

            var link = Entry(model, "Template");
            Assert.Equal(expectedLink, link?.LinkedFormId);
            if (expectedLink is not null)
            {
                Assert.Equal(RecordDetailEntryKind.Link, link!.Kind);
            }
        }
    }

    /// <summary>
    ///     The panel's rules split the row as they split the Actor Flags row: the names in the panel, the code in the
    ///     Advanced area. Near miss: a look line "Template Flags | Use Stats, Use Factions, Use AI Data (0x0016)", the
    ///     composed value, is never a panel line.
    /// </summary>
    [Fact]
    public void The_panel_shows_the_names_and_keeps_the_code_in_the_advanced_area()
    {
        var (record, records) = Records(BethesdaGame.FalloutNewVegas, "NPC_", 0x0016, 0x08D423u);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(record, records, FormIdResolver.Empty, out var model));

        var rows = RecordDetailPropertyAdapter.Convert(model!).Where(row => row.Name == "Template Flags").ToList();

        Assert.Equal(2, rows.Count);
        Assert.False(rows[0].IsAdvanced);
        Assert.Equal("Use Stats, Use Factions, Use AI Data", rows[0].Value);
        Assert.True(rows[1].IsAdvanced);
        Assert.Equal("0x0016", rows[1].Value);
    }

    private static RecordDetailModel[] Models(BethesdaGame game, string signature, ushort flags, uint? template)
    {
        var (record, records) = Records(game, signature, flags, template);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(record, records, FormIdResolver.Empty, out var selected));
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, ActorFormId, null,
            out var lookup));
        IRecordProfile profile = signature == "NPC_" ? new NpcProfile() : new CreatureProfile();
        var profiled = profile.Build(ActorFormId, "TestActor", "Test actor", Tree(game, signature, flags, template),
            game, FormIdResolver.Empty, records);
        return [selected!, lookup!, profiled];
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label) =>
        model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);

    // The game's own schema decodes the ACBS and TPLT (a dump or Skyrim reads New Vegas's NPC_ and CREA layout).
    private static IReadOnlyList<DecodedNode> Tree(BethesdaGame game, string signature, ushort flags, uint? template)
    {
        var acbs = new byte[24];
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(22), flags);
        var subrecords = new List<RawSubrecord> { new("ACBS", acbs) };
        if (template is { } formId)
        {
            var tplt = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(tplt, formId);
            subrecords.Add(new RawSubrecord("TPLT", tplt));
        }

        var schemaGame = game == BethesdaGame.Fallout3 ? BethesdaGame.Fallout3 : BethesdaGame.FalloutNewVegas;
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(schemaGame)![signature], subrecords,
            game: schemaGame);
    }

    private static (object Record, RecordCollection Records) Records(
        BethesdaGame game, string signature, ushort flags, uint? template)
    {
        var stats = new ActorBaseSubrecord(0, 0, 0, 7, 0, 0, 100, 0, 0, flags, 0, false);
        if (signature == "NPC_")
        {
            var npc = new NpcRecord
            {
                FormId = ActorFormId,
                EditorId = "TestActor",
                FullName = "Test actor",
                Stats = stats,
                Template = template
            };
            return (npc, new RecordCollection { Game = game, Npcs = [npc] });
        }

        var creature = new CreatureRecord
        {
            FormId = ActorFormId,
            EditorId = "TestActor",
            FullName = "Test actor",
            Stats = stats,
            Template = template
        };
        return (creature, new RecordCollection { Game = game, Creatures = [creature] });
    }
}
