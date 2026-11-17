using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     Look 27's L2: the Dialogue picker no longer draws the plain kind "Topic" beside a topic under a quest row (the
///     name takes the room), but its accessible name still says it. EsmBrowserNode holds no UI API, so the test project
///     compiles it directly.
/// </summary>
public sealed class PickerTopicRowNameTests
{
    /// <summary>
    ///     A topic row with only a spoken detail is named "Heirloom, Topic, 3 responses" while it draws no detail; a
    ///     drawn detail wins over a spoken one. Near miss: "Heirloom, 3 responses" (the kind lost from the name), or
    ///     the kind said twice.
    /// </summary>
    [Fact]
    public void A_spoken_detail_is_said_and_not_drawn()
    {
        var plain = new EsmBrowserNode
        {
            DisplayName = "Heirloom",
            SpokenDetail = "Topic",
            Count = 3,
            CountText = "3",
            CountWords = "3 responses",
            NodeType = "Record"
        };
        var drawn = new EsmBrowserNode
        {
            DisplayName = "Combat",
            Detail = "Combat",
            SpokenDetail = "Topic",
            CountWords = "2 responses",
            NodeType = "Record"
        };

        Assert.Null(plain.Detail);
        Assert.Equal("Heirloom, Topic, 3 responses", plain.ToString());
        Assert.Equal("Combat, Combat, 2 responses", drawn.ToString());
    }
}
