using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Utils;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.BinaryTestWriter;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Runtime;

public sealed class RuntimeWorldCellAutoDetectTests : RuntimeStructReaderTestBase
{
    private const int DataSize = 16 * 1024;

    [Fact]
    public void CreateWithAutoDetect_ShiftedWorldAndCellLayout_UsesDetectedCandidate()
    {
        var data = new byte[DataSize];
        const int worldShift = 8;
        const int cellShift = 12;

        var (worldEntry, cellEntry) = WriteShiftedWorldAndCell(data, worldShift, cellShift);

        var accessor = MapSyntheticBytes(data);
        var minidumpInfo = SingleRegionMinidumpInfo(data.Length);
        var reader = RuntimeStructReader.CreateWithAutoDetect(
            accessor,
            data.Length,
            minidumpInfo,
            Array.Empty<RuntimeEditorIdEntry>(),
            null,
            [worldEntry],
            [cellEntry]);

        Assert.NotNull(reader.WorldCellLayoutProbe);
        Assert.True(reader.WorldCellLayoutProbe!.IsHighConfidence);
        Assert.Equal(worldShift, reader.WorldCellLayoutProbe.Layout.WorldShift);
        Assert.Equal(cellShift, reader.WorldCellLayoutProbe.Layout.CellShift);

        var worldspace = reader.ReadRuntimeWorldspace(worldEntry);
        Assert.NotNull(worldspace);
        Assert.Equal(512, worldspace.MapUsableWidth);
        Assert.Equal(256, worldspace.MapUsableHeight);

        var worldCellMaps = reader.ReadAllWorldspaceCellMaps([worldEntry]);
        var worldData = Assert.Single(worldCellMaps).Value;
        var cellMapEntry = Assert.Single(worldData.Cells);
        Assert.Equal([0x00007021u, 0x00007022u], cellMapEntry.ReferenceFormIds);

        var cell = reader.ReadRuntimeCell(cellEntry);
        Assert.NotNull(cell);
        Assert.Equal(worldEntry.FormId, cell.WorldspaceFormId);
        Assert.Equal(96f, cell.WaterHeight);
        Assert.Equal(0x02u, cell.Flags);
    }

    /// <summary>
    ///     The word where the water noise texture's vtable lies settles the shift, also where the fields score as high
    ///     under another one; it must be the same address inside the game's module in most cells.
    /// </summary>
    [Fact]
    public void FindCellShift_TakesTheShiftThatPutsOneVtableInMostCells()
    {
        const int secondCell = 8192;
        const uint textureVtable = 0x82015678;
        const int textureOffset = 104 - 4;
        var data = new byte[DataSize];
        var (worldEntry, cellEntry) = WriteShiftedWorldAndCell(data, 0, -4);
        WriteTesFormHeader(data, secondCell, 0x82010000, 0x39, 0x00007011);
        WriteFloatBE(data, secondCell + 92, int.MinValue); // A cell without water: 0xCF000000, outside the module.
        var entries = new[] { cellEntry, MakeEntry("SecondCell", 0x00007011, 0x39, secondCell) };
        WriteUInt32BE(data, 1024 + textureOffset, textureVtable);
        WriteUInt32BE(data, secondCell + textureOffset, textureVtable);

        Assert.Equal(-4, Detect().Layout.CellShift);
        Assert.Equal(0, Detect().Layout.WorldShift);

        WriteUInt32BE(data, secondCell + textureOffset, textureVtable + 4);
        Assert.Null(Find());

        const int thirdCell = 12288;
        WriteTesFormHeader(data, thirdCell, 0x82010000, 0x39, 0x00007012);
        WriteUInt32BE(data, thirdCell + textureOffset, textureVtable);
        entries = [.. entries, MakeEntry("ThirdCell", 0x00007012, 0x39, thirdCell)];
        Assert.Equal(-4, Find()); // The second cell's memory holds something else by now.

        foreach (var cell in (int[])[1024, secondCell, thirdCell])
        {
            WriteUInt32BE(data, cell + textureOffset, 0xCF000000);
        }

        Assert.Null(Find());

        RuntimeWorldCellLayoutProbeResult Detect()
        {
            return Assert.IsType<RuntimeWorldCellLayoutProbeResult>(RuntimeStructReader.CreateWithAutoDetect(
                new ByteArrayMemoryAccessor(data), data.Length, ModuleMinidumpInfo(data.Length), [], null, [worldEntry],
                entries).WorldCellLayoutProbe);
        }

        int? Find()
        {
            return RuntimeWorldCellLayoutProbe.FindCellShift(
                new RuntimeMemoryContext(new ByteArrayMemoryAccessor(data), data.Length,
                    ModuleMinidumpInfo(data.Length)), entries);
        }
    }

