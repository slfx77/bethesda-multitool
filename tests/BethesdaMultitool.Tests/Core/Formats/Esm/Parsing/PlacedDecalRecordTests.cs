using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Coverage;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>What the records say about placed decals: the box or factors of a reference, and a texture set's settings.</summary>
public sealed class PlacedDecalRecordTests
{
    private const uint TextureSet = 0x000F6D8A;
    private const uint Placement = 0x00150550;

    [Fact]
    public void EveryReaderFindsTheBoxAndTheFactorsOfAReference()
    {
        var record = BuildRecordBytes(Placement, "REFR", false,
            ("NAME", BitConverter.GetBytes(TextureSet)),
            ("XPRM", [.. Floats(64f, 16f, 32f, 1f, 1f, 1f, 1f), 1, 0, 0, 0]),
            ("XPDD", Floats(1.5f, 0.5f)));
        PlacedDecalBox?[] found = [Descriptors(record), World(record), Parsed()];

        Assert.All(found, static box =>
        {
            Assert.NotNull(box);
            Assert.Equal(new Vector3(64f, 16f, 32f), box.HalfExtents);
            Assert.Equal(new Vector2(1.5f, 0.5f), box.SizeFactors);
        });
    }

    [Fact]
    public void ABoxWithoutASizeIsNoBox()
    {
        var record = BuildRecordBytes(Placement, "REFR", false,
            ("NAME", BitConverter.GetBytes(TextureSet)),
            ("XPRM", [.. Floats(64f, 0f, 32f, 1f, 1f, 1f, 1f), 1, 0, 0, 0]));

        Assert.Null(World(record));
    }

    [Fact]
    public void StarfieldWritesTheWholeBoxAndAnOpacity()
    {
        var record = BuildRecordBytes(Placement, "REFR", false,
            ("NAME", BitConverter.GetBytes(TextureSet)),
            ("XPDD", [.. Floats(1f, 2f, 0.4f), 1, 0xAB, 0xAB, 0xAB]),
            ("XCDD", Floats(3f, 4f, 0.5f)));

        Assert.All([Descriptors(record), World(record)], static box => Assert.Equal(
            new PlacedDecalBox
            {
                HalfExtents = new Vector3(1.5f, 2f, 0.25f),
                SizeFactors = new Vector2(1f, 2f),
                Opacity = 0.4f
            }, box));
    }

    [Fact]
    public void AStarfieldDecalNamesItsMaterialThroughAForm()
    {
        const uint form = 0x1DA3;
        byte[] path =
        [
            .. "BETH"u8, 8, 0, 0, 0, 4, 0, 0, 0, 5, 0, 0, 0,
            .. "STRT"u8, 29, 0, 0, 0, .. "BGSMaterialPathForm\0Material\0"u8,
            .. "TYPE"u8, 4, 0, 0, 0, 1, 0, 0, 0,
            .. "CLAS"u8, 24, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 20, 0, 0, 0, 2, 255, 255, 255, 24, 1, 8, 0,
            .. "OBJT"u8, 17, 0, 0, 0, 0, 0, 0, 0, 11, 0, .. "Decal\\A.mat"u8
        ];
        var builder = new EsmTestFileBuilder();
        builder.AddTopLevelGrup("MTPT", EsmTestFileBuilder.BuildRecord("MTPT", form, 0, ("REFL", path)));
        builder.AddTopLevelGrup("PDCL", EsmTestFileBuilder.BuildRecord("PDCL", TextureSet, 0,
            ("OBND", Floats(-1f, -2f, -0.5f, 1f, 2f, 0.5f)), ("DODT", BitConverter.GetBytes(form))));

        var decal = Assert.Single(builder.BuildAndAnalyze().Collection.ProjectedDecals).Value;

        Assert.Equal((TextureSet, @"materials\Decal\A.mat", new Vector3(2f, 4f, 1f)),
            (decal.FormId, decal.MaterialPath, decal.Size));
    }

    [Fact]
    public void Fallout76KeepsItsShorterDecalSettings()
    {
        var set = ParseSet(
            ("TX00", NullTermString("decals/puddle_d.dds")),
            ("TX08", NullTermString("decals/puddle_r.dds")),
            ("TX09", NullTermString("decals/puddle_l.dds")),
            ("DODT", [.. Floats(16f, 32f, 8f, 24f, 12f, 0.5f), 3, 0, 0, 0]));

        Assert.Equal("decals/puddle_r.dds", set.Texture08);
        Assert.Equal("decals/puddle_l.dds", set.Texture09);
        var settings = set.DecalData;
        Assert.NotNull(settings);
        Assert.Equal((16f, 32f, 8f, 24f, 12f),
            (settings.MinWidth, settings.MaxWidth, settings.MinHeight, settings.MaxHeight, settings.Depth));
        Assert.Equal(0.5f, settings.ParallaxScale);
        Assert.Equal(TxstDecalData.Parallax | TxstDecalData.AlphaBlending | TxstDecalData.WholeTexture, settings.Flags);
    }

    private static PlacedDecalBox? Descriptors(byte[] record)
    {
        var file = new EsmTestFileBuilder().AddTopLevelGrup("REFR", record).Build();
        return Assert.Single(EsmDescriptorScanner.Scan(file).ScanResult.RefrRecords).DecalBox;
    }

    private static PlacedDecalBox? World(byte[] record)
    {
        var found = MakeScanResult([new DetectedMainRecord("REFR", (uint)(record.Length - 24), 0, Placement, 0, false)]);
        using var file = MemoryMappedFile.CreateNew(null, record.Length);
        using var view = file.CreateViewAccessor(0, record.Length);
        view.WriteArray(0, record, 0, record.Length);
        EsmWorldExtractor.ExtractRefrRecords(view, record.Length, found);
        return Assert.Single(found.RefrRecords).DecalBox;
    }

    private static PlacedDecalBox? Parsed()
    {
        var record = new ParsedMainRecord
        {
            Header = new MainRecordHeader { Signature = "REFR", FormId = Placement },
            Subrecords =
            [
                new ParsedSubrecord { Signature = "NAME", Data = BitConverter.GetBytes(TextureSet) },
                new ParsedSubrecord { Signature = "XPRM", Data = [.. Floats(64f, 16f, 32f, 1f, 1f, 1f, 1f), 1, 0, 0, 0] },
                new ParsedSubrecord { Signature = "XPDD", Data = Floats(1.5f, 0.5f) }
            ]
        };
        var found = new EsmRecordScanResult();
        EsmDataExtractor.ExtractRefrRecordsFromParsed(found, [record], false);
        return Assert.Single(found.RefrRecords).DecalBox;
    }

    private static TextureSetRecord ParseSet(params (string Signature, byte[] Data)[] fields)
    {
        var record = BuildRecordBytes(TextureSet, "TXST", false, fields);
        using var file = MemoryMappedFile.CreateNew(null, record.Length);
        using var view = file.CreateViewAccessor(0, record.Length);
        view.WriteArray(0, record, 0, record.Length);
        var parser = new RecordParser(
            MakeScanResult([new DetectedMainRecord("TXST", (uint)(record.Length - 24), 0, TextureSet, 0, false)]),
            accessor: view, fileSize: record.Length);
        return Assert.Single(parser.ParseAll().TextureSets);
    }

    private static byte[] Floats(params float[] values)
    {
        var data = new byte[values.Length * sizeof(float)];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * sizeof(float)), values[i]);
        }

        return data;
    }
}
