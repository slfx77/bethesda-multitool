using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     VMAD-DECODE: the records panel's rows. The decoded tree's raw "Virtual Machine Adapter" row (Version, Object
///     Format and the rest as bytes) gives way to the Papyrus sections when the VMAD reads completely, and stays beside
///     a "Not decoded" row when it does not.
/// </summary>
public sealed class PapyrusScriptPropertyRowsTests
{
    private const uint ActivatorFormId = 0x000F8C9B;

    [Fact]
    public void A_complete_read_replaces_the_raw_row_with_the_sections()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("BladeTrap", 0, 1)
            .Property("LvlDamage3", 3).Int32(50).ToArray();
        var (record, rows) = DecodedActivator(payload);
        Assert.Contains(rows, row => IsRawVmadRow(row)); // the precondition: the tree route shows the raw row

        var result = PapyrusScriptPropertyRows.AppendTo(rows, record, record.FormId, Skyrim(record), null,
            PapyrusScriptSectionsTests.Strings);

        // Near miss: the raw row left in place, which shows the same data twice (once as bytes).
        Assert.Same(rows, result);
        Assert.DoesNotContain(result, row => IsRawVmadRow(row));
        var script = Assert.Single(result, row => row.Category == "Papyrus Scripts" && row.Name == "BladeTrap");
        Assert.True(script.IsExpandable);
        var items = script.SubItems!;
        Assert.Equal(@"Scripts\BladeTrap.pex", items[0].Name);
        Assert.Equal(new PapyrusScriptLink("BladeTrap", null), items[0].ScriptLink);
        Assert.Equal("LvlDamage3", items[1].Name);
        Assert.Equal("Int32 = 50", items[1].Value);
        Assert.Contains(result, row => row.Category == "Papyrus Scripts" && row.Name == "Script Data" &&
                                       row.Value == "VMAD version 5, object format 2");
    }

    [Fact]
    public void A_partial_read_keeps_the_raw_row_and_says_why()
    {
        // Property type 7 is not Skyrim's: the read stops at its value.
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("BladeTrap", 0, 1)
            .Property("P", 7).UInt32(0).ToArray();
        var (record, rows) = DecodedActivator(payload);

        var result = PapyrusScriptPropertyRows.AppendTo(rows, record, record.FormId, Skyrim(record), null,
            PapyrusScriptSectionsTests.Strings);

        // Near miss: removing the raw row when the read is Partial, which hides bytes nothing decoded.
        Assert.Contains(result, row => IsRawVmadRow(row));
        var notDecoded = Assert.Single(result, row => row.Name == "Not decoded");
        // Header 6, script "BladeTrap" 2 + 9 + status 1 + count 2 (to 20), property "P" 5: the value fails at byte 25.
        // No script completed, so the shown elements end after the script count (byte 6): 23 bytes are unread.
        Assert.StartsWith("property type 7 is not decoded for Skyrim at byte 25; shown: 6 of 29 bytes; unread: ",
            notDecoded.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_whose_bytes_cannot_be_read_says_so()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("BladeTrap", 0, 0).ToArray();
        var (decoded, _) = DecodedActivator(payload);

        // The same decoded tree on a record with no file behind it (as a dump's record, or a load-order record whose
        // file was closed): the tree shows a VMAD, the bytes cannot be read.
        var detached = new GenericEsmRecord
        {
            FormId = ActivatorFormId,
            RecordType = "ACTI",
            DecodedTree = decoded.DecodedTree
        };
        var rows = DecodedTreePropertyAdapter.Convert(detached, detached.DecodedTree!, null);

        var result = PapyrusScriptPropertyRows.AppendTo(rows, detached, detached.FormId, Skyrim(detached), null,
            PapyrusScriptSectionsTests.Strings);

        // Near miss: no row at all, which shows the record as one without script data.
        Assert.Contains(result, row => IsRawVmadRow(row));
        var stated = Assert.Single(result, row => row.Category == "Papyrus Scripts");
        Assert.Equal("Papyrus script data", stated.Name);
        Assert.StartsWith("not read here:", stated.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Other_records_keep_their_rows()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("BladeTrap", 0, 0).ToArray();
        var (record, rows) = DecodedActivator(payload);
        var count = rows.Count;

        // Near misses: rows added for a typed record whose FormID no schema record holds (or FormID 0), or for a
        // game without VMAD.
        PapyrusScriptPropertyRows.AppendTo(rows, new object(), 0x00000801, Skyrim(record), null,
            PapyrusScriptSectionsTests.Strings);
        PapyrusScriptPropertyRows.AppendTo(rows, new object(), 0, Skyrim(record), null,
            PapyrusScriptSectionsTests.Strings);
        PapyrusScriptPropertyRows.AppendTo(rows, record, record.FormId,
            new RecordCollection { Game = BethesdaGame.FalloutNewVegas, GenericRecords = [record] }, null,
            PapyrusScriptSectionsTests.Strings);
        PapyrusScriptPropertyRows.AppendTo(rows, record, record.FormId, null, null,
            PapyrusScriptSectionsTests.Strings);
        Assert.Equal(count, rows.Count);
    }

    private static bool IsRawVmadRow(EsmPropertyEntry row) =>
        row.Category == "Fields" && row.Name == PapyrusScriptPropertyRows.RawVmadRowName;

    private static RecordCollection Skyrim(GenericEsmRecord record) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = [record] };

    /// <summary>A Skyrim ACTI with an EDID and the VMAD, decoded by the generated schema (the tree route).</summary>
    private static (GenericEsmRecord Record, List<EsmPropertyEntry> Rows) DecodedActivator(byte[] vmad)
    {
        var definitions = new Dictionary<string, RecordDef>(StringComparer.Ordinal)
        {
            ["ACTI"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["ACTI"]
        };
        var (record, _) = VmadTestBytes.Record("ACTI", ActivatorFormId, false, definitions,
            "TrapBladeSwinging01DustFX", ("EDID", "TrapBladeSwinging01DustFX\0"u8.ToArray()), ("VMAD", vmad));
        var tree = record.DecodedTree;
        Assert.NotNull(tree);
        return (record, DecodedTreePropertyAdapter.Convert(record, tree, null));
    }
}
