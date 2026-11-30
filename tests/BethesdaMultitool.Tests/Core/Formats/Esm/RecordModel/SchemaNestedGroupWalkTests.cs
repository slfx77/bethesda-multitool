using System.Text;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     QUEST-LOG-NESTED: in Skyrim, Fallout 4 and Fallout 76 a group walks its unsigned arrays and structs in place, so
///     a quest stage holds its log entries (QSDT, their conditions, CNAM) and a perk tree node its connections; every
///     other game keeps the walk of a group's signed children. The fixtures are retail bytes (Skyrim.esm CWObj
///     00029940 and AVEnchanting 0000045D, the subrecords listed in the package's measure/fixture-cwobj.txt and
///     fixture-avif.txt), decoded through the real generated Skyrim schema. The expected trees were written from an
///     emulation of both walks over that schema (tools/fixtures.py, measure/fixtures.txt), not from a run of BMT.
///     Each case pins the subrecords in stream order, so a walk that drops, repeats or reorders one fails; its near
///     miss is the same bytes under the signed-children walk (the record decoded as a New Vegas one, which is HEAD's
///     walk for every game), whose tree is the old fragmented one.
/// </summary>
public sealed class SchemaNestedGroupWalkTests
{
    private const ushort SkyrimFormVersion = 40; // CWObj's and AVEnchanting's record header

    // CWObj's stage 1 (two log entries, each with a condition, its CIS2 "::playerAllegiance_var" and its log text) and
    // objective 10 with its target, as Skyrim.esm stores them, and between them stage 255's first log entry without
    // its condition: Skyrim.esm stores QSDT 01, CTDA 04393825..., CIS2, CNAM b0170100 there; the fixture keeps the
    // QSDT and the CNAM, a log entry with no condition.
    private static readonly (string Signature, string Hex)[] CwObj =
    [
        ("INDX", "01000000"),
        ("QSDT", "00"),
        ("CTDA", "04e43725103f070075025512539e0100803938250000000000000000ffffffff"),
        ("CIS2", "3a3a706c61796572416c6c656769616e63655f76617200"),
        ("CNAM", "38180100"),
        ("QSDT", "00"),
        ("CTDA", "04e43725113f070075025512539e0100a03938250000000000000000ffffffff"),
        ("CIS2", "3a3a706c61796572416c6c656769616e63655f76617200"),
        ("CNAM", "33180100"),
        ("INDX", "ff000000"),
        ("QSDT", "01"),
        ("CNAM", "b0170100"),
        ("QOBJ", "0a00"),
        ("FNAM", "00000000"),
        ("NNAM", "64a40000"),
        ("QSTA", "2600000000000000")
    ];

    // The old walk's top level for the same bytes: each INDX its own "Stages" node, every log entry subrecord a raw
    // top-level node, the objective's QSTA bound to the record's top-level "Targets" array.
    private static readonly string[] CwObjSignedChildrenWalk =
    [
        "Editor ID|EDID|False", "Stages||False", "QSDT|QSDT|True", "CTDA|CTDA|True", "CIS2|CIS2|True",
        "CNAM|CNAM|True", "QSDT|QSDT|True", "CTDA|CTDA|True", "CIS2|CIS2|True", "CNAM|CNAM|True", "Stages||False",
        "QSDT|QSDT|True", "CNAM|CNAM|True", "Objectives||False", "Targets||False"
    ];

    // AVEnchanting's first two perk tree nodes (connections 2 and 3 CNAMs).
    private static readonly (string Signature, string Hex)[] AvEnchanting =
    [
        ("FULL", "91130000"),
        ("DESC", "89130000"),
        ("CNAM", "02000000"),
        ("AVSK", "00006144000000000000803f00002a43"),
        ("PNAM", "00000000"),
        ("FNAM", "2c010000"),
        ("XNAM", "8e010000"),
        ("YNAM", "28000000"),
        ("HNAM", "00000000"),
        ("VNAM", "00000000"),
        ("SNAM", "5d040000"),
        ("CNAM", "03000000"),
        ("CNAM", "0c000000"),
        ("INAM", "00000000"),
        ("PNAM", "97ee0b00"),
        ("FNAM", "01000000"),
        ("XNAM", "02000000"),
        ("YNAM", "00000000"),
        ("HNAM", "00000000"),
        ("VNAM", "00000000"),
        ("SNAM", "5d040000"),
        ("CNAM", "06000000"),
        ("CNAM", "0b000000"),
        ("CNAM", "07000000"),
        ("INAM", "03000000")
    ];

