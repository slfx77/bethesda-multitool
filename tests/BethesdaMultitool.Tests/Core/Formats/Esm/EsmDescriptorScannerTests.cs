using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Coverage;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

public sealed class EsmDescriptorScannerTests
{
    private const uint CompressedFlag = 0x00040000u;

    [Fact]
    public void MappedHeaderSelectionReadsOnlyFramingAndPreservesCompressedAndNestedRecordOffsets()
    {
        var data = BuildSyntheticEsm();
        var format = PluginFormat.Detect(data);
        var full = EsmDescriptorScanner.Scan(data);
        static bool Selected(string signature) => signature is "BOOK" or "INFO" or "WEAP";
        var expected = full.ScanResult.MainRecords.Where(record => Selected(record.RecordType)).ToArray();
        Assert.Contains(expected, record => record.IsCompressed);
        Assert.Contains(expected, record => record.RecordType == "INFO");

        var headerOffsets = full.ScanResult.MainRecords.Select(record => record.Offset)
            .Concat(full.GrupHeaders.Select(group => group.Offset)).Append(0L).ToHashSet();
        var source = new HeaderOnlyAccessor(data, headerOffsets, format.RecordHeaderSize);
        var result = EsmDescriptorScanner.ScanSelectedHeaders(source, data.Length, format, false,
            BethesdaGame.FalloutNewVegas, Selected, TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.MainRecords);
        Assert.Empty(result.FullNames);
        Assert.Empty(result.RefrRecords);
    }

    private sealed class HeaderOnlyAccessor(byte[] data, HashSet<long> offsets, int headerSize) : IMemoryAccessor
    {
        public int ReadArray(long position, byte[] array, int offset, int count)
        {
            Assert.Contains(position, offsets);
            Assert.InRange(count, 1, headerSize);
            data.AsSpan((int)position, count).CopyTo(array.AsSpan(offset));
            return count;
        }
    }

    [Theory]
    [InlineData(false, 20, false)]
    [InlineData(true, 24, false)]
    [InlineData(true, 24, true)]
    public void MappedHeadersKeepActorInsideToftAndContinuePastIt(bool bigEndian, int size, bool shortParent)
    {
        var file = new byte[5 * size];
        WriteHeader(0, "TES4", 0, 0);
        WriteHeader(1, "TOFT", (uint)(2 * size), 0xFFFFFFFE);
        WriteHeader(2, "NPC_", 0, 0x100);
        WriteHeader(3, "TOFT", shortParent ? (uint)size : 0, 0xFFFFFFFF);
        WriteHeader(4, "CREA", 0, 0x200);
        var format = size == 20 ? PluginFormat.Oblivion : PluginFormat.Fnv;
        var scan = EsmDescriptorScanner.ScanSelectedHeaders(new ByteArrayMemoryAccessor(file), file.Length, format,
            bigEndian, format.Game, signature => signature is "NPC_" or "CREA", TestContext.Current.CancellationToken);

        Assert.Equal(new uint[] { 0x100, 0x200 }, scan.MainRecords.Select(record => record.FormId));
        Assert.Equal(new long[] { 2 * size, 4 * size }, scan.MainRecords.Select(record => record.Offset));
        Assert.All(scan.MainRecords, record =>
        {
            Assert.Equal(size, record.HeaderSize);
            Assert.Equal(bigEndian, record.IsBigEndian);
        });

        void WriteHeader(int index, string signature, uint length, uint id)
        {
            var header = file.AsSpan(index * size, size);
            Encoding.ASCII.GetBytes(signature, header);
            if (bigEndian)
            {
                header[..4].Reverse();
                BinaryPrimitives.WriteUInt32BigEndian(header[4..], length);
                BinaryPrimitives.WriteUInt32BigEndian(header[12..], id);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(header[4..], length);
                BinaryPrimitives.WriteUInt32LittleEndian(header[12..], id);
            }
        }
    }

    [Fact]
    public void CancelingDuringScanStopsBeforeTheNextGroupAndAllowsRetry()
    {
        var data = BuildSyntheticEsm();
        using var opening = new CancellationTokenSource();
        var callbacks = 0;
        var error = Assert.Throws<OperationCanceledException>(() =>
            EsmDescriptorScanner.Scan(data, _ =>
            {
                callbacks++;
                opening.Cancel();
            }, opening.Token));

        Assert.Equal(opening.Token, error.CancellationToken);
        Assert.Equal(1, callbacks);
        Assert.NotEmpty(EsmDescriptorScanner.Scan(data).ScanResult.MainRecords);
    }

