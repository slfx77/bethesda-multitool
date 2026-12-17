using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>The six dialogue tables as stored on the Arena releases and opened by the Dialogue tab.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaHaggleTextRetailTests
{
    private const string CdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    // SHA-256 of each complete NUL-delimited file, measured independently on the CD, Steam and v1.04.
    private static readonly (ArenaHaggleKind Kind, string Name, int Rows, string Sha256)[] Files =
    [
        (ArenaHaggleKind.Equip, "EQUIP.DAT", 75, "26ab5ca3323be763f76713476818229d4106ae4da6b33ce166edeb21dc17bb99"),
        (ArenaHaggleKind.MagesGuild, "MUGUILD.DAT", 75, "01c099c7db29580e3f68a91730c37c38aed768c83507a0c3b56c569f303f696c"),
        (ArenaHaggleKind.Tavern, "TAVERN.DAT", 75, "37a7c82214315953b34e8c136c059279e6421a7f8ed0e6689b28fdcb807d49cf"),
        (ArenaHaggleKind.Selling, "SELLING.DAT", 75, "ddacea79a86c48e43b8ff158859ffb7322767e7698fc693a112f651dd5eed2f3"),
        (ArenaHaggleKind.Artifact1, "ARTFACT1.DAT", 240, "1886de98f3dd678b2feed929d4626b4e7171fca77fa11e28037b986baa02909a"),
        (ArenaHaggleKind.Artifact2, "ARTFACT2.DAT", 240, "082190e7c81a9e2daaaedc5305b0eb3aaea8f2992cb9c353f6c8963893a2d497")
    ];

    private static readonly string[] EquipmentCodes = ["%n", "%i", "%mm"];
    private static readonly string[] AllShopCodes = ["%i", "%mm", "%n"];
    private static readonly string[] FirstInformantCodes = ["%cn", "%ra", "%an", "%cn2", "%oap"];
    private static readonly string[] SecondInformantCodes = ["%ra", "%ap"];

    /// <summary>
    ///     Opens each release independently. Checks all 780 stored strings against the file digests, then visits the
    ///     displayed INFO for each source slot, including the repeated placeholder strings and repeated informant text.
    /// </summary>
    [Theory]
    [InlineData("CD")]
    [InlineData("Steam")]
    [InlineData("Disk 1")]
    public void DialogueShowsEachStoredVariantUnderItsTableAndSituation(string release)
    {
        var path = Require(release);
        var token = TestContext.Current.CancellationToken;
        var tables = ArenaDialogueInstall.Read(path, token).ToDictionary(table => table.Kind);
        var view = ArenaDialogueView.Read(path, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), token);

        Assert.Equal(Files.Length, tables.Count);
        Assert.Equal(Files.Length + ArenaTownTalk.Menus.Count, view.Tree.QuestTrees.Count);
        foreach (var (kind, name, rows, sha256) in Files)
        {
            var table = tables[kind];
            Assert.Equal(rows, table.Lines.Count);
            // Every character measured on these releases is ASCII, including odd spellings and the stored LF breaks.
            var bytes = Encoding.UTF8.GetBytes(string.Join("\0", table.Lines) + "\0");
            Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));

            var quest = Assert.Single(view.Tree.QuestTrees.Values, node => view.Names.GetEditorId(node.QuestFormId) == name);
            var informant = kind is ArenaHaggleKind.Artifact1 or ArenaHaggleKind.Artifact2;
            Assert.Equal(informant ? 80 : 5, quest.Topics.Count);
            var rowsPerTopic = informant ? 3 : 15;
            for (var topic = 0; topic < quest.Topics.Count; topic++)
            {
                var chain = quest.Topics[topic].InfoChain;
                Assert.Equal(rowsPerTopic, chain.Count);
                for (var row = 0; row < chain.Count; row++)
                {
                    var index = topic * rowsPerTopic + row;
                    var stored = table.Lines[index];
                    var info = chain[row].Info;
                    Assert.Equal(index.ToString(CultureInfo.InvariantCulture), info.Classic!.Label);
                    Assert.Equal(stored.Replace('\n', ' '), Assert.Single(info.Responses).Text);
                    Assert.Equal(kind == ArenaHaggleKind.MagesGuild && row < 6, stored == "?");
                    Assert.Equal(informant && topic % 5 == 1 && row > 0, stored == "!");
                }
            }
        }

        var shopCodes = tables.Values.Where(table => !table.IsInformant).SelectMany(table => table.Lines)
            .SelectMany(ArenaHaggleText.Codes).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Assert.Equal(AllShopCodes, shopCodes);
        Assert.Equal(EquipmentCodes, ArenaHaggleText.Codes(
            tables[ArenaHaggleKind.Equip].ShopLine(0, 2, 0)));
        // The two informants share 186 of 240 source slots. At artifact 15, situation 0, variant 1,
        // the first includes the numbered code %cn2 and the second uses %ap.
        Assert.Equal(FirstInformantCodes, ArenaHaggleText.Codes(
            tables[ArenaHaggleKind.Artifact1].InformantLine(15, 0, 1)));
        Assert.Equal(SecondInformantCodes, ArenaHaggleText.Codes(
            tables[ArenaHaggleKind.Artifact2].InformantLine(15, 0, 1)));
    }

    /// <summary>Reads the original Disk 1 image as an install and compares every stored line with the loose CD bytes.</summary>
    [Fact]
    public void Disk1InstallerStringsMatchEveryLooseCdTableInOrder()
    {
        var cd = Require("CD");
        var disk1 = Require("Disk 1");
        var tables = ArenaDialogueInstall.Read(disk1, TestContext.Current.CancellationToken)
            .ToDictionary(table => table.Kind);
        Assert.Equal(Files.Length, tables.Count);
        foreach (var (kind, fileName, rows, _) in Files)
        {
            var bytes = File.ReadAllBytes(Path.Combine(cd, fileName));
            Assert.Equal((byte)0, bytes[^1]);
            var lines = Encoding.ASCII.GetString(bytes, 0, bytes.Length - 1).Split('\0');
            Assert.Equal(rows, lines.Length);
            Assert.Equal(lines, tables[kind].Lines);
        }
    }

    private static string Require(string release)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = release switch
        {
            "CD" => RealAssetPaths.SampleDirectory(CdBuild),
            "Steam" => RealAssetPaths.Classics.Arena(),
            "Disk 1" => RealAssetPaths.Classics.ArenaFloppyImage(1),
            _ => throw new ArgumentOutOfRangeException(nameof(release))
        };
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Arena " + release));
        return path;
    }
}
