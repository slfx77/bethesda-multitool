using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Esm;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exact dump selectors must reach late records without hiding duplicate occurrences.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class EsmDumpSelectionTests
{
    private const int UnrelatedRecordCount = 100_001;
    private const uint TargetFormId = 0x00791944;
    private const uint UnrelatedFormId = 0x00000042;

    [Theory]
    [InlineData(false, 24)]
    [InlineData(true, 24)]
    [InlineData(false, 20)]
    [InlineData(true, 20)]
    public void ExactSelectorsReachPastUnrelatedRecordCap(bool bigEndian, int headerSize)
    {
        var (data, lastOffset, _) = LargeSequence(bigEndian, headerSize);
        var format = headerSize == 20 ? PluginFormat.Oblivion : PluginFormat.Fnv;

        var byFormId = Assert.Single(EsmRecordParser.ScanForRecordType(data, bigEndian, "REFR", format,
            formId: TargetFormId));
        var byOffset = Assert.Single(EsmRecordParser.ScanForRecordType(data, bigEndian, "REFR", format,
            recordOffset: lastOffset));

        Assert.Equal(TargetFormId, byFormId.FormId);
        Assert.Equal(lastOffset, byFormId.Offset);
        Assert.Equal(headerSize, byFormId.RecordHeaderSize);
        Assert.Equal(TargetFormId, byOffset.FormId);
        Assert.Equal(lastOffset, byOffset.Offset);
        Assert.Equal(headerSize, byOffset.RecordHeaderSize);
    }

    [Fact]
    public void UnfilteredScanKeepsItsExistingResultCap()
    {
        var (data, _, _) = LargeSequence();

        var records = EsmRecordParser.ScanForRecordType(data, false, "REFR");

        Assert.Equal(100_000, records.Count);
        Assert.All(records, record => Assert.Equal(UnrelatedFormId, record.FormId));
    }

    [Fact]
    public void FormIdSelectionRetainsDistantDuplicateOccurrences()
    {
        var (data, lastOffset, _) = LargeSequence(duplicate: true);

        var records = EsmRecordParser.ScanForRecordType(data, false, "REFR", formId: TargetFormId);

        Assert.Equal(2, records.Count);
        Assert.Equal(0u, records[0].Offset);
        Assert.Equal(lastOffset, records[1].Offset);
        Assert.All(records, record => Assert.Equal(TargetFormId, record.FormId));
        Assert.Empty(EsmRecordParser.ScanForRecordType(data, false, "REFR",
            formId: UnrelatedFormId, recordOffset: lastOffset));
    }

    [Fact]
    public void UnmatchedValidRecordSkipsItsWholePayload()
    {
        var nested = Record(TargetFormId, 1, false, 24);
        var unrelated = EsmTestFileBuilder.BuildRecord("REFR", UnrelatedFormId, 0, ("DATA", nested));
        var selected = Record(TargetFormId, 2, false, 24);
        byte[] data = [.. unrelated, .. selected];

        var record = Assert.Single(EsmRecordParser.ScanForRecordType(data, false, "REFR", formId: TargetFormId));

        Assert.Equal((uint)unrelated.Length, record.Offset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DumpCommandFindsLateFormIdOrOffset(bool selectByOffset)
    {
        var (records, offset, payload) = LargeSequence();
        using var directory = new TemporaryDirectory();
        var source = directory.WritePlugin(records, out var prefixLength);
        var expectedOffset = offset + prefixLength;
        var output = directory.OutputPath;
        var selector = selectByOffset ? "--offset" : "--formid";
        var value = selectByOffset ? Hex(expectedOffset) : Hex(TargetFormId);

        var (exitCode, _) = await Invoke(source, selector, value, "--output", output);

        Assert.Equal(0, exitCode);
        AssertPayload(output, payload, expectedOffset);
    }

    [Fact]
    public async Task DumpCommandRefusesDistantDuplicatesEvenWhenDisplayLimitIsOne()
    {
        var (records, _, _) = LargeSequence(duplicate: true);
        using var directory = new TemporaryDirectory();
        var source = directory.WritePlugin(records, out _);
        using var errors = new StringWriter(CultureInfo.InvariantCulture);
        var previousError = Console.Error;
        try
        {
            Console.SetError(errors);
            var (exitCode, _) = await Invoke(source, "--formid", Hex(TargetFormId), "--limit", "1",
                "--output", directory.OutputPath);

            Assert.Equal(1, exitCode);
            Assert.Contains("matched 2", errors.ToString(), StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.GetDirectoryName(directory.OutputPath)));
        }
        finally
        {
            Console.SetError(previousError);
        }
    }

    [Fact]
    public async Task DumpCommandExportsChosenDuplicateWhenExactOffsetIsProvided()
    {
        var (records, offset, payload) = LargeSequence(duplicate: true);
        using var directory = new TemporaryDirectory();
        var source = directory.WritePlugin(records, out var prefixLength);
        var expectedOffset = offset + prefixLength;

        var (exitCode, _) = await Invoke(source, "--formid", Hex(TargetFormId), "--offset", Hex(expectedOffset),
            "--limit", "1", "--output", directory.OutputPath);

        Assert.Equal(0, exitCode);
        AssertPayload(directory.OutputPath, payload, expectedOffset);
    }

    [Theory]
    [InlineData("missing-id")]
    [InlineData("missing-offset")]
    [InlineData("mismatched-pair")]
    public async Task DumpCommandDoesNotCreateOutputForMissingOrConflictingSelectors(string selection)
    {
        var record = Record(TargetFormId, 2, false, 24);
        using var directory = new TemporaryDirectory();
        var source = directory.WritePlugin(record, out var offset);
        string[] selectors = selection switch
        {
            "missing-id" => ["--formid", Hex(UnrelatedFormId)],
            "missing-offset" => ["--offset", Hex(offset + 1)],
            _ => ["--formid", Hex(UnrelatedFormId), "--offset", Hex(offset)]
        };

        var (exitCode, _) = await Invoke(source, [.. selectors, "--output", directory.OutputPath]);

        Assert.Equal(1, exitCode);
        Assert.False(Directory.Exists(Path.GetDirectoryName(directory.OutputPath)));
    }

    /// <summary>Repeat one compact encoded record; do not allocate a domain object per unrelated occurrence.</summary>
    private static (byte[] Data, uint LastOffset, byte[] Payload) LargeSequence(
        bool bigEndian = false, int headerSize = 24, bool duplicate = false)
    {
        var unrelated = Record(UnrelatedFormId, 0, bigEndian, headerSize);
        byte[] first = duplicate ? Record(TargetFormId, 1, bigEndian, headerSize) : [];
        var last = Record(TargetFormId, 2, bigEndian, headerSize);
        var lastOffset = first.Length + UnrelatedRecordCount * unrelated.Length;
        var data = new byte[lastOffset + last.Length];
        first.CopyTo(data, 0);
        for (var index = 0; index < UnrelatedRecordCount; index++)
        {
            unrelated.CopyTo(data, first.Length + index * unrelated.Length);
        }
        last.CopyTo(data, lastOffset);
        return (data, (uint)lastOffset, last[headerSize..]);
    }

    /// <summary>Use the existing fixture encoder, adapting only the explicitly tested header and byte order.</summary>
    private static byte[] Record(uint formId, byte value, bool bigEndian, int headerSize)
    {
        var encoded = EsmTestFileBuilder.BuildRecord("REFR", formId, 0, ("NAME", new byte[] { value, 0, 0, 0 }));
        byte[] record = headerSize == 24 ? encoded : [.. encoded[..20], .. encoded[24..]];
        if (bigEndian)
        {
            Array.Reverse(record, 0, 4);
            BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(4), (uint)(record.Length - headerSize));
            BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(12), formId);
            Array.Reverse(record, headerSize, 4);
            BinaryPrimitives.WriteUInt16BigEndian(record.AsSpan(headerSize + 4), 4);
        }
        return record;
    }

    /// <summary>Verify the public command's selected bytes and physical-identity sidecar together.</summary>
    private static void AssertPayload(string output, byte[] payload, uint offset)
    {
        Assert.Equal(payload, File.ReadAllBytes(output));
        using var metadata = JsonDocument.Parse(File.ReadAllText(output + ".json"));
        var root = metadata.RootElement;
        Assert.Equal("00791944", root.GetProperty("formId").GetString());
        Assert.Equal(offset, root.GetProperty("recordOffset").GetUInt32());
        Assert.Equal(offset + 24, root.GetProperty("payloadOffset").GetUInt32());
        Assert.Equal(24, root.GetProperty("recordHeaderLength").GetInt32());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(), root.GetProperty("sha256").GetString());
    }

    /// <summary>Exercise public argument parsing and command execution with the established recording console.</summary>
    private static Task<(int ExitCode, string Output)> Invoke(string source, params string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(EsmDumpCommand.CreateDumpCommand(), [source, "REFR", .. arguments],
            TestContext.Current.CancellationToken);

    private static string Hex(uint value) => value.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>Owns only the synthetic plugin and its optional payload output for one test.</summary>
    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "esm-dump-selection-" + Guid.NewGuid().ToString("N"));

        public string OutputPath => Path.Combine(_path, "output", "payload.bin");

        public string WritePlugin(byte[] records, out uint prefixLength)
        {
            var data = new EsmTestFileBuilder().AddRawChunk(records).Build();
            prefixLength = (uint)(data.Length - records.Length);
            Directory.CreateDirectory(_path);
            var path = Path.Combine(_path, "FalloutNV.esm");
            File.WriteAllBytes(path, data);
            return path;
        }

        public void Dispose()
        {
            if (Directory.Exists(_path)) { Directory.Delete(_path, true); }
        }
    }
}
