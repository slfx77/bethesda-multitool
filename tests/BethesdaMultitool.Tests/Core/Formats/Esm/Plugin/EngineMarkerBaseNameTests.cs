// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Csv;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin;

/// <summary>
///     A placement whose base is an engine-only marker, which no record names, is listed with the marker's name by the
///     placement reader behind <c>show</c> and <c>esm cell objects</c>, and in <c>cells.csv</c> of <c>esm reports</c>,
///     for Fallout 3 and New Vegas.
/// </summary>
public sealed class EngineMarkerBaseNameTests
{
    private const uint CellId = 0x100;
    private const uint RefId = 0x200;
    private const uint OtherBaseId = 0x300;

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x20u, "PortalMarker")]
    [InlineData(BethesdaGame.Fallout3, 0x17u, "OcclusionMarker")]
    [InlineData(BethesdaGame.Skyrim, 0x20u, null)]
    public async Task PlacementQuery_NamesAnEngineMarkerBaseThatNoRecordNames(BethesdaGame game, uint baseId, string? expected)
    {
        using var temp = CliExeRunner.CreateTempDirectory();
        var path = CliExeRunner.WriteFalloutNvEsm(temp, Fixture(baseId));
        using var source = await UnifiedAnalyzer.AnalyzeAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        // The game is set here, so the test does not hang on how a synthetic plugin is recognized.
        var query = new PlacementQuerySource(source.FilePath, source.FileType, source.Records with { Game = game },
            source.Resolver, source.RawResult, source.Accessor);
        var row = Assert.Single(PlacementQuery.Read(query, RefId));
        Assert.Equal(baseId, row.BaseFormId);
        Assert.Equal(expected, row.BaseEditorId);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x20u, false, "PortalMarker", "PortalMarker")]
    [InlineData(BethesdaGame.Fallout3, 0x17u, false, "OcclusionMarker", "OcclusionMarker")]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x1Fu, false, "", "")]
    [InlineData(BethesdaGame.Skyrim, 0x20u, false, "", "")]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x20u, true, "NamedByARecord", "")]
    public void CellsCsv_NamesAnEngineMarkerBaseThatNoRecordNames(BethesdaGame game, uint baseId, bool named,
        string expectedBase, string expectedObject)
    {
        var editorIds = new Dictionary<uint, string>();
        if (named) { editorIds[baseId] = "NamedByARecord"; }
        var cell = new CellRecord
        {
            FormId = CellId,
            EditorId = "MarkerCell",
            PlacedObjects = [new PlacedReference { FormId = RefId, BaseFormId = baseId, RecordType = "REFR" }]
        };
        var resolver = new FormIdResolver(editorIds, new Dictionary<uint, string>());
        var lines = CsvMiscWriter.GenerateCellsCsv([cell], resolver, game)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = lines[0].Split(',');
        var row = Assert.Single(lines, line => line.StartsWith("OBJ,", StringComparison.Ordinal)).Split(',');
        var baseColumn = Array.IndexOf(header, "BaseEditorID");
        var objectColumn = Array.IndexOf(header, "ObjectEditorID");
        Assert.True(baseColumn > 0 && objectColumn > 0, "cells.csv lost a base name column");
        Assert.Equal(expectedBase, row[baseColumn]);
        // This column holds the base name the parser attached to the reference, which a resolver's name does not fill.
        Assert.Equal(expectedObject, row[objectColumn]);
    }

    private static EsmTestFileBuilder Fixture(uint baseId) => new EsmTestFileBuilder()
        .AddTopLevelGrup("STAT", EsmTestFileBuilder.BuildRecord("STAT", OtherBaseId, 0, ("EDID", Encoding.UTF8.GetBytes("OtherObject\0"))))
        .AddRawChunk(Group(0, 0,
            EsmTestFileBuilder.BuildRecord("CELL", CellId, 0, ("EDID", Encoding.UTF8.GetBytes("MarkerCell\0")), ("DATA", new byte[] { 1 })),
            Group(6, CellId, Group(8, CellId, Placement(baseId)))));

    private static byte[] Placement(uint baseId)
    {
        var coordinates = new byte[24];
        float[] values = [64f, 128f, 32f, 0f, 0f, 0f];
        for (var i = 0; i < values.Length; i++) { BinaryPrimitives.WriteSingleLittleEndian(coordinates.AsSpan(i * 4), values[i]); }
        return EsmTestFileBuilder.BuildRecord("REFR", RefId, 0, ("NAME", BitConverter.GetBytes(baseId)),
            ("EDID", Encoding.UTF8.GetBytes("MarkerRef\0")), ("DATA", coordinates));
    }

    private static byte[] Group(int type, uint label, params byte[][] children)
    {
        var data = new byte[24 + children.Sum(c => c.Length)];
        Encoding.ASCII.GetBytes("GRUP", data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)data.Length);
        if (type == 0) { Encoding.ASCII.GetBytes("CELL", data.AsSpan(8)); }
        else { BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), label); }
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12), type);
        var offset = 24;
        foreach (var child in children) { child.CopyTo(data, offset); offset += child.Length; }
        return data;
    }
}
