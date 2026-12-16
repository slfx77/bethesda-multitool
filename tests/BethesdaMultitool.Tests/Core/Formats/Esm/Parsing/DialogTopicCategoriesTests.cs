using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     A topic of Skyrim, Fallout 4, Fallout 76 or Starfield is named by its game's own category, not by the topic
///     types of Oblivion, Fallout 3 and New Vegas, whose numbers mean other things.
/// </summary>
public sealed class DialogTopicCategoriesTests
{
    /// <summary>
    ///     Each game's names are those of its generated schema, which the record view shows for the same byte. Near
    ///     miss: Fallout 4's list for Fallout 76, whose 4 is Detection and not Favor.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void Names_AreTheSchemas(BethesdaGame game)
    {
        var records = game switch
        {
            BethesdaGame.Skyrim => SkyrimSchema.Records,
            BethesdaGame.Fallout4 => Fallout4Schema.Records,
            BethesdaGame.Fallout76 => Fallout76Schema.Records,
            _ => StarfieldSchema.Records
        };
        var topic = Assert.Single(records, record => record.Signature == "DIAL");
        var category = Assert.Single(topic.Members.SelectMany(Fields), field => field.Name == "Category");

        Assert.Equal(category.InlineEnum!.Members.Select(member => member.Label),
            Enumerable.Range(0, 8).Select(value => DialogTopicCategories.NameOf(game, (byte)value)));
        Assert.Equal("Unknown (8)", DialogTopicCategories.NameOf(game, 8));
    }

    /// <summary>The topic readers keep the stored category and name it by their game.</summary>
    /// <param name="game">The game.</param>
    /// <param name="category">The category as stored.</param>
    /// <param name="name">Its name.</param>
    /// <param name="typeName">What the topic types of the older games call the same number.</param>
    [Theory]
    [InlineData(BethesdaGame.Skyrim, 2, "Scene", "Combat")]
    [InlineData(BethesdaGame.Skyrim, 3, "Combat", "Persuasion")]
    [InlineData(BethesdaGame.Skyrim, 7, "Miscellaneous", "Radio")]
    [InlineData(BethesdaGame.Fallout4, 0, "Player", "Topic")]
    [InlineData(BethesdaGame.Fallout4, 4, "Favor", "Detection")]
    [InlineData(BethesdaGame.Fallout4, 7, "Miscellaneous", "Radio")]
    [InlineData(BethesdaGame.Fallout76, 4, "Detection", "Detection")]
    [InlineData(BethesdaGame.Fallout76, 5, "Miscellaneous", "Service")]
    [InlineData(BethesdaGame.Fallout76, 7, "Unknown 7", "Radio")]
    [InlineData(BethesdaGame.Starfield, 2, "Scene", "Combat")]
    public void Topics_AreNamedByTheirGamesCategory(BethesdaGame game, byte category, string name, string typeName)
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game });

        var topic = DialogueExtractors.For(game).BuildTopic(0x100, "Topic",
            [new("DATA", [0, category, 0, 0])], false, context);

        Assert.Equal(category, topic.TopicType);
        Assert.Equal(name, topic.TopicTypeName);
        Assert.Equal(typeName, new DialogTopicRecord { TopicType = category }.TopicTypeName);
    }

    /// <summary>A game that stores a topic type has no category name to give.</summary>
    [Fact]
    public void GamesWithTopicTypes_HaveNoCategories()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DialogTopicCategories.NameOf(BethesdaGame.FalloutNewVegas, 0));
    }

    private static IEnumerable<FieldDef> Fields(MemberDef member)
    {
        return member switch
        {
            FieldDef field => [field],
            StructDef structure => structure.Members.SelectMany(Fields),
            _ => []
        };
    }
}
