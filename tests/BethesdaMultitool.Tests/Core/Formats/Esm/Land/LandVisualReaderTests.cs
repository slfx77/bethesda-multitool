using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Subrecords;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>LAND colors, normals and texture layers are read from the plugin when asked for, as the scan parsed them.</summary>
[Collection("Logger")]
public sealed class LandVisualReaderTests : IDisposable
{
    private const int HeaderSize = 24;
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-land-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task ALoadedPluginAnswersAsTheParsedRecordDoes()
    {
        var (parsed, loaded) = await LoadAsync();

        Assert.True(loaded.IsReadOnDemand);
        Assert.Equal((true, true, true), (loaded.HasVertexColors, loaded.HasVertexNormals, loaded.HasTextureLayers));
        Assert.Equal([0x00000101u, 0x00000102u], loaded.LayerTextureFormIds);
        AssertSame(parsed, loaded);
        Assert.Same(loaded.VertexColors, loaded.VertexColors); // Held with the cells read last.
    }

    [Fact]
    public async Task AValueThatIsSetReplacesTheStoredOneAlone()
    {
        var (parsed, loaded) = await LoadAsync();

        var changed = loaded with { VertexColors = null, TextureLayers = [] };

        Assert.Equal((false, true, false), (changed.HasVertexColors, changed.HasVertexNormals, changed.HasTextureLayers));
        Assert.Null(changed.VertexColors);
        Assert.Empty(changed.TextureLayers);
        Assert.Empty(changed.LayerTextureFormIds);
        Assert.Equal(parsed.VertexNormals, changed.VertexNormals);
        AssertSame(parsed, loaded);
    }

    [Fact]
    public async Task ALoadOrderCopyStillReadsAndMapsItsTextures()
    {
        var (parsed, loaded) = await LoadAsync();

        var copy = RecordCollectionFormIdRebaser.RebaseModel(loaded, Map, default);

        Assert.True(copy.IsReadOnDemand);
        Assert.Equal([Map(0x101), Map(0x102)], copy.LayerTextureFormIds);
        AssertSame(RecordCollectionFormIdRebaser.RebaseModel(parsed, Map, default), copy);
        AssertSame(parsed, loaded);

        static uint Map(uint id) => id | 0x05000000;
    }

    private static void AssertSame(LandVisualData expected, LandVisualData actual)
    {
        Assert.Equal(expected.VertexColors, actual.VertexColors);
        Assert.Equal(expected.VertexNormals, actual.VertexNormals);
        Assert.Equal(expected.TextureIndices, actual.TextureIndices);
        Assert.Equal(expected.TextureLayers.Select(static layer => layer with { BlendEntries = null! }),
            actual.TextureLayers.Select(static layer => layer with { BlendEntries = null! }));
        Assert.Equal(expected.TextureLayers.Select(static layer => layer.BlendEntries),
            actual.TextureLayers.Select(static layer => layer.BlendEntries));
        Assert.Equal((expected.Source, expected.VertexColorsSource, expected.VertexNormalsSource, expected.TextureLayersSource),
            (actual.Source, actual.VertexColorsSource, actual.VertexNormalsSource, actual.TextureLayersSource));
    }

    private async Task<(LandVisualData Parsed, LandVisualData Loaded)> LoadAsync()
    {
        var land = EsmTestFileBuilder.BuildRecord("LAND", 0x00002001, 0,
            ("DATA", new byte[4]),
            ("VNML", Pattern(33 * 33 * 3, 7)),
            ("VCLR", Pattern(33 * 33 * 3, 13)),
            ("BTXT", Texture(0x00000101, 0)),
            ("ATXT", Texture(0x00000102, 1)),
            ("VTXT", Blends()));
        var plugin = Path.Combine(_folder, "Land.esm");
        await File.WriteAllBytesAsync(plugin, new EsmTestFileBuilder().AddTopLevelGrup("LAND", land).Build(),
            TestContext.Current.CancellationToken);
        using var loaded = await SemanticFileLoader.LoadAsync(plugin, cancellationToken: TestContext.Current.CancellationToken);
        var scanned = Assert.Single(loaded.RawResult.EsmRecords!.LandRecords);
        var data = land[HeaderSize..];
        var parsed = LandSubrecordParser.Parse(data, data.Length, false, scanned.Header.Offset).VisualData;
        return (parsed!, scanned.VisualData!);
    }

    private static byte[] Pattern(int length, int step) =>
        Enumerable.Range(0, length).Select(i => (byte)(i * step)).ToArray();

    private static byte[] Texture(uint formId, ushort layer)
    {
        var data = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(data, formId);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), layer);
        return data;
    }

    private static byte[] Blends()
    {
        var data = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 12);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), 0.25f);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), 288);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(12), 1f);
        return data;
    }
}
