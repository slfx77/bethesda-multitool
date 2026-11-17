using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     A TES3 SCPT has no NAME: its id is the first 32 bytes of its SCHD, zero-padded (measured on Morrowind.esm:
///     632 of 632 SCPT records, MW-ACTORS-PLAN design/scripts/mw_scpt_ids_out.txt). The id resolves script
///     references by type and never a placed reference's base. Tiny plugins written by the test go through the real
///     loader (<see cref="Tes3PluginBytes" />).
/// </summary>
public sealed class Tes3ScriptIdTests
{
    private const string LongScriptName = "ThirtyTwoCharacterScriptNameAbcd";
    private const string ChestId = "chest_small_01";
    private const string ChestModel = @"o\contain_chest_small_01.nif";

    /// <summary>
    ///     The SCHD name is the id, also when it fills all 32 bytes; a 20-byte SCHD gives none and loads; a record
    ///     with a NAME keeps it although it carries a SCHD. Near misses: no id for a SCPT (the defect the look of
    ///     November 16 found); all 52 bytes read as the name (the long name would gain the 0x01 of the next field);
    ///     no length check (the 20-byte SCHD would give "ShortScript"); SCHD read for every type (the MISC would be
    ///     "WrongName").
    /// </summary>
    [Fact]
    public async Task ScriptIdsComeFromSchd()
    {
        var (records, _) = await LoadAsync(
            Record("SCPT", ("SCHD", Schd("SpyMasterScript")), ("SCTX", Z("Begin SpyMasterScript"))),
            Record("SCPT", ("SCHD", Schd(LongScriptName))),
            Record("SCPT", ("SCHD", Schd("ShortScript", 20))),
            Record("MISC", ("NAME", Z("misc_thing")), ("SCHD", Schd("WrongName"))));

        Assert.Equal("SpyMasterScript", Nth(records, "SCPT", 0).EditorId);
        Assert.Equal(LongScriptName, Nth(records, "SCPT", 1).EditorId);
        Assert.Null(Nth(records, "SCPT", 2).EditorId);
        Assert.Equal("misc_thing", Nth(records, "MISC", 0).EditorId);
    }

    /// <summary>
    ///     An NPC_ SCRI written in another case links to the script through the resolver the record views use
    ///     (<see cref="Tes3ReferenceFields.Targets" /> and <see cref="Tes3IdIndex" />, which index the records by
    ///     type themselves). Near miss: the view's "spymasterscript (not found)".
    /// </summary>
    [Fact]
    public async Task AScriptReferenceResolvesToTheScript()
    {
        var (records, _) = await LoadAsync(
            Tes3PluginBytes.Script("SpyMasterScript"),
            Record("NPC_", ("NAME", Z("caius cosades")), ("FNAM", Z("Caius Cosades")),
                ("SCRI", Z("spymasterscript"))));
        var npc = Nth(records, "NPC_", 0);
        var script = Nth(records, "SCPT", 0);
        var ids = Tes3IdIndex.For(records);
        var targets = Tes3ReferenceFields.Targets("NPC_", "SCRI", "Script");

        Assert.NotNull(targets);
        var resolution = ids.Resolve(npc.Tes3?.Actor?.Script, targets);

        Assert.Equal(script.FormId, resolution.FormId);
        Assert.Equal("SCPT", resolution.RecordType);
        Assert.Equal("SpyMasterScript", ids.Display(resolution));
    }

    /// <summary>
    ///     A CONT, then a SCPT of the same id, then a cell placing that id: the reference's base is the CONT
    ///     (FormID, type, model), as in the same plugin whose script has another id. Near miss: script ids in the
    ///     id-only maps, the last definition winning (the base would be the script's FormID).
    /// </summary>
    [Fact]
    public async Task AScriptAfterAnObjectNeverBecomesAPlacedBase()
    {
        var (records, _) = await LoadAsync(Container(), Tes3PluginBytes.Script(ChestId), CellPlacing(ChestId));
        var (renamed, _) = await LoadAsync(Container(), Tes3PluginBytes.Script("other_script"), CellPlacing(ChestId));

        var placed = Placed(records);

        Assert.Equal(Nth(records, "CONT", 0).FormId, placed.BaseFormId);
        Assert.Equal("REFR", placed.RecordType);
        Assert.Equal(ChestModel, placed.ModelPath);
        Assert.Equal(Base(Placed(renamed)), Base(placed));
    }

    /// <summary>
    ///     The same with the SCPT first in the file. Near miss: script ids in the id-only maps, the first definition
    ///     winning (TryAdd).
    /// </summary>
    [Fact]
    public async Task AScriptBeforeAnObjectNeverBecomesAPlacedBase()
    {
        var (records, _) = await LoadAsync(Tes3PluginBytes.Script(ChestId), Container(), CellPlacing(ChestId));
        var (renamed, _) = await LoadAsync(Tes3PluginBytes.Script("other_script"), Container(), CellPlacing(ChestId));

        var placed = Placed(records);

        Assert.Equal(Nth(records, "CONT", 0).FormId, placed.BaseFormId);
        Assert.Equal(ChestModel, placed.ModelPath);
        Assert.Equal(Base(Placed(renamed)), Base(placed));
    }

    /// <summary>
    ///     A plugin that defines only the SCPT and places the id (a master's object, absent here): the base stays
    ///     unresolved as the parser leaves any unknown base (FormID 0, no model, REFR, the id kept as
    ///     BaseEditorId), so RecordCollection.ResolvePlacedModels can still backfill it from the master. Near
    ///     miss: any script id in the id-only maps (the base would be the script, and the backfill skipped).
    /// </summary>
    [Fact]
    public async Task AScriptAloneLeavesThePlacedBaseUnresolved()
    {
        var (records, _) = await LoadAsync(Tes3PluginBytes.Script(ChestId), CellPlacing(ChestId));

        var placed = Placed(records);

        Assert.Equal(0u, placed.BaseFormId);
        Assert.Null(placed.ModelPath);
        Assert.Equal("REFR", placed.RecordType);
        Assert.Equal(ChestId, placed.BaseEditorId);
    }

    private static byte[] Container()
    {
        return Record("CONT", ("NAME", Z(ChestId)), ("MODL", Z(ChestModel)), ("FNAM", Z("Small Chest")));
    }

    private static PlacedReference Placed(RecordCollection records)
    {
        return Assert.Single(records.Cells.SelectMany(cell => cell.PlacedObjects));
    }

    private static (uint FormId, string RecordType, string? Model) Base(PlacedReference placed)
    {
        return (placed.BaseFormId, placed.RecordType, placed.ModelPath);
    }
}
