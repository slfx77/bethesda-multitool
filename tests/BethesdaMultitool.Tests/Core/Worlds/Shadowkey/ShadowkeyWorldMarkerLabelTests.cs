using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The label a Shadowkey placement is shown by (<see cref="ShadowkeyWorldMarkers" />, owner card 2026-10-28, choice 5):
///     a row whose Init calls SetName with an id other than 14 ("Unnamed") reads its in-game name followed by its script
///     stem in parentheses, the stem the stored <c>.ent</c> field after its last <c>\</c> or <c>/</c> without <c>.s</c>,
///     not case-folded, omitted when it repeats the name; every other row keeps the script, entity, instance fallback.
///     Each case is a hand-built row and state, so every expected text is a literal.
/// </summary>
public sealed class ShadowkeyWorldMarkerLabelTests
{
    /// <summary>
    ///     A named row reads "name (stem)", the stem as stored. Near misses: the name alone, the folded "Examine (chest01)",
    ///     the field with its folder "Examine (Crypt2\Chest01)" and with its extension "Examine (Chest01.S)".
    /// </summary>
    [Fact]
    public void ANamedRow_ShowsItsStoredScriptStemAfterTheName()
    {
        var label = ShadowkeyWorldMarkers.PlacementLabel(Row(@"Crypt2\Chest01.S"), null, State(15, "Examine"));

        Assert.Equal("Examine (Chest01)", label);
        Assert.NotEqual("Examine", label);
        Assert.NotEqual("Examine (chest01)", label);
        Assert.NotEqual(@"Examine (Crypt2\Chest01)", label);
        Assert.NotEqual("Examine (Chest01.S)", label);
    }

    /// <summary>A stem equal to the name ignoring case is not repeated: "Door", not "Door (door)".</summary>
    [Fact]
    public void ANamedRow_WhoseStemRepeatsTheName_ShowsTheNameOnce()
    {
        var label = ShadowkeyWorldMarkers.PlacementLabel(Row("door.s"), null, State(16, "Door"));

        Assert.Equal("Door", label);
        Assert.NotEqual("Door (door)", label);
    }

    /// <summary>
    ///     Two rows sharing the in-game name "Examine" read their own scripts and differ (near miss: the name alone on
    ///     both). This overload has no zone, so the rule appending the stem only to shared names is pinned out by
    ///     ShadowkeyWorldMapDocumentTests.Alpha_PlacesEveryRowInItsCategory, whose two names are distinct.
    /// </summary>
    [Fact]
    public void TwoRowsSharingAName_AreToldApartByTheirScripts()
    {
        var first = ShadowkeyWorldMarkers.PlacementLabel(Row("chest01.s"), null, State(15, "Examine"));
        var second = ShadowkeyWorldMarkers.PlacementLabel(Row("chest02.s"), null, State(15, "Examine"));

        Assert.Equal("Examine (chest01)", first);
        Assert.Equal("Examine (chest02)", second);
        Assert.NotEqual(first, second);
    }

    /// <summary>
    ///     A row whose Init sets no name (or that has no state) keeps today's label, its script stem: "chest01", not
    ///     "Unnamed (chest01)".
    /// </summary>
    [Fact]
    public void AnUnnamedRow_KeepsTodaysLabel()
    {
        var row = Row("chest01.s");

        var label = ShadowkeyWorldMarkers.PlacementLabel(row, null, State(null, "Unnamed"));

        Assert.Equal("chest01", label);
        Assert.NotEqual("Unnamed (chest01)", label);
        Assert.Equal("chest01", ShadowkeyWorldMarkers.PlacementLabel(row, null, null));
    }

