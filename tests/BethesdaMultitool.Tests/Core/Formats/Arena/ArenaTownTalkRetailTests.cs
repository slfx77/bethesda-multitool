using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>Arena's town conversation as the Dialogue tab opens it from the CD, Steam and the v1.04 floppy.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaTownTalkRetailTests
{
    private const string CdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    // An independent Python reader of TEMPLATE.DAT's bytes (AR-TOWN-TALK/oracle/town.py) listed every variant of the
    // town menus' entries as "menu TAB key TAB variant TAB text" lines; the same on all three releases.
    private const string ListingSha256 = "51dc862e3e79f007c46e166fa576beadcf8fd9f9609d6e59468b5a42c24d8bee";

    private static readonly string[] MenuCodes = ["who", "where", "rumors", "tavern"];

    [Theory]
    [InlineData("CD")]
    [InlineData("Steam")]
    [InlineData("Disk 1")]
    public void TownMenusListEveryVariantTheGameCanShow(string release)
    {
        var path = Require(release);
        var token = TestContext.Current.CancellationToken;
        var view = ArenaDialogueView.Read(path, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), token);
        var picker = DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Arena);
        Assert.Equal(["Who are you?", "Where is...", "Rumors", "Tavern keeper's rumors", "Equipment store",
                "Mages Guild", "Tavern", "Selling to a merchant", "Artifact informant", "Artifact informant on return"],
            picker.Groups.Select(group => group.QuestName));

        var listing = new StringBuilder();
        var counts = new List<(int Topics, int Rows)>();
        foreach (var group in picker.Groups.Take(4))
        {
            var rows = 0;
            foreach (var entry in DialogueQuestTopicIndex.InPickerOrder(group.Topics, entry => entry.Topic))
            {
                var topic = Assert.IsType<ArenaTownTalkTopic>(entry.Topic.Topic!.Classic);
                foreach (var row in entry.Lines)
                {
                    var line = Assert.IsType<ArenaTownTalkLine>(row.Info.Classic);
                    Assert.Equal(line.Text, Assert.Single(row.Info.Responses).Text);
                    listing.Append(CultureInfo.InvariantCulture,
                        $"{MenuCodes[(int)topic.Menu - 1]}\t{topic.Entry.Key:D4}\t{line.Variant}\t{line.Text}\n");
                    rows++;
                }
            }

            counts.Add((group.Topics.Count, rows));
        }

        Assert.Equal([(30, 162), (3, 24), (35, 182), (17, 119)], counts);
        Assert.Equal(ListingSha256,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(listing.ToString()))));

        // #0118 is the only person entry with seven variants; #0185, the town rumor, has 29.
        var who = picker.Groups[0].Topics;
        Assert.Equal(7, who.Single(entry => entry.Topic.TopicName == "Jester · Met before").Lines.Count);
        Assert.Equal(29, picker.Groups[2].Topics.Single(entry => entry.Topic.TopicName == "General · Town rumor")
            .Lines.Count);
        Assert.Equal("I have no idea where that is. Sorry.",
            Assert.Single(picker.Groups[1].Topics[2].Lines[0].Info.Responses).Text);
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
