using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Minidump;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>A memory dump holds some records more than once; the parsers read one copy of each.</summary>
public sealed class DumpRecordCopiesTests
{
    private const uint CellId = 0x000DDF32;

    [Fact]
    public void Find_KeepsTheFirstWholeCopy_OrTheFirstWhenNoneIsWhole()
    {
        var copies = Find(("GMST", 1, 20, "EDID:5 DATA:4"), ("GMST", 1, 20, "EDID:5 DATA:4"), ("CELL", 2, 72, null),
            ("CELL", 2, 72, "EDID:8"), ("DIAL", 3, 30, null), ("DIAL", 3, 30, null), ("MESG", 4, 9, "DESC:3"));

        Assert.Equal([0L, 300, 400, 600], copies.Kept.Select(static record => record.Offset));
        Assert.Equal([0L, 100], copies.Offsets(copies.Kept[0]));
        Assert.Equal([200L, 300], copies.Offsets(copies.Kept[1]));
        Assert.Equal([400L, 500], copies.Offsets(copies.Kept[2]));
        Assert.Equal([600L], copies.Offsets(copies.Kept[3]));
    }

    [Fact]
    public void Find_KeepsTheHalvesOfASplitInfo_AndEveryGroup()
    {
        // The halves have one form id. Mostly their sizes differ; where they do not, their fields do.
        var copies = Find(("INFO", 1, 40, "DATA:4 TRDT:24"), ("INFO", 1, 90, "SCHR:20 SCTX:58"),
            ("INFO", 2, 40, "DATA:4 TRDT:24"), ("INFO", 2, 40, "SCHR:20 NEXT:8"), ("INFO", 2, 40, "DATA:4 TRDT:24"),
            ("GRUP", 2, 0, null), ("GRUP", 2, 0, null));

        Assert.Equal([0L, 100, 200, 300, 500, 600], copies.Kept.Select(static record => record.Offset));
        Assert.Equal([200L, 400], copies.Offsets(copies.Kept[2]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADumpListsACellOnce_WithTheWholeCopysFieldsAndTheObjectsBehindEither(bool dump)
    {
        var grid = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(grid, -6);
        BinaryPrimitives.WriteInt32LittleEndian(grid.AsSpan(4), 9);
        var whole = BuildRecordBytes(CellId, "CELL", false, ("EDID", NullTermString("Wilderness")), ("DATA", [0x02]),
            ("XCLC", grid));
        var file = new byte[4096];
        whole.CopyTo(file, 2048);

        // The first copy: the same header in the console's byte order, an empty DATA, and another buffer's bytes.
        var torn = BuildRecordBytes(CellId, "CELL", true, ("DATA", []));
        torn.CopyTo(file, 256);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(260), (uint)whole.Length - 24);
        file.AsSpan(256 + torn.Length, whole.Length - torn.Length).Fill(0xC7);
        var scan = new EsmRecordScanResult
        {
            MainRecords = [Cell(CellId, 256, whole.Length, true), Cell(CellId, 2048, whole.Length, false)],
            RefrRecords = [Reference(0x101, 600), Reference(0x102, 2300), Reference(0x101, 2400)]
        };
        var cells = new CellRecordHandler(Context(scan, file, dump)).ParseCells();

        if (dump)
        {
            var cell = Assert.Single(cells);
            Assert.Equal("Wilderness", cell.EditorId);
            Assert.Equal((-6, 9, 0x02u), (cell.GridX!.Value, cell.GridY!.Value, cell.Flags));
            Assert.Equal([0x101u, 0x102u], cell.PlacedObjects.Select(static placed => placed.FormId).Order());
        }
        else
        {
            // A plugin's records are all read: it stores a record once, and what it stores twice is its own.
            Assert.Equal([null, "Wilderness"], cells.Select(static cell => cell.EditorId));
        }
    }

    [Fact]
    public void ACopyThatIsNotRead_EndsTheRunOfTheCellBeforeIt()
    {
        // Another cell, then the copy of CellId that is not read with an object behind it, then nothing of the other's.
        var first = BuildRecordBytes(0x000DDF31, "CELL", false, ("EDID", NullTermString("Before")));
        var whole = BuildRecordBytes(CellId, "CELL", false, ("EDID", NullTermString("Wilderness")));
        var file = new byte[4096];
        whole.CopyTo(file, 256);
        first.CopyTo(file, 1024);
        whole.CopyTo(file, 1536);
        var scan = new EsmRecordScanResult
        {
            MainRecords =
            [
                Cell(CellId, 256, whole.Length, false), Cell(0x000DDF31, 1024, first.Length, false),
                Cell(CellId, 1536, whole.Length, false)
            ],
            RefrRecords = [Reference(0x101, 1200), Reference(0x102, 1700)]
        };
        var cells = new CellRecordHandler(Context(scan, file, true)).ParseCells();

        Assert.Equal([CellId, 0x000DDF31u], cells.Select(static cell => cell.FormId));
        Assert.Equal([0x102u], cells[0].PlacedObjects.Select(static placed => placed.FormId));
        Assert.Equal([0x101u], cells[1].PlacedObjects.Select(static placed => placed.FormId));
    }

    private static DumpRecordCopies Find(params (string Type, uint FormId, uint Size, string? Fields)[] records)
    {
        return DumpRecordCopies.Find(
            records.Select((r, i) => new DetectedMainRecord(r.Type, r.Size, 0, r.FormId, i * 100, true)).ToList(),
            record => records[record.Offset / 100].Fields);
    }

    private static DetectedMainRecord Cell(uint formId, long offset, int length, bool bigEndian)
    {
        return new DetectedMainRecord("CELL", (uint)length - 24, 0, formId, offset, bigEndian);
    }

    private static ExtractedRefrRecord Reference(uint formId, long offset)
    {
        return new ExtractedRefrRecord
        {
            Header = new DetectedMainRecord("REFR", 34, 0, formId, offset, false),
            BaseFormId = 0x0000ABCD,
            Position = new PositionSubrecord(1f, 2f, 3f, 0f, 0f, 0f, offset, false)
        };
    }

    private static RecordParserContext Context(EsmRecordScanResult scan, byte[] file, bool dump)
    {
        var memory = new MinidumpInfo
        {
            IsValid = true,
            ProcessorArchitecture = 0x03,
            MemoryRegions =
            [
                new MinidumpMemoryRegion { VirtualAddress = 0x40000000, FileOffset = 0, Size = file.Length }
            ]
        };
        return new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(file), file.Length,
            dump ? memory : null);
    }
}
