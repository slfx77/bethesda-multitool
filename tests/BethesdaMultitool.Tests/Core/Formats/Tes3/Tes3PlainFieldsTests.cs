using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Morrowind field list's last raw fields: an NPC's stored data (NPC_ NPDT), a game setting's value (GMST), a
///     skill's use values (SKIL SKDT) and a path grid's points and connections (PGRD PGRP, PGRC). The bytes are
///     Morrowind.esm's. Near miss: each read "&lt;n bytes&gt;".
/// </summary>
public sealed class Tes3PlainFieldsTests
{
    /// <summary>
    ///     Caius Cosades' 52 bytes: his level, attributes and 27 skills in index order (byte 24 Mercantile 10,
    ///     byte 25 Speechcraft 70, as his actor view shows them), health, magicka, fatigue, disposition, reputation,
    ///     rank and gold.
    /// </summary>
    [Fact]
    public void TheFullNpcLayoutIsReadForFiftyTwoBytes()
    {
        var data = Convert.FromHexString(
            "19005a3b426464364028270707072c110707360707070707072707461342423813330a464600c900760036013214090000000000");
        var nodes = Decode("NPC_", Sub("NAME", Z("caius cosades")), Sub("NPDT", data), Sub("FLAG", U32(10)));

        Assert.Null(Assert.Single(nodes, node => node.Label == "Data").Value);
        Assert.Equal(("25", "90", "40"), (Value(nodes, "Level"), Value(nodes, "Strength"), Value(nodes, "Luck")));
        Assert.Equal(("39", "51", "10", "70", "70"), (Value(nodes, "Block"), Value(nodes, "Marksman"),
            Value(nodes, "Mercantile"), Value(nodes, "Speechcraft"), Value(nodes, "Hand-to-Hand")));
        Assert.Equal(("201", "118", "310"),
            (Value(nodes, "Health"), Value(nodes, "Magicka"), Value(nodes, "Fatigue")));
        Assert.Equal(("50", "20", "9", "0"), (Value(nodes, "Disposition"), Value(nodes, "Reputation"),
            Value(nodes, "Rank"), Value(nodes, "Gold")));
    }

    /// <summary>
    ///     Murberius Harmevus' 12 bytes: level 10, disposition 50, reputation and rank 0, three unused bytes, gold 0.
    ///     Near miss: the full layout read over 12 bytes would take his disposition byte as an attribute.
    /// </summary>
    [Fact]
    public void TheAutocalculatedNpcLayoutIsReadForTwelveBytes()
    {
        var nodes = Decode("NPC_", Sub("NAME", Z("murberius harmevus")),
            Sub("NPDT", Convert.FromHexString("0a0032000073f7bf00000000")), Sub("FLAG", U32(0x18)));

        Assert.Equal(("10", "50", "0", "0", "0"), (Value(nodes, "Level"), Value(nodes, "Disposition"),
            Value(nodes, "Reputation"), Value(nodes, "Rank"), Value(nodes, "Gold")));
        Assert.DoesNotContain(nodes, node => node.Label is "Strength" or "Attributes" or "Skills");
    }

    /// <summary>
    ///     Three settings as Morrowind.esm stores them: sSkillMercantile's STRV (no terminating NUL),
    ///     iMaxActivateDist's INTV 192, fFatigueBase's FLTV 1.25; sKeyName_00 stores none.
    /// </summary>
    [Fact]
    public void AGameSettingShowsTheValueItStores()
    {
        var text = Decode("GMST", Sub("NAME", Encoding.ASCII.GetBytes("sSkillMercantile")),
            Sub("STRV", Encoding.ASCII.GetBytes("Mercantile")));
        var integer = Decode("GMST", Sub("NAME", Encoding.ASCII.GetBytes("iMaxActivateDist")),
            Sub("INTV", Convert.FromHexString("c0000000")));
        var real = Decode("GMST", Sub("NAME", Encoding.ASCII.GetBytes("fFatigueBase")),
            Sub("FLTV", Convert.FromHexString("0000a03f")));
        var none = Decode("GMST", Sub("NAME", Encoding.ASCII.GetBytes("sKeyName_00")));

        Assert.Equal("Mercantile", Value(text, "String Value"));
        Assert.Equal("192", Value(integer, "Integer Value"));
        Assert.Equal("1.25", Value(real, "Float Value"));
        Assert.Equal(["Editor ID"], none.Select(node => node.Label));
        Assert.DoesNotContain(text.Concat(integer).Concat(real), node => node.Label == "Value");
    }

    /// <summary>
    ///     Block, Enchant and Mercantile as Morrowind.esm stores them: each names only the use values the Construction
    ///     Set names (Block stores 1.0 in its three empty slots). Near miss: Mercantile's row read as Speechcraft's
    ///     would say "Successful persuasion".
    /// </summary>
    [Fact]
    public void ASkillNamesItsUseValuesAsTheConstructionSetDoes()
    {
        Assert.Equal(["Successful block: 2.5"],
            Uses(0, "0300000000000000000020400000803f0000803f0000803f"));
        Assert.Equal(["Recharge item: 5", "Use magic item: 0.1", "Create magic item: 5", "Cast When Strikes: 0"],
            Uses(9, "01000000010000000000a040cdcccc3d0000a04000000000"));
        Assert.Equal(["Successful bargain: 0.3", "Successful bribe: 1"],
            Uses(24, "06000000020000009a99993e0000803f0000803f0000803f"));
    }