    // Fallout4.esm dn_VaultSuit 0023C063's first two names (VNAM 2 here; the record stores 5).
    private static readonly (string Signature, string Hex)[] NamingRule =
    [
        ("UNAM", "1d000000"),
        ("VNAM", "02000000"),
        ("WNAM", "df4e0300"),
        ("KSIZ", "01000000"),
        ("KWDA", "68c02300"),
        ("YNAM", "1027"),
        ("WNAM", "dd4e0300"),
        ("KSIZ", "01000000"),
        ("KWDA", "64c02300"),
        ("YNAM", "1027")
    ];

    // SeventySix.esm 000364D0's public event data and first possible reward (its popup info shortened).
    private static readonly (string Signature, string Hex)[] PublicEventReward =
    [
        ("PEDF", "02000000"),
        ("PEPI", "69636f6e2e64647300"),
        ("PERM", "00000000"),
        ("PERT", "00000000"),
        ("PEWI", "49636f6e43525f436f6d706f6e656e747300"),
        ("PEWR", "4d1e0141")
    ];

    [Fact]
    public void A_Skyrim_stage_holds_its_log_entries_with_their_conditions_and_text()
    {
        var subrecords = Subrecords("CWObj", CwObj);

        var tree = Decode(BethesdaGame.Skyrim, "QUST", subrecords, BethesdaGame.Skyrim, SkyrimFormVersion);

        Assert.Equal(["Editor ID|EDID|False", "Stages||False", "Objectives||False"], Top(tree));
        Assert.DoesNotContain(Walk(tree), node => node.IsRaw && node.Signature is not null);
        Assert.Equal(subrecords.Select(sub => sub.Signature), Signed(tree));

        var stages = Assert.Single(tree, node => node.Label == "Stages").Children;
        Assert.Equal(["Stage [0]", "Stage [1]"], stages.Select(stage => stage.Label));
        Assert.Equal(["Stage Index", "Log Entries"], stages[0].Children.Select(child => child.Label));
        var firstEntries = stages[0].Children[1];
        Assert.Equal("2 item(s)", firstEntries.Value);
        var entry = firstEntries.Children[0];
        Assert.Equal("Log Entry [0]", entry.Label);
        Assert.Equal(["Stage Flags", "Conditions", "Log Entry"], entry.Children.Select(child => child.Label));
        Assert.Equal(["QSDT", null, "CNAM"], entry.Children.Select(child => child.Signature));
        var condition = Assert.Single(entry.Children[1].Children);
        Assert.Equal(["CTDA", "CIS2"], condition.Children.Select(child => child.Signature));
        Assert.Equal(["QSDT", "CNAM"],
            Assert.Single(stages[1].Children[1].Children).Children.Select(child => child.Signature));

        var objective = Assert.Single(Assert.Single(tree, node => node.Label == "Objectives").Children);
        Assert.Equal(["Objective Index", "ORed With Previous", "Display Text", "Targets"],
            objective.Children.Select(child => child.Label));
        Assert.Equal("QSTA", Assert.Single(Assert.Single(objective.Children[3].Children).Children).Signature);

        // Near miss, the signed-children walk (HEAD's for Skyrim): the same bytes fall apart into raw top-level nodes.
        var flat = Decode(BethesdaGame.Skyrim, "QUST", subrecords, BethesdaGame.FalloutNewVegas, SkyrimFormVersion);
        Assert.Equal(CwObjSignedChildrenWalk, Top(flat));
        Assert.Equal(subrecords.Select(sub => sub.Signature), Signed(flat));
    }

    [Fact]
    public void A_Skyrim_perk_tree_node_keeps_its_connections()
    {
        var subrecords = Subrecords("AVEnchanting", AvEnchanting);

        var tree = Decode(BethesdaGame.Skyrim, "AVIF", subrecords, BethesdaGame.Skyrim, SkyrimFormVersion);

        Assert.Equal(
            ["Editor ID|EDID|False", "Name|FULL|False", "Description|DESC|False", "Skill Category|CNAM|False",
                "Skill|AVSK|False", "Perk Tree||False"],
            Top(tree));
        Assert.Equal(subrecords.Select(sub => sub.Signature), Signed(tree));
        var nodes = Assert.Single(tree, node => node.Label == "Perk Tree").Children;
        Assert.Equal(2, nodes.Count);
        Assert.Equal(["2 item(s)", "3 item(s)"],
            nodes.Select(node => node.Children.Single(child => child.Label == "Connections").Value));
        Assert.All(nodes, node => Assert.Equal("Index", node.Children[^1].Label));

        // Near miss, the signed-children walk: each of the five connections read as one more top-level Skill Category
        // (six with the record's own) and each node split at its connections: node 1's PNAM to SNAM in a first Perk
        // Tree list, node 1's INAM and node 2's PNAM to SNAM as two separate elements of a second, node 2's INAM alone
        // in a third.
        var flat = Decode(BethesdaGame.Skyrim, "AVIF", subrecords, BethesdaGame.FalloutNewVegas, SkyrimFormVersion);
        Assert.Equal(6, flat.Count(node => node.Label == "Skill Category"));
        Assert.Equal(3, flat.Count(node => node.Label == "Perk Tree"));
    }