    [Fact]
    public void LowConfidenceWorldCellProbe_DisablesStructuralReads()
    {
        var data = new byte[DataSize];
        const uint worldspaceFormId = 0x00008000;
        const int worldOffset = 0;
        const int worldNameOffset = 1024;

        WriteTesFormHeader(data, worldOffset, 0x82010000, 0x41, worldspaceFormId);
        WriteBSStringT(data, worldOffset + 44, FileOffsetToVa(worldNameOffset), "Fallback World", worldNameOffset);

        var worldEntry = MakeEntry("FallbackWorld", worldspaceFormId, 0x41, worldOffset);

        var accessor = MapSyntheticBytes(data);
        var minidumpInfo = SingleRegionMinidumpInfo(data.Length);
        var reader = new RuntimeStructReader(
            new MmfMemoryAccessor(accessor),
            data.Length,
            minidumpInfo,
            false,
            null,
            new RuntimeWorldCellLayoutProbeResult(
                new RuntimeWorldCellLayout(8, 8),
                false,
                4,
                4,
                1));

        Assert.Empty(reader.ReadAllWorldspaceCellMaps([worldEntry]));

        var worldspace = reader.ReadRuntimeWorldspace(worldEntry);
        Assert.NotNull(worldspace);
        Assert.Equal("Fallback World", worldspace.FullName);
    }

    private static MinidumpInfo ModuleMinidumpInfo(long size)
    {
        return SingleRegionMinidumpInfo(size,
            [new MinidumpModule { Name = "Fallout.exe", BaseAddress = 0x82000000, Size = 0x100000 }]);
    }

    private static MinidumpInfo SingleRegionMinidumpInfo(long size, List<MinidumpModule>? modules = null)
    {
        return new MinidumpInfo
        {
            IsValid = true,
            Modules = modules ?? [],
            ProcessorArchitecture = 0x03,
            NumberOfStreams = 1,
            MemoryRegions =
            [
                new MinidumpMemoryRegion
                {
                    VirtualAddress = Xbox360MemoryUtils.VaToLong(HeapBaseVa),
                    Size = size,
                    FileOffset = 0
                }
            ]
        };
    }

