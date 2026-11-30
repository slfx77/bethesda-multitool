using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     <see cref="FalloutMessageReader.Find" /> looks each (list, number) up and collapses its white space once per
///     script (F12-COST-2, COST.md C3d), with the same text every time. Near misses: a cache keyed by the number
///     alone gives list 2's message list 1's text; a cache filled before the listed check gives an unlisted script
///     a text.
/// </summary>
public sealed class FalloutMessageReaderTextTests
{
    [Fact]
    public void EachListAndNumberIsLookedUpOnceAndKeepsItsOwnText()
    {
        var asked = new List<int>();
        var reader = Reader(listed: true, asked);

        Assert.Equal("Hello there.", reader.Find(1, 101));
        Assert.Equal("Another text.", reader.Find(2, 101));
        Assert.Equal("Hello there.", reader.Find(1, 101));
        Assert.Null(reader.Find(1, 999));
        Assert.Null(reader.Find(1, 999));
        Assert.Equal("Another text.", reader.Find(2, 101));

        Assert.Equal([1, 2, 1], asked);
    }

    [Fact]
    public void AnUnlistedScriptNeverAsksForAMessage()
    {
        var asked = new List<int>();
        var reader = Reader(listed: false, asked);

        Assert.Null(reader.Find(1, 101));
        Assert.Null(reader.Find(1, 101));

        Assert.Empty(asked);
    }

    private static FalloutMessageReader Reader(bool listed, List<int> asked)
    {
        var first = FalloutMessageFile.Parse(Encoding.Latin1.GetBytes("{101}{}{Hello   there.  }"), "ONE.MSG");
        var second = FalloutMessageFile.Parse(Encoding.Latin1.GetBytes("{101}{}{Another text.}"), "TWO.MSG");
        var file = FalloutScriptFile.Parse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Return())
            .Build(), "T.INT", BethesdaGame.Fallout2);
        var words = new FalloutConditionWords(file, FalloutScriptNames.None, [],
            FalloutDialogueViewFixtures.Strings);
        return new FalloutMessageReader(file, listed, list =>
        {
            asked.Add(list);
            return list switch
            {
                1 => first,
                2 => second,
                _ => null
            };
        }, new Dictionary<int, IReadOnlyList<int>>(), words);
    }
}