    /// <summary>
    ///     The use table equals the Construction Set's own (TES Construction Set.exe of September 2002, md5
    ///     043c2249..., 27 rows at file offset 0x2A7E1C), read by TestOutput/matrix-plan-20261116/TES3-PLAIN-FIELDS/
    ///     oracle/cs_skill_uses.py: the SHA-256 of its rows, each its names joined by '|', joined by newlines.
    /// </summary>
    [Fact]
    public void TheUseTableIsTheConstructionSets()
    {
        var rows = string.Join("\n", Tes3RecordLabels.SkillUses.Select(uses => string.Join("|", uses)));

        Assert.Equal(27, Tes3RecordLabels.SkillUses.Length);
        Assert.Equal("cdc0a4ffe8fd20a03308b5b082db8c82d6e14d6e25b6d2413059f7fefaded7e5",
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rows))));
    }

    /// <summary>
    ///     A path grid of Morrowind.esm (the exterior Sadrith Mora at 17, 5: 12 points, 22 connections): each point's
    ///     position, whether it was placed by hand and how many points it joins, then each point's run of PGRC as long
    ///     as that count, as xEdit reads them. Point 1 joins 0, 2 and 3, and each of them joins it back.
    /// </summary>
    [Fact]
    public void APathGridShowsItsPointsAndWhereEachLeads()
    {
        var nodes = PathGrid(PathConnections);

        var points = Assert.Single(nodes, node => node.Label == "Points").Children;
        Assert.Equal(12, points.Count);
        var second = Flatten(points[1].Children).ToList();
        Assert.Equal("7034", Value(second, "X"));
        Assert.Equal("384", Value(second, "Y"));
        Assert.Equal("848", Value(second, "Z"));
        Assert.Equal("True (1)", Value(second, "User Created"));
        Assert.Equal("3", Value(second, "Connection Count"));
        var links = Assert.Single(nodes, node => node.Label == "Point Connections").Children;
        Assert.Equal(["1", "0, 2, 3", "1, 7", "1, 4", "3, 5", "4, 6", "5", "2, 8", "7, 9", "8, 10", "9, 11", "10"],
            links.Select(link => link.Value));
        Assert.DoesNotContain(nodes, node => node.IsRaw);
    }

    /// <summary>A connection list one connection short of the points' counts is not split: it stays raw.</summary>
    [Fact]
    public void AConnectionListThatDoesNotFitTheCountsStaysRaw()
    {
        var nodes = PathGrid(PathConnections[..^8]);

        var links = Assert.Single(nodes, node => node.Label == "Point Connections");
        var raw = Assert.Single(links.Children);
        Assert.True(raw.IsRaw);
        Assert.Equal("PGRC", raw.Label);
        Assert.Equal("<84 bytes>", raw.Value);
    }

    private const string PathPoints =
        "9b1b00000000000038030000010100007a1b0000800100005003000001030000a21a0000920200004a030000010200" +
        "00371d00007e020000db03000001020000351f00007c0200002d040000010200005d1f0000700400006604000001020000" +
        "e01f000075060000f604000001010000fd1800002b040000c302000001020000951700001f030000ad02000001020000" +
        "c7160000e1020000bb02000001020000dd1500002c0400000503000001020000af150000430500003a03000001010000";

    private const string PathConnections =
        "0100000000000000020000000300000001000000070000000100000004000000030000000500000004000000" +
        "060000000500000002000000080000000700000009000000080000000a000000090000000b0000000a000000";

    private static List<DecodedNode> PathGrid(string connections)
    {
        return Decode("PGRD", Sub("DATA", Convert.FromHexString("110000000500000000040c00")),
            Sub("NAME", Z("Sadrith Mora")), Sub("PGRP", Convert.FromHexString(PathPoints)),
            Sub("PGRC", Convert.FromHexString(connections)));
    }

    private static string[] Uses(int skill, string data)
    {
        var nodes = Decode("SKIL", Sub("INDX", U32((uint)skill)), Sub("SKDT", Convert.FromHexString(data)));
        var actions = Assert.Single(nodes, node => node.Label == "Actions");
        return [.. actions.Children.Select(use => $"{use.Label}: {use.Value}")];
    }

    private static string? Value(IEnumerable<DecodedNode> nodes, string label)
    {
        return Assert.Single(nodes, node => node.Label == label).Value;
    }

    private static List<DecodedNode> Decode(string signature, params RawSubrecord[] subrecords)
    {
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Morrowind);
        Assert.NotNull(schema);
        return [.. Flatten(SchemaRecordDecoder.Decode(schema[signature], subrecords, tes3Text: true))];
    }

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes)
    {
        return nodes.SelectMany(node => Flatten(node.Children).Prepend(node));
    }
}