    /// <summary>
    ///     An Init that calls SetName(14) gives the creation default "Unnamed", the name a SetName-less row also has, so the
    ///     row reads like one: "chest01", equal to <see cref="AnUnnamedRow_KeepsTodaysLabel" />'s label. Near misses:
    ///     "Unnamed (chest01)" and today's "Unnamed".
    /// </summary>
    [Fact]
    public void ARowWhoseInitSetsTheDefaultName_ReadsLikeAnUnnamedOne()
    {
        var row = Row("chest01.s");
        var state = State(ShadowkeyPlacementState.DefaultNameId, "Unnamed");
        Assert.True(state.IsNamed);

        var label = ShadowkeyWorldMarkers.PlacementLabel(row, null, state);

        Assert.Equal("chest01", label);
        Assert.Equal(ShadowkeyWorldMarkers.PlacementLabel(row, null, State(null, "Unnamed")), label);
        Assert.NotEqual("Unnamed (chest01)", label);
        Assert.NotEqual("Unnamed", label);
    }

    /// <summary>
    ///     The default name is decided by its id, not by its text: id 14 with another text still reads like an unnamed
    ///     row, and another id whose text happens to be "Unnamed" is a named row. Near miss: a rule that compares the
    ///     text with "Unnamed" gives "Placeholder (chest01)" and "chest01".
    /// </summary>
    [Fact]
    public void TheDefaultName_IsDecidedByItsId_NotByItsText()
    {
        var row = Row("chest01.s");
        var defaultIdOtherText = State(ShadowkeyPlacementState.DefaultNameId, "Placeholder");
        var otherIdDefaultText = State(20, "Unnamed");

        Assert.Equal("chest01", ShadowkeyWorldMarkers.PlacementLabel(row, null, defaultIdOtherText));
        Assert.Equal("Unnamed (chest01)", ShadowkeyWorldMarkers.PlacementLabel(row, null, otherIdDefaultText));
    }

    /// <summary>A named row whose name is empty, or not resolved, keeps today's label: "chest01", not " (chest01)".</summary>
    [Fact]
    public void ANamedRowWithAnEmptyName_KeepsTodaysLabel()
    {
        var row = Row("chest01.s");

        Assert.Equal("chest01", ShadowkeyWorldMarkers.PlacementLabel(row, null, State(3, string.Empty)));
        Assert.Equal("chest01", ShadowkeyWorldMarkers.PlacementLabel(row, null, State(3, null)));
    }

    /// <summary>
    ///     The stem keeps the stored text: an empty field and a bare folder give none, a field that is only ".s" keeps it
    ///     (nothing would remain), the extension goes in any case, the folder after either separator.
    /// </summary>
    [Theory]
    [InlineData("", null)]
    [InlineData(".s", ".s")]
    [InlineData("a/b.S", "b")]
    [InlineData(@"a\B.s", "B")]
    [InlineData("door", "door")]
    [InlineData(@"x\", null)]
    public void ScriptStem_KeepsTheStoredText(string field, string? expected)
    {
        Assert.Equal(expected, ShadowkeyWorldMarkers.ScriptStem(field));
    }

    /// <summary>
    ///     The two-argument label is unchanged by the refactor: with no script field the entity's name without its "!"
    ///     ("rock"), with one the stem ("Goblin", not "monsters\Goblin" or "Goblin.s").
    /// </summary>
    [Fact]
    public void TheTwoArgumentLabel_IsUnchanged()
    {
        var rock = new ShadowkeyEntityDef(300, 0, 1, "!rock");

        Assert.Equal("rock", ShadowkeyWorldMarkers.PlacementLabel(Row(string.Empty), rock));
        Assert.Equal("Goblin", ShadowkeyWorldMarkers.PlacementLabel(Row(@"m\Goblin.s"), rock));
    }

    private static ShadowkeyEntity Row(string script)
    {
        return new ShadowkeyEntity(0, 0, 0, 0, 0, 0, 256, 100, "inst", script);
    }

    private static ShadowkeyPlacementState State(ushort? nameId, string? name)
    {
        return new ShadowkeyPlacementState(0, true, false, ShadowkeyScriptStatus.Loaded, "x.s",
            ShadowkeyInitState.None with { NameId = nameId }, 0, true, 0, 256,
            nameId ?? ShadowkeyPlacementState.DefaultNameId, name, 0, false, []);
    }
}
