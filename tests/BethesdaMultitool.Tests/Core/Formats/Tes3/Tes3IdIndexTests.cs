using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The typed editor-id index of the Morrowind links (<see cref="Tes3IdIndex" />): an id resolves only in the
///     record types its field names, case-insensitively, the last loaded definition wins, and the display says how
///     the reference resolved.
/// </summary>
public sealed class Tes3IdIndexTests
{
    /// <summary>Near miss: an untyped id map (the parser's idToFormId) gives the DIAL, 0x20.</summary>
    [Fact]
    public void AnIdResolvesInItsFieldsTypesOnly()
    {
        var index = Tes3IdIndex.For(Collection(
            Record("NPC_", 0x00000010, "caius cosades", "Caius Cosades"),
            Record("DIAL", 0x00000020, "Caius Cosades", null)));

        var resolution = index.Resolve("CAIUS COSADES", ["NPC_"]);

        Assert.Equal(0x00000010u, resolution.FormId);
        Assert.Equal("NPC_", resolution.RecordType);
        Assert.Equal("Caius Cosades", index.Display(resolution));
    }

    /// <summary>Near miss: the first definition (file order) winning instead of the last loaded one.</summary>
    [Fact]
    public void TheLastLoadedDefinitionWins()
    {
        var index = Tes3IdIndex.For(Collection(
            Record("NPC_", 0x01000003, "fargoth", "Fargoth"),
            Record("NPC_", 0x00000005, "fargoth", "Fargoth")));

        var resolution = index.Resolve("fargoth", ["NPC_"]);

        Assert.Equal(0x01000003u, resolution.FormId);
        Assert.Equal(2, resolution.Definitions);
        Assert.Equal("Fargoth (last of 2 definitions)", index.Display(resolution));
    }

    [Fact]
    public void TheDisplayNamesTheTargetAndTheId()
    {
        var index = Tes3IdIndex.For(Collection(
            Record("CLAS", 0x00000001, "Monk Service", "Monk"),
            Record("BODY", 0x00000002, "b_n_imperial_m_head_01", "Imperial"),
            Record("LEVI", 0x00000003, "random gold", null)));

        Assert.Equal("Monk (Monk Service)", index.Display(index.Resolve("Monk Service", ["CLAS"])));
        Assert.Equal("b_n_imperial_m_head_01", index.Display(index.Resolve("b_n_imperial_m_head_01", ["BODY"])));
        Assert.Equal("random gold", index.Display(index.Resolve("random gold", ["LEVI"])));
    }

    [Fact]
    public void AnUnknownIdIsShownAsStoredWithoutALink()
    {
        var index = Tes3IdIndex.For(Collection(Record("NPC_", 0x00000001, "fargoth", "Fargoth")));

        var resolution = index.Resolve("nobody", ["NPC_", "CREA"]);

        Assert.Null(resolution.FormId);
        Assert.Equal("nobody (not found)", index.Display(resolution));
    }

    /// <summary>A deleted winner resolves to nothing. Near miss: a link to the deleted record (0x01000003).</summary>
    [Fact]
    public void ADeletedWinnerIsShownAsDeletedWithoutALink()
    {
        var deleted = Record("NPC_", 0x01000003, "fargoth", "Fargoth") with
        {
            Tes3 = new Tes3RecordData { Deleted = true }
        };
        var index = Tes3IdIndex.For(Collection(Record("NPC_", 0x00000005, "fargoth", "Fargoth"), deleted));

        var resolution = index.Resolve("fargoth", ["NPC_"]);

        Assert.Null(resolution.FormId);
        Assert.True(resolution.Deleted);
        Assert.Equal("fargoth (deleted)", index.Display(resolution));
    }

    /// <summary>
    ///     A resolved reference shows the id as the winner stores it. Near misses: the reference's own case
    ///     ("Monk (monk service)", "RANDOM GOLD").
    /// </summary>
    [Fact]
    public void AResolvedReferenceShowsTheWinnersStoredId()
    {
        var index = Tes3IdIndex.For(Collection(
            Record("CLAS", 0x00000001, "Monk Service", "Monk"),
            Record("LEVI", 0x00000003, "random gold", null)));

        Assert.Equal("Monk (Monk Service)", index.Display(index.Resolve("monk service", ["CLAS"])));
        Assert.Equal("random gold", index.Display(index.Resolve("RANDOM GOLD", ["LEVI"])));
    }

    /// <summary>
    ///     Near misses: the highest-FormID rule applied to cells links the second Balmora; the reference's own case
    ///     ("balmora") shown instead of the cell's.
    /// </summary>
    [Fact]
    public void CellsResolveByNameAndLinkTheFirst()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            Cells =
            [
                new CellRecord { FormId = 0x00000031, EditorId = "Balmora" },
                new CellRecord { FormId = 0x00000030, EditorId = "Balmora" },
                new CellRecord { FormId = 0x00000032, EditorId = "[1,2]" }
            ]
        };
        var index = Tes3IdIndex.For(records);

        var resolution = index.Resolve("balmora", ["CELL"]);

        Assert.Equal(0x00000030u, resolution.FormId);
        Assert.Equal("Balmora (2 cells of this name)", index.Display(resolution));
        Assert.Null(index.Resolve("[1,2]", ["CELL"]).FormId);
    }

    private static RecordCollection Collection(params GenericEsmRecord[] records)
    {
        return new RecordCollection { IsTes3 = true, GenericRecords = [.. records] };
    }

    private static GenericEsmRecord Record(string type, uint formId, string editorId, string? name)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = type,
            EditorId = editorId,
            FullName = name,
            Tes3 = Tes3RecordData.Empty
        };
    }
}