    private static (RuntimeEditorIdEntry WorldEntry, RuntimeEditorIdEntry CellEntry) WriteShiftedWorldAndCell(
        byte[] data,
        int worldShift,
        int cellShift)
    {
        const uint worldspaceFormId = 0x00007000;
        const uint cellFormId = 0x00007010;
        const int worldOffset = 0;
        const int cellMapOffset = 512;
        const int bucketArrayOffset = 544;
        const int bucketItemOffset = 576;
        const int cellOffset = 1024;
        const int cellRefNodeOffset = 1280;
        const int cellRefAOffset = 1536;
        const int cellRefBOffset = 1792;
        const int landOffset = 2048;
        const int encounterOffset = 2304;
        const int worldNameOffset = 4096;
        const int cellNameOffset = 4352;

        WriteTesFormHeader(data, worldOffset, 0x82010000, 0x41, worldspaceFormId);
        WriteBSStringT(data, worldOffset + 44, FileOffsetToVa(worldNameOffset), "Shifted World", worldNameOffset);
        WriteUInt32BE(data, worldOffset + 64 + worldShift, FileOffsetToVa(cellMapOffset));
        WriteUInt32BE(data, worldOffset + 68 + worldShift, FileOffsetToVa(cellOffset));
        WriteTesFormHeader(data, encounterOffset, 0x82010000, 0x61, 0x00007030);
        WriteUInt32BE(data, worldOffset + 216 + worldShift, FileOffsetToVa(encounterOffset));
        WriteInt32BE(data, worldOffset + 144 + worldShift, 512);
        WriteInt32BE(data, worldOffset + 148 + worldShift, 256);
        WriteUInt16BE(data, worldOffset + 152 + worldShift, unchecked((ushort)-4));
        WriteUInt16BE(data, worldOffset + 154 + worldShift, unchecked((ushort)-2));
        WriteUInt16BE(data, worldOffset + 156 + worldShift, unchecked(12));
        WriteUInt16BE(data, worldOffset + 158 + worldShift, unchecked(8));

        WriteUInt32BE(data, cellMapOffset + 4, 1);
        WriteUInt32BE(data, cellMapOffset + 8, FileOffsetToVa(bucketArrayOffset));
        WriteUInt32BE(data, cellMapOffset + 12, 1);
        WriteUInt32BE(data, bucketArrayOffset, FileOffsetToVa(bucketItemOffset));
        WriteUInt32BE(data, bucketItemOffset, 0);
        WriteUInt32BE(data, bucketItemOffset + 4, PackCellMapKey(6, -5));
        WriteUInt32BE(data, bucketItemOffset + 8, FileOffsetToVa(cellOffset));

        WriteTesFormHeader(data, cellOffset, 0x82010000, 0x39, cellFormId);
        WriteBSStringT(data, cellOffset + 44, FileOffsetToVa(cellNameOffset), "Shifted Cell", cellNameOffset);
        data[cellOffset + 52] = 0x02; // The flags lie before the extra data list, whose size makes the shift.
        WriteUInt32BE(data, cellOffset + 92 + cellShift, FileOffsetToVa(landOffset));
        WriteFloatBE(data, cellOffset + 96 + cellShift, 96f);
        WriteUInt32BE(data, cellOffset + 140 + cellShift, FileOffsetToVa(cellRefAOffset));
        WriteUInt32BE(data, cellOffset + 144 + cellShift, FileOffsetToVa(cellRefNodeOffset));
        WriteUInt32BE(data, cellOffset + 160 + cellShift, FileOffsetToVa(worldOffset));
        WriteUInt32BE(data, cellRefNodeOffset, FileOffsetToVa(cellRefBOffset));
        WriteTesFormHeader(data, cellRefAOffset, 0x82010000, 0x3A, 0x00007021);
        WriteTesFormHeader(data, cellRefBOffset, 0x82010000, 0x3B, 0x00007022);
        WriteTesFormHeader(data, landOffset, 0x82010000, 0x42, 0x00007023);

        return (
            MakeEntry("WorldShifted", worldspaceFormId, 0x41, worldOffset),
            MakeEntry("CellShifted", cellFormId, 0x39, cellOffset));
    }

    // Auto-detect-specific shape: also sets TesFormPointer (derived from TesFormOffset),
    // since the world/cell layout probe dereferences entries through their pointer rather
    // than offset. Other RuntimeStructReader tests only need TesFormOffset, so this lives
    // file-local rather than on the base.
    private static RuntimeEditorIdEntry MakeEntry(string editorId, uint formId, byte formType, long tesFormOffset)
    {
        return new RuntimeEditorIdEntry
        {
            EditorId = editorId,
            FormId = formId,
            FormType = formType,
            TesFormOffset = tesFormOffset,
            TesFormPointer = Xbox360MemoryUtils.VaToLong(FileOffsetToVa((int)tesFormOffset))
        };
    }

    private static void WriteBSStringT(byte[] data, int bstFileOffset, uint stringVa, string text,
        int stringDataFileOffset)
    {
        WriteUInt32BE(data, bstFileOffset, stringVa);
        WriteUInt16BE(data, bstFileOffset + 4, (ushort)text.Length);
        Encoding.ASCII.GetBytes(text, data.AsSpan(stringDataFileOffset, text.Length));
    }

    private static uint PackCellMapKey(int gridX, int gridY)
    {
        return unchecked((uint)((gridX << 16) | (ushort)gridY));
    }
}