using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>Pins the race names actor captions read: FULL name first, then Editor ID, from the collection being browsed.</summary>
public sealed class ActorRaceNamesTests
{
    /// <summary>The FULL name wins, a blank FULL name falls back to the Editor ID, and a race with neither is absent.</summary>
    [Fact]
    public void TheFullNameWinsAndBlankNamesFallBack()
    {
        var records = new RecordCollection
        {
            Races =
            [
                new RaceRecord { FormId = 0x19, EditorId = "Caucasian", FullName = "Caucasian Full" },
                new RaceRecord { FormId = 0x1A, EditorId = "Ghoul", FullName = " " },
                new RaceRecord { FormId = 0x1B }
            ]
        };

        var names = ActorRaceNames.Build(records);

        Assert.Equal("Caucasian Full", names[0x19]);
        Assert.Equal("Ghoul", names[0x1A]);
        Assert.False(names.ContainsKey(0x1B));
    }

    /// <summary>
    ///     The lookup follows the collection the tab browses now: none names nothing, and a new collection (a new analysis,
    ///     the semantic parse finishing) replaces the table.
    /// </summary>
    [Fact]
    public void TheTableFollowsTheCurrentCollection()
    {
        RecordCollection? current = null;
        var races = new ActorRaceNames(() => current);

        Assert.Null(races.Resolve(0x19));
        current = new RecordCollection { Races = [new RaceRecord { FormId = 0x19, EditorId = "First" }] };
        Assert.Equal("First", races.Resolve(0x19));
        current = new RecordCollection { Races = [new RaceRecord { FormId = 0x19, EditorId = "Second" }] };
        Assert.Equal("Second", races.Resolve(0x19));
        Assert.Null(races.Resolve(0x20));
    }
}
