using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     A Morrowind cell names what it places by id alone, and a dialogue topic may have the id of the creature, the
///     person or the weapon it talks about ("mudcrab"). The base is the record that can stand in a cell. Tiny plugins
///     written by the test go through the real loader; <see cref="Tes3ScriptIdTests" /> has the same for scripts.
/// </summary>
public sealed class Tes3PlacedBaseTests
{
    private const string Id = "mudcrab";
    private const string Model = @"r\mudcrab.nif";

    /// <summary>
    ///     An object, then a topic of its id (the order of the masters), then a cell placing the id. Near miss: the
    ///     last record of any type (the topic's number, "REFR" for a creature and a person).
    /// </summary>
    [Theory]
    [InlineData("CREA", "ACRE")]
    [InlineData("NPC_", "ACHR")]
    [InlineData("WEAP", "REFR")]
    public async Task ATopicAfterAnObjectNeverBecomesAPlacedBase(string type, string placedType)
    {
        var (records, _) = await LoadAsync(Named(type), Topic("DIAL"), CellPlacing(Id));

        AssertBase(records, type, placedType);
    }

    /// <summary>The same with the topic first, and with other records that no cell places.</summary>
    [Theory]
    [InlineData("DIAL")]
    [InlineData("FACT")]
    [InlineData("SPEL")]
    public async Task ARecordThatIsNeverPlacedLeavesTheBaseAlone(string other)
    {
        var (before, _) = await LoadAsync(Topic(other), Named("CREA"), CellPlacing(Id));
        var (after, _) = await LoadAsync(Named("CREA"), Topic(other), CellPlacing(Id));

        AssertBase(before, "CREA", "ACRE");
        AssertBase(after, "CREA", "ACRE");
    }

    /// <summary>
    ///     A plugin that holds only the topic and places the id (a master's creature) leaves the base open, so the
    ///     load-order merge can fill it. Near miss: the topic as the base, and no fill.
    /// </summary>
    [Fact]
    public async Task ATopicAloneLeavesThePlacedBaseUnresolved()
    {
        var (records, _) = await LoadAsync(Topic("DIAL"), CellPlacing(Id));

        var placed = Placed(records);

        Assert.Equal(0u, placed.BaseFormId);
        Assert.Null(placed.ModelPath);
        Assert.Equal(Id, placed.BaseEditorId);
    }

    private static void AssertBase(RecordCollection records, string type, string placedType)
    {
        var placed = Placed(records);
        var stored = Nth(records, type, 0);
        Assert.Equal((stored.FormId, placedType, Model), (placed.BaseFormId, placed.RecordType, placed.ModelPath));
        Assert.Equal(Model, records.ModelPathIndex[stored.FormId]);
        Assert.Single(records.ModelPathIndex);
    }

    private static PlacedReference Placed(RecordCollection records)
    {
        return Assert.Single(records.Cells.SelectMany(static cell => cell.PlacedObjects));
    }

    private static byte[] Named(string type)
    {
        return Record(type, ("NAME", Z(Id)), ("MODL", Z(Model)));
    }

    private static byte[] Topic(string type)
    {
        return Record(type, ("NAME", Z(Id)), ("DATA", [0]));
    }
}
