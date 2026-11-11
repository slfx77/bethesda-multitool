using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     The CELL parse reads a Fallout 4 XCRI (H7: u32 m, u32 n, m mesh keys, then n dwords that from form version
///     0x72 are (reference, mesh key) pairs) into <see cref="CellRecord" />'s three arrays, and captures the plugin
///     that defines the cell (R7), which names the precombined mesh folder.
/// </summary>
public sealed class CellCombinedReferenceParsingTests
{
    private const ushort RetailCellFormVersion = 131; // every retail XCRI record is form version 131 (H7)
    private const uint DlcCellFormId = 0x01000801;
    private const uint CommonwealthCellFormId = 0x0000FEC0;
    private const uint FlaggedKey = 0x8000ABCD; // bit 31 set: a key keeps its flag bits as stored

    [Fact]
    public void Xcri_ParsesIntoTheCellRecord()
    {
        // A DLCCoast.esm cell of its own (file index 1 = past its one master): the defining plugin is the file itself.
        var cell = ParseCell(BethesdaGame.Fallout4, DlcCellFormId, Xcri());

        Assert.Equal([0x00000000u, FlaggedKey], cell.CombinedMeshKeys);
        Assert.Equal([0x01000A01u, 0x01000A02u], cell.CombinedReferenceFormIds);
        Assert.Equal([0x00000000u, FlaggedKey], cell.CombinedReferenceMeshKeys);
        Assert.Equal("DLCCoast.esm", cell.CombinedObjectDefiningPlugin);
        // The rest of the CELL still parses beside it.
        Assert.Equal(DlcCellFormId, cell.FormId);
        Assert.Equal(0x0001u, cell.Flags);
    }

    [Fact]
    public void Xcri_OverrideOfAMasterCellNamesTheMaster()
    {
        // The same file's override of a Fallout4.esm cell (file index 0 = its first master): Fallout4.esm defines
        // the cell, so its precombined meshes are in the root PreCombined folder.
        var cell = ParseCell(BethesdaGame.Fallout4, CommonwealthCellFormId, Xcri());

        Assert.Equal([0x01000A01u, 0x01000A02u], cell.CombinedReferenceFormIds);
        Assert.Equal("Fallout4.esm", cell.CombinedObjectDefiningPlugin);
    }

    [Fact]
    public void Xcri_IsReadOnlyForFallout4()
    {
        // Near miss of the first test: the same bytes under another game are not XCRI's precombined list (the case
        // is gated on Fallout 4), so the cell carries no combined references and no defining plugin.
        var cell = ParseCell(BethesdaGame.FalloutNewVegas, DlcCellFormId, Xcri());

        Assert.Null(cell.CombinedMeshKeys);
        Assert.Null(cell.CombinedReferenceFormIds);
        Assert.Null(cell.CombinedReferenceMeshKeys);
        Assert.Null(cell.CombinedObjectDefiningPlugin);
        Assert.Equal(DlcCellFormId, cell.FormId);
    }

    [Fact]
    public void Xcri_RefusedSubrecordLeavesTheCellWithoutCombinedReferences()
    {
        // 36 bytes for m = 2, n = 4 (8 + 4m + 4n = 32): refused, so nothing of it is kept, not a partial list, and
        // the cell still parses.
        var bytes = Xcri();
        Array.Resize(ref bytes, bytes.Length + 4);
        var cell = ParseCell(BethesdaGame.Fallout4, DlcCellFormId, bytes);

        Assert.Null(cell.CombinedMeshKeys);
        Assert.Null(cell.CombinedReferenceFormIds);
        Assert.Null(cell.CombinedReferenceMeshKeys);
        Assert.Null(cell.CombinedObjectDefiningPlugin);
        Assert.Equal(DlcCellFormId, cell.FormId);
    }

    [Fact]
    public void Cell_WithoutXcriHasNoCombinedReferences()
    {
        var cell = ParseCell(BethesdaGame.Fallout4, DlcCellFormId, xcri: null);

        Assert.Null(cell.CombinedMeshKeys);
        Assert.Null(cell.CombinedReferenceFormIds);
        Assert.Null(cell.CombinedReferenceMeshKeys);
        Assert.Null(cell.CombinedObjectDefiningPlugin);
    }

    private static CellRecord ParseCell(BethesdaGame game, uint cellFormId, byte[]? xcri)
    {
        // DATA 0x0001: an interior cell (no grid to resolve).
        var data = ("DATA", new byte[] { 0x01, 0x00 });
        var bytes = xcri is null
            ? BuildRecordBytes(cellFormId, "CELL", false, data)
            : BuildRecordBytes(cellFormId, "CELL", false, data, ("XCRI", xcri));
        var record = new DetectedMainRecord("CELL", (uint)(bytes.Length - 24), 0, cellFormId, 0, false)
        {
            FormVersion = RetailCellFormVersion
        };
        var context = new RecordParserContext(
            new EsmRecordScanResult
            {
                Game = game,
                MainRecords = [record],
                PluginFileName = "DLCCoast.esm",
                PluginMasterCount = 1,
                PluginMasterFileNames = ["Fallout4.esm"]
            },
            null,
            new ByteArrayMemoryAccessor(bytes),
            bytes.Length,
            null);

        return Assert.Single(new CellRecordHandler(context).ParseCells());
    }

    // m = 2 keys [0, 0x8000ABCD]; n = 4 dwords = two (reference, key) pairs at form version 131: 8 + 8 + 16 = 32 bytes.
    private static byte[] Xcri()
    {
        uint[] words = [2, 4, 0x00000000, FlaggedKey, 0x01000A01, 0x00000000, 0x01000A02, FlaggedKey];
        var bytes = new byte[words.Length * 4];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), words[i]);
        }

        return bytes;
    }
}
