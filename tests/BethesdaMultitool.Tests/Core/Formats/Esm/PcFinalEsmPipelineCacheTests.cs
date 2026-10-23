using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     Default-suite guard for the retail ESM harness. It runs <see cref="PcFinalEsmPipelineCache" />'s own pipeline
///     on a one-record FNV plugin, so the harness must resolve the game the way production does (EsmFileAnalyzer reads
///     it with GameDetector.DetectFromBytes). Left Unknown, the parse skips every FO3/FNV-gated branch: the 196-byte
///     WATR DNAM is never decoded and WaterAppearance.FromWaterRecord returns null, which is how
///     FnvWaterTypeRetailTests failed on Bucket-B while every synthetic water test, which sets the game itself, passed.
/// </summary>
public sealed class PcFinalEsmPipelineCacheTests
{
    private static readonly byte[] ReflectiveFlags = [0x02];

    [Fact]
    public void Build_ResolvesTheGameFromTheFileAndDecodesTheClassicWatrDnam()
    {
        // NVCleanWater's three DNAM colors as the retail master stores them (offsets 40, 44 and 48).
        var dnam = new byte[196];
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(40), 0x00424B34);
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(44), 0x00222916);
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(48), 0x00172015);
        var water = EsmTestFileBuilder.BuildRecord("WATR", 0x001009CA, 0,
            ("EDID", Encoding.ASCII.GetBytes("NVCleanWater\0")),
            ("FNAM", ReflectiveFlags),
            ("DNAM", dnam));
        var fileData = new EsmTestFileBuilder().AddTopLevelGrup("WATR", water).Build();

        var path = Path.Combine(Path.GetTempPath(), $"bmt-harness-water-{Guid.NewGuid():N}.esm");
        File.WriteAllBytes(path, fileData);
        try
        {
            var result = PcFinalEsmPipelineCache.Build(path);

            // The builder writes HEDR 1.34, which GameDetector resolves to New Vegas; the parse must carry it.
            Assert.Equal(BethesdaGame.FalloutNewVegas, result.ScanResult.Game);
            Assert.Equal(BethesdaGame.FalloutNewVegas, result.Collection.Game);
            var record = Assert.Single(result.Collection.Water);
            Assert.NotNull(record.VisualProperties);
            var appearance = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(record));
            Assert.Equal((0x34, 0x4B, 0x42), appearance.Shallow);
            Assert.Equal((0x16, 0x29, 0x22), appearance.Deep);
            Assert.Equal((0x15, 0x20, 0x17), appearance.Reflection);
        }
        finally
        {
            File.Delete(path);
        }
    }
}