    [Fact]
    public void Scan_MatchesParsedPipelineForSyntheticRecordsAndGrups()
    {
        var fileData = BuildSyntheticEsm();
        var isBigEndian = EsmParser.IsBigEndian(fileData);
        var (parsedRecords, parsedGrups) = EsmParser.EnumerateRecordsWithGrups(fileData);
        var (cellToWorldspace, landToWorldspace, cellToRefr, topicToInfo, landToCell) =
            EsmFileAnalyzer.BuildAllMaps(parsedRecords, parsedGrups);
        var parsedScan = EsmDataExtractor.ConvertToScanResult(
            parsedRecords,
            isBigEndian,
            cellToWorldspace,
            landToWorldspace,
            cellToRefr,
            topicToInfo,
            landToCell);
        EsmDataExtractor.ExtractRefrRecordsFromParsed(parsedScan, parsedRecords, isBigEndian);

        var descriptorScan = EsmDescriptorScanner.Scan(fileData);
        var scannedRecords = descriptorScan.ScanResult.MainRecords;

        Assert.Equal(
            parsedRecords.Select(r => (r.Header.Signature, r.Header.FormId, r.Offset)),
            scannedRecords.Select(r => (r.RecordType, r.FormId, r.Offset)));

        Assert.Equal(parsedGrups.Count, descriptorScan.GrupHeaders.Count);
        Assert.Equal(
            parsedGrups.Select(g => (g.Offset, g.GroupSize, g.GroupType, Label: Convert.ToHexString(g.Label))),
            descriptorScan.GrupHeaders.Select(g =>
                (g.Offset, g.GroupSize, g.GroupType, Label: Convert.ToHexString(g.Label))));

        Assert.Equal(
            parsedScan.EditorIds.Select(e => e.Name).Order(StringComparer.Ordinal),
            descriptorScan.ScanResult.EditorIds.Select(e => e.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            parsedScan.FullNames.Select(f => f.Text).Order(StringComparer.Ordinal),
            descriptorScan.ScanResult.FullNames.Select(f => f.Text).Order(StringComparer.Ordinal));
        Assert.Equal(
            parsedScan.NameReferences.Select(n => n.BaseFormId).Order(),
            descriptorScan.ScanResult.NameReferences.Select(n => n.BaseFormId).Order());
        Assert.Equal(parsedScan.Conditions.Count, descriptorScan.ScanResult.Conditions.Count);

        var parsedRefr = Assert.Single(parsedScan.RefrRecords);
        var descriptorRefr = Assert.Single(descriptorScan.ScanResult.RefrRecords);
        Assert.Equal(parsedRefr.Header.FormId, descriptorRefr.Header.FormId);
        Assert.Equal(parsedRefr.BaseFormId, descriptorRefr.BaseFormId);
        Assert.NotNull(descriptorRefr.Position);
        Assert.Equal(-500f, parsedRefr.Radius);
        Assert.Equal(-500f, descriptorRefr.Radius);
        Assert.Equal(0.84f, parsedRefr.Scale);
        Assert.Equal(0.84f, descriptorRefr.Scale);

        Assert.Contains(scannedRecords, r => r.RecordType == "LAND");
        Assert.Contains(scannedRecords, r => r.RecordType == "INFO");
        Assert.Contains(descriptorScan.FormIdMap, kvp => kvp.Key == 0x00001001u && kvp.Value == "WeaponEditorId");
        Assert.Contains(descriptorScan.FormIdMap, kvp => kvp.Key == 0x00001002u && kvp.Value == "CompressedBook");
    }

    [Fact]
    public void WorldExtractor_PreservesSignedReferenceRadius()
    {
        var fileData = BuildSyntheticEsm();
        var scan = EsmDescriptorScanner.Scan(fileData).ScanResult;
        scan.RefrRecords.Clear();
        using var mmf = MemoryMappedFile.CreateNew(null, fileData.Length);
        using var accessor = mmf.CreateViewAccessor(0, fileData.Length);
        accessor.WriteArray(0, fileData, 0, fileData.Length);

        EsmWorldExtractor.ExtractRefrRecords(accessor, fileData.Length, scan);

        var refr = Assert.Single(scan.RefrRecords);
        Assert.Equal(-500f, refr.Radius);
        Assert.Equal(0.84f, refr.Scale);
    }

    [Fact]
    public void Scan_ReadsLandAsTheWorldPassDoes_AndSparesTheNamePassOnlyUnnamedCleanCompressedRecords()
    {
        var heights = new byte[1096];
        BinaryPrimitives.WriteSingleLittleEndian(heights, 12f);
        for (var i = 4; i < 4 + 33 * 33; i++)
        {
            heights[i] = (byte)(i % 7);
        }

        // A DATA declared past the payload's end: the record parser reports it, so the name pass must still read it.
        var torn = BuildSubrecordPayload(("NVER", new byte[4]), ("DATA", new byte[2]));
        BinaryPrimitives.WriteUInt16LittleEndian(torn.AsSpan(14), 100);
        var fileData = new EsmTestFileBuilder()
            .AddTopLevelGrup("BOOK", BuildCompressedRecordLe("BOOK", 0x00001002, ("EDID", NullTerm("CompressedBook")),
                ("FULL", NullTerm("Compressed Book"))))
            .AddTopLevelGrup("LAND", BuildCompressedRecordLe("LAND", 0x00002002, ("DATA", new byte[4]),
                ("VHGT", heights)), EsmTestFileBuilder.BuildRecord("LAND", 0x00002003, 0, ("VHGT", heights)))
            .AddTopLevelGrup("NAVM", BuildCompressedRecordLe("NAVM", 0x00007001, ("NVER", new byte[4])),
                BuildCompressedPayloadLe("NAVM", 0x00007002, torn))
            .Build();
        var token = TestContext.Current.CancellationToken;

        var scan = EsmDescriptorScanner.Scan(fileData, null, extractLandRecords: true, token);
        EsmWorldExtractor.PublishLandRecords(scan.LandRecords!, scan.ScanResult, token);
        var reference = EsmDescriptorScanner.Scan(fileData, null, token);
        Assert.Null(reference.LandRecords);
        EsmWorldExtractor.ExtractLandRecords(new ByteArrayMemoryAccessor(fileData), fileData.Length,
            reference.ScanResult, token);
        Assert.Equal(2, reference.ScanResult.LandRecords.Count);
        Assert.Equal(reference.ScanResult.LandRecords.Select(Describe), scan.ScanResult.LandRecords.Select(Describe));

        var offsets = scan.ScanResult.MainRecords.ToDictionary(record => record.FormId, record => record.Offset);
        Assert.Equal(new[] { offsets[0x00002002], offsets[0x00007001] },
            scan.ScanResult.CompressedRecordsWithoutFullName.Order());

        // The name pass with the skips ends as the one that reads every record does: same names, same reports.
        reference.ScanResult.CompressedRecordsWithoutFullName.Clear();
        var skipping = new RecordParserContext(scan.ScanResult, null, new ByteArrayMemoryAccessor(fileData),
            fileData.Length, null);
        var reading = new RecordParserContext(reference.ScanResult, null, new ByteArrayMemoryAccessor(fileData),
            fileData.Length, null);
        skipping.CaptureAllFullNames();
        reading.CaptureAllFullNames();
        Assert.Equal("Compressed Book", reading.FormIdToFullName[0x00001002]);
        Assert.Equal(reading.FormIdToFullName.OrderBy(pair => pair.Key),
            skipping.FormIdToFullName.OrderBy(pair => pair.Key));
        Assert.Contains(reading.RecordReadDiagnostics, diagnostic => diagnostic.FormId == 0x00007002);
        Assert.Equal(reading.RecordReadDiagnostics.Select(diagnostic => diagnostic.ToString()),
            skipping.RecordReadDiagnostics.Select(diagnostic => diagnostic.ToString()));

        static string Describe(ExtractedLandRecord land) => string.Join(",", land.Header.Offset, land.Header.FormId,
            land.Heightmap?.HeightOffset, string.Join(" ", land.Heightmap?.HeightDeltas ?? []), land.CellX,
            land.CellY, land.ParentCellFormId, land.WorldspaceFormId, land.TextureLayers.Count, land.VclrByteCount);
    }

    private static byte[] BuildSyntheticEsm()
    {
        var weapon = EsmTestFileBuilder.BuildRecord(
            "WEAP",
            0x00001001,
            0,
            ("EDID", NullTerm("WeaponEditorId")),
            ("FULL", NullTerm("Weapon Display")));

        var compressedBook = BuildCompressedRecordLe(
            "BOOK",
            0x00001002,
            ("EDID", NullTerm("CompressedBook")),
            ("FULL", NullTerm("Compressed Book")));

        var land = EsmTestFileBuilder.BuildRecord(
            "LAND",
            0x00002001,
            0,
            ("EDID", NullTerm("LandRecord")),
            ("FULL", NullTerm("Land Display")));

        var dial = EsmTestFileBuilder.BuildRecord(
            "DIAL",
            0x00003001,
            0,
            ("EDID", NullTerm("TopicRecord")),
            ("FULL", NullTerm("Topic Display")));

        var info = EsmTestFileBuilder.BuildRecord(
            "INFO",
            0x00003002,
            0,
            ("EDID", NullTerm("InfoRecord")),
            ("FULL", NullTerm("Info Display")),
            ("CTDA", new byte[24]));

        var dialChildren = BuildFormIdGrup(0x00003001, 7, info);
        var dialGrup = BuildTopLevelGrup("DIAL", dial, dialChildren);

        var worldspace = new EsmTestFileBuilder.WorldspaceData
        {
            FormId = 0x00004001,
            EditorId = "World",
            FullName = "World Display",
            ExteriorCells =
            [
                new EsmTestFileBuilder.CellData
                {
                    FormId = 0x00005001,
                    EditorId = "Cell",
                    GridX = 1,
                    GridY = 2,
                    TemporaryRefs =
                    [
                        new EsmTestFileBuilder.PlacedRefData
                        {
                            RecordType = "REFR",
                            FormId = 0x00006001,
                            BaseFormId = 0x00001001,
                            EditorId = "PlacedWeapon",
                            Scale = 0.84f,
                            Radius = -500f,
                            X = 1,
                            Y = 2,
                            Z = 3
                        }
                    ]
                }
            ]
        };

        return new EsmTestFileBuilder()
            .AddTopLevelGrup("WEAP", weapon)
            .AddTopLevelGrup("BOOK", compressedBook)
            .AddTopLevelGrup("LAND", land)
            .AddRawChunk(dialGrup)
            .AddWorldspace(worldspace)
            .Build();
    }

    private static byte[] BuildCompressedRecordLe(
        string signature,
        uint formId,
        params (string Signature, byte[] Data)[] subrecords)
    {
        return BuildCompressedPayloadLe(signature, formId, BuildSubrecordPayload(subrecords));
    }

    private static byte[] BuildCompressedPayloadLe(string signature, uint formId, byte[] payload)
    {
        using var compressedStream = new MemoryStream();
        using (var zlib = new ZLibStream(compressedStream, CompressionLevel.Optimal, true))
        {
            zlib.Write(payload);
        }

        var compressed = compressedStream.ToArray();
        var dataSize = 4 + compressed.Length;
        var record = new byte[EsmParser.MainRecordHeaderSize + dataSize];
        Encoding.ASCII.GetBytes(signature, record);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)dataSize);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8), CompressedFlag);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(12), formId);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(EsmParser.MainRecordHeaderSize), (uint)payload.Length);
        compressed.CopyTo(record.AsSpan(EsmParser.MainRecordHeaderSize + 4));
        return record;
    }

    private static byte[] BuildSubrecordPayload(params (string Signature, byte[] Data)[] subrecords)
    {
        var payload = new byte[subrecords.Sum(s => EsmParser.SubrecordHeaderSize + s.Data.Length)];
        var offset = 0;
        foreach (var (signature, data) in subrecords)
        {
            Encoding.ASCII.GetBytes(signature, payload.AsSpan(offset));
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(offset + 4), (ushort)data.Length);
            data.CopyTo(payload.AsSpan(offset + EsmParser.SubrecordHeaderSize));
            offset += EsmParser.SubrecordHeaderSize + data.Length;
        }

        return payload;
    }

    private static byte[] BuildTopLevelGrup(string label, params byte[][] chunks)
    {
        var contentLength = chunks.Sum(c => c.Length);
        var grup = new byte[24 + contentLength];
        WriteGrupHeader(grup, (uint)grup.Length, label, 0);
        var offset = 24;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(grup.AsSpan(offset));
            offset += chunk.Length;
        }

        return grup;
    }

    private static byte[] BuildFormIdGrup(uint label, int groupType, params byte[][] chunks)
    {
        var contentLength = chunks.Sum(c => c.Length);
        var grup = new byte[24 + contentLength];
        Encoding.ASCII.GetBytes("GRUP", grup);
        BinaryPrimitives.WriteUInt32LittleEndian(grup.AsSpan(4), (uint)grup.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(grup.AsSpan(8), label);
        BinaryPrimitives.WriteInt32LittleEndian(grup.AsSpan(12), groupType);
        var offset = 24;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(grup.AsSpan(offset));
            offset += chunk.Length;
        }

        return grup;
    }

    private static void WriteGrupHeader(byte[] grup, uint size, string label, int groupType)
    {
        Encoding.ASCII.GetBytes("GRUP", grup);
        BinaryPrimitives.WriteUInt32LittleEndian(grup.AsSpan(4), size);
        Encoding.ASCII.GetBytes(label, grup.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(grup.AsSpan(12), groupType);
    }

    private static byte[] NullTerm(string value)
    {
        var bytes = new byte[value.Length + 1];
        Encoding.ASCII.GetBytes(value, bytes);
        return bytes;
    }
}