    [Fact]
    public void Fallout_4_and_76_nest_their_naming_rules_and_event_rewards()
    {
        var innr = Subrecords("dn_Sample", NamingRule);
        var quest = Subrecords("Sample", PublicEventReward);

        var rules = Decode(BethesdaGame.Fallout4, "INNR", innr, BethesdaGame.Fallout4, 131);
        var rewards = Decode(BethesdaGame.Fallout76, "QUST", quest, BethesdaGame.Fallout76, null);

        Assert.Equal(["Editor ID|EDID|False", "Target|UNAM|False", "Naming Rules||False"], Top(rules));
        Assert.Equal(innr.Select(sub => sub.Signature), Signed(rules));
        var ruleset = Assert.Single(Assert.Single(rules, node => node.Label == "Naming Rules").Children);
        var names = ruleset.Children.Single(child => child.Label == "Names");
        Assert.Equal(["Text", "Keywords", "Index"], names.Children[0].Children.Select(child => child.Label));
        Assert.Equal(["Editor ID|EDID|False", "Public Event Data||False"], Top(rewards));
        Assert.Equal(quest.Select(sub => sub.Signature), Signed(rewards));

        // Near miss, the signed-children walk: four of the rule's subrecords per name, and the reward, stay raw.
        Assert.Equal(8, Decode(BethesdaGame.Fallout4, "INNR", innr, BethesdaGame.FalloutNewVegas, 131)
            .Count(node => node.IsRaw));
        Assert.Equal(2, Decode(BethesdaGame.Fallout76, "QUST", quest, BethesdaGame.FalloutNewVegas, null)
            .Count(node => node.IsRaw));
    }

    /// <summary>
    ///     New Vegas (and Fallout 3, Oblivion) keep the signed-children walk on their own schema: QSDT and the log text
    ///     stay top-level raw nodes, the shape QuestProfile's flat stage read and the enricher's consumers read.
    /// </summary>
    [Fact]
    public void New_Vegas_keeps_its_flat_quest_tree()
    {
        var subrecords = new List<RawSubrecord>
        {
            new("EDID", Encoding.ASCII.GetBytes("VMS01\0")),
            new("INDX", [0x0A, 0x00]),
            new("QSDT", [0x01]),
            new("CNAM", Encoding.ASCII.GetBytes("Log\0")),
            new("QOBJ", [0x0A, 0x00, 0x00, 0x00]),
            new("NNAM", Encoding.ASCII.GetBytes("Go to Goodsprings\0"))
        };

        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.FalloutNewVegas)!["QUST"],
            subrecords, game: BethesdaGame.FalloutNewVegas);

        Assert.Equal(
            ["Editor ID|EDID|False", "Stages||False", "QSDT|QSDT|True", "CNAM|CNAM|True", "Objectives||False"],
            Top(tree));
    }

    private static List<RawSubrecord> Subrecords(string editorId, (string Signature, string Hex)[] stored)
    {
        var subrecords = new List<RawSubrecord> { new("EDID", Encoding.ASCII.GetBytes(editorId + "\0")) };
        subrecords.AddRange(stored.Select(sub => new RawSubrecord(sub.Signature, Convert.FromHexString(sub.Hex))));
        return subrecords;
    }

    // The record's schema is the schema game's; the walk is the walk game's (DecodeContext.WalksNestedGroups), so a
    // record decoded with New Vegas as its game on another game's schema takes the signed-children walk: the near miss.
    private static IReadOnlyList<DecodedNode> Decode(BethesdaGame schemaGame, string record,
        List<RawSubrecord> subrecords, BethesdaGame walkGame, ushort? formVersion)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(schemaGame)![record], subrecords, game: walkGame,
            formVersion: formVersion);
    }

    private static List<string> Top(IReadOnlyList<DecodedNode> tree)
    {
        return tree.Select(node => $"{node.Label}|{node.Signature}|{node.IsRaw}").ToList();
    }

    // The subrecord-level nodes in tree order (depth first): the decoder gives a signature to exactly the node a
    // subrecord was decoded into, so this lists the subrecords as the tree holds them.
    private static List<string> Signed(IReadOnlyList<DecodedNode> tree)
    {
        return Walk(tree).Where(node => node.Signature is not null).Select(node => node.Signature!).ToList();
    }

    private static IEnumerable<DecodedNode> Walk(IReadOnlyList<DecodedNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Walk(node.Children))
            {
                yield return child;
            }
        }
    }
}
