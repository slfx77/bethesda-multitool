using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.App;

public sealed class MoonGmstRegistryTests
{
    [Fact]
    public void BuildGameSettingIndex_PreservesCelestialOverridesCaseInsensitively()
    {
        var settings = new List<GameSettingRecord>
        {
            FloatSetting(0x101, "fMasserSpeed", 0.42f),
            FloatSetting(0x102, "fMasserZOffset", 31f),
            FloatSetting(0x103, "fMasserAngleFadeStart", 38f),
            FloatSetting(0x104, "fMasserAngleFadeEnd", 17f),
            FloatSetting(0x105, "fSecundaSpeed", 0.33f),
            FloatSetting(0x106, "fSecundaZOffset", 49f),
            FloatSetting(0x107, "fSecundaAngleFadeStart", 36f),
            FloatSetting(0x108, "fSecundaAngleFadeEnd", 19f)
        };

        var index = GameSettingRegistry.BuildIndex(settings);

        Assert.Equal(settings.Count, index.Count);
        Assert.Equal(0.42f, index["FMASSERSPEED"].FloatValue);
        Assert.Equal(17f, index["fmasseranglefadeend"].FloatValue);
        Assert.Equal(0.33f, index["FSECUNDASPEED"].FloatValue);
        Assert.Equal(19f, index["fsecundaanglefadeend"].FloatValue);
    }

    [Fact]
    public void BuildGameSettingIndex_LoadOrderOverrideWinsBeforeLookup()
    {
        const uint masserSpeedFormId = 0x0002D4E7;
        var master = new RecordCollection
        {
            GameSettings = [FloatSetting(masserSpeedFormId, "fMasserSpeed", 0.25f)]
        };
        var plugin = new RecordCollection
        {
            GameSettings = [FloatSetting(masserSpeedFormId, "fMasserSpeed", 0.42f)]
        };

        var merged = master.MergeWith(plugin);
        var index = GameSettingRegistry.BuildIndex(merged.GameSettings);

        Assert.Single(merged.GameSettings);
        Assert.Equal(0.42f, index["FMASSERSPEED"].FloatValue);
    }

    /// <summary>The schema bridge preserves authored float settings for atmosphere lookup and the generic record browser.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, 20)]
    [InlineData(BethesdaGame.Skyrim, 24)]
    [InlineData(BethesdaGame.Fallout4, 24)]
    public void ParseAll_SchemaBridgeRetainsAuthoredAtmosphereSetting(BethesdaGame game, int headerSize)
    {
        const uint formId = 0x00014EBB;
        const string editorId = "fDaytimeColorExtension";
        var bytes = BuildRecordBytes(formId, "GMST", false,
            ("EDID", NullTermString(editorId)), ("DATA", new byte[] { 0x00, 0x00, 0x80, 0x3F }));
        if (headerSize == 20)
        {
            bytes = [.. bytes.AsSpan(0, 20), .. bytes.AsSpan(24)];
        }

        var original = bytes.ToArray();
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords =
            [
                new DetectedMainRecord("GMST", (uint)(bytes.Length - headerSize), 0, formId, 0, false)
                {
                    HeaderSize = headerSize
                }
            ]
        };
        var parser = new RecordParser(scan, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        var records = parser.ParseAll(cancellationToken: TestContext.Current.CancellationToken);
        var setting = Assert.Single(records.GameSettings);
        Assert.Equal(formId, setting.FormId);
        Assert.Equal(editorId, setting.EditorId);
        Assert.Equal(GameSettingType.Float, setting.ValueType);
        Assert.Equal(1f, setting.FloatValue);
        var generic = Assert.Single(records.GenericRecords);
        Assert.Equal("GMST", generic.RecordType);
        Assert.Equal(formId, generic.FormId);
        Assert.Equal(editorId, generic.EditorId);
        var index = GameSettingRegistry.BuildIndex(records.GameSettings);
        Assert.Same(setting, index["FDAYTIMECOLOREXTENSION"]);
        Assert.Equal(original, bytes);
    }

    private static GameSettingRecord FloatSetting(uint formId, string editorId, float value)
    {
        return new GameSettingRecord
        {
            FormId = formId,
            EditorId = editorId,
            ValueType = GameSettingType.Float,
            FloatValue = value
        };
    }
}