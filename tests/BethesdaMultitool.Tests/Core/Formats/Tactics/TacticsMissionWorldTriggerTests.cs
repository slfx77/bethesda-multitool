using BethesdaMultitool.Core.Formats.Tactics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     A mission's <c>&lt;Trigger&gt;</c> chunks as TacticsMissionWorld reads them (TAC-RECORDS-2): the name, the dwords at
///     +4 and +8, the bytes at +0x25 and +0xC, and the two lists of class name + <c>&lt;esh&gt;</c> bag, the ACTIONS
///     first and the CONDITIONS second, as the writer FUN_00679a60 lays them out. Worlds come from
///     <see cref="TacticsMissionWorldBuilder" />, which no production writer shares.
/// </summary>
public sealed class TacticsMissionWorldTriggerTests
{
    private static readonly string[] ActionProperties = ["Variable", "Value"];

    private static readonly string[] TriggerNames = ["Exit Grid On", "before_first_tick"];

    /// <summary>
    ///     The default trigger keeps every stored field, its action <c>Set Variable</c> with its bag and its condition
    ///     <c>Always</c>. Near miss: the reader before TAC-RECORDS-2 took the first list for the conditions, which
    ///     would make <c>Always</c> an action and <c>Set Variable</c> a condition.
    /// </summary>
    [Fact]
    public void ATrigger_KeepsItsFieldsAndReadsTheActionsFirst()
    {
        var trigger = Assert.Single(Parse(new TacticsMissionWorldBuilder.Options()).Triggers);

        Assert.Equal("Exit Grid On", trigger.Name);
        Assert.Equal(4, trigger.Version);
        Assert.Equal(0x3F80_0000u, trigger.Word1);
        Assert.Equal(0u, trigger.Word2);
        Assert.Equal((byte)0, trigger.Byte1);
        Assert.Equal((byte)1, trigger.Byte2);
        Assert.Equal(string.Empty, trigger.Note);
        var action = Assert.Single(trigger.Actions);
        Assert.Equal("Set Variable", action.ClassName);
        Assert.Equal(ActionProperties, action.Properties.Select(property => property.Name));
        Assert.Equal("TRUE", TacticsCursor.PropertyText(action.Properties[1]));
        var condition = Assert.Single(trigger.Conditions);
        Assert.Equal("Always", condition.ClassName);
        Assert.Empty(condition.Properties);
    }

    /// <summary>
    ///     Triggers keep their stored order, and a trigger with neither list (143 retail ones) reads as one with two
    ///     empty lists, not as a failure. Near miss: the second trigger's count read as the first's lists.
    /// </summary>
    [Fact]
    public void Triggers_KeepTheirOrder_AndAnEmptyTriggerReads()
    {
        var empty = new TacticsMissionWorldBuilder.TriggerEntry("before_first_tick", 0x4000_0000, 0, 0, 0, [], []);

        var world = Parse(new TacticsMissionWorldBuilder.Options
        {
            Triggers = [TacticsMissionWorldBuilder.DefaultTrigger, empty]
        });

        Assert.Equal(TriggerNames, world.Triggers.Select(trigger => trigger.Name));
        Assert.Empty(world.Triggers[1].Actions);
        Assert.Empty(world.Triggers[1].Conditions);
        Assert.Equal(0x4000_0000u, world.Triggers[1].Word1);
    }

    /// <summary>A mission's entity that carries <c>EntPath</c> names its template; one without it names none.</summary>
    [Fact]
    public void AnEntity_NamesItsTemplateByEntPath()
    {
        var world = Parse(new TacticsMissionWorldBuilder.Options
        {
            Entities = [("Actor", 10f, 32f, 5f, "CORE_raider"), ("Light", 20f, 33f, 2f, "lamp")],
            EntityTemplatePaths = ["entities/Actors/raider.ent"]
        });

        Assert.Equal("entities/Actors/raider.ent", world.Entities[0].TemplatePath);
        Assert.Null(world.Entities[1].TemplatePath);
    }

    private static TacticsMissionWorld Parse(TacticsMissionWorldBuilder.Options options)
    {
        var bytes = TacticsSyntheticBytes.WorldContainer(TacticsMissionWorldBuilder.Build(options),
            TacticsMissionWorldBuilder.ContainerVersion);
        Assert.True(TacticsMissionFile.TryParse(bytes, "test.mis", out var mission, out var error), error);
        Assert.True(TacticsMissionWorld.TryParse(mission, out var world, out error), error);
        return world;
    }
}
