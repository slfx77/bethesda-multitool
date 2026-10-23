using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders.AI;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders.World;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin;

/// <summary>
///     Tests for encoders that re-serialize parser-deficient subrecord types through
///     SchemaDictionarySerializer (CSTY/LGTM/WATR) plus narrow typed-field emission
///     (WTHR), and SchemaDictionarySerializer itself.
///     NAVI is intentionally unencoded — its model lacks vertex/triangle/portal arrays.
/// </summary>
public class SchemaDrivenEncoderTests
{
    // ====================================================================================
    // SchemaDictionarySerializer
    // ====================================================================================

    [Fact]
    public void SchemaDictionarySerializer_Serialize_WritesFieldsPerSchemaOrder()
    {
        // Use the LGTM DATA schema (40 bytes) — known layout: AmbientColor (u32) + DirectionalColor (u32) + ...
        var schema = SubrecordSchemaRegistry.GetSchema("DATA", "LGTM", 40);
        Assert.NotNull(schema);

        var values = new Dictionary<string, object?>
        {
            ["AmbientColor"] = 0xABCDEFu,
            ["DirectionalColor"] = 0x12345678u
        };

        var bytes = SchemaDictionarySerializer.Serialize(schema, values);

        Assert.Equal(40, bytes.Length);
        Assert.Equal(0xABCDEFu, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0, 4)));
        Assert.Equal(0x12345678u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4, 4)));
    }

    [Fact]
    public void SchemaDictionarySerializer_Serialize_ZeroFillsMissingFields()
    {
        var schema = SubrecordSchemaRegistry.GetSchema("DATA", "LGTM", 40);
        var bytes = SchemaDictionarySerializer.Serialize(schema!, new Dictionary<string, object?>());

        Assert.Equal(40, bytes.Length);
        Assert.All(bytes, b => Assert.Equal(0, b));
    }

    // ====================================================================================
    // CstyEncoder
    // ====================================================================================

    [Fact]
    public void CstyEncoder_EncodeNew_EmitsCstdCsadCssdWhenDictsPresent()
    {
        var csty = new CombatStyleRecord
        {
            FormId = 0x3500,
            EditorId = "AggressiveStyle",
            StyleData = new Dictionary<string, object?>
            {
                ["DodgeChance"] = (byte)25,
                ["LRChance"] = (byte)50
            },
            AdvancedData = new Dictionary<string, object?>
            {
                ["Value0"] = 1.0f,
                ["Value5"] = 5.0f
            },
            SimpleData = new Dictionary<string, object?>
            {
                ["CoverSearchRadius"] = 100.0f,
                ["TakeCoverChance"] = 0.5f
            }
        };

        var encoded = CstyEncoder.EncodeNew(csty);
        var sigs = encoded.Subrecords.Select(s => s.Signature).ToList();
        Assert.Equal(["EDID", "CSTD", "CSAD", "CSSD"], sigs);

        var cstd = Assert.Single(encoded.Subrecords, s => s.Signature == "CSTD").Bytes;
        Assert.Equal(92, cstd.Length);
        Assert.Equal(25, cstd[0]);
        Assert.Equal(50, cstd[1]);

        var csad = Assert.Single(encoded.Subrecords, s => s.Signature == "CSAD").Bytes;
        Assert.Equal(84, csad.Length);
        Assert.Equal(1.0f, BinaryPrimitives.ReadSingleLittleEndian(csad.AsSpan(0, 4)));
        Assert.Equal(5.0f, BinaryPrimitives.ReadSingleLittleEndian(csad.AsSpan(20, 4)));

        var cssd = Assert.Single(encoded.Subrecords, s => s.Signature == "CSSD").Bytes;
        Assert.Equal(64, cssd.Length);
    }

    [Fact]
    public void CstyEncoder_EncodeNew_OmitsCstdWhenDictNull()
    {
        var csty = new CombatStyleRecord { FormId = 0x3500, EditorId = "Minimal" };
        var encoded = CstyEncoder.EncodeNew(csty);
        var sigs = encoded.Subrecords.Select(s => s.Signature).ToList();
        Assert.Equal(["EDID"], sigs);
    }

    // ====================================================================================
    // LgtmEncoder
    // ====================================================================================

    [Fact]
    public void LgtmEncoder_EncodeNew_DataIs40Bytes()
    {
        var lgtm = new LightingTemplateRecord
        {
            FormId = 0x3600,
            EditorId = "InteriorDefault",
            LightingData = new Dictionary<string, object?>
            {
                ["AmbientColor"] = 0x808080u,
                ["DirectionalColor"] = 0xFFFFFFu
            }
        };

        var encoded = LgtmEncoder.EncodeNew(lgtm);
        var data = Assert.Single(encoded.Subrecords, s => s.Signature == "DATA").Bytes;
        Assert.Equal(40, data.Length);
        Assert.Equal(0x808080u, BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4)));
    }

    [Fact]
    public void LgtmEncoder_EncodeNew_NullDictOmitsDataSubrecord()
    {
        var lgtm = new LightingTemplateRecord { FormId = 0x3600, EditorId = "Empty" };
        var encoded = LgtmEncoder.EncodeNew(lgtm);
        Assert.DoesNotContain(encoded.Subrecords, s => s.Signature == "DATA");
    }

    // ====================================================================================
    // WatrEncoder
    // ====================================================================================

    [Fact]
    public void WatrEncoder_EncodeNew_CanonicalOrderWithAllFields()
    {
        var watr = new WaterRecord
        {
            FormId = 0x3700,
            EditorId = "Lake",
            FullName = "Lake",
            NoiseTexture = "water/noise.dds",
            Opacity = 200,
            WaterFlags = [0x01, 0x02],
            SoundFormId = 0xABC,
            Damage = 5,
            VisualProperties = new Dictionary<string, object?> { ["SunPower"] = 50.0f },
            RelatedWater = new Dictionary<string, object?> { ["Daytime"] = 0x111u }
        };

        var encoded = WatrEncoder.EncodeNew(watr);
        var sigs = encoded.Subrecords.Select(s => s.Signature).ToList();
        Assert.Equal(
            ["EDID", "FULL", "NNAM", "ANAM", "FNAM", "SNAM", "DATA", "DNAM", "GNAM"],
            sigs);

        var anam = Assert.Single(encoded.Subrecords, s => s.Signature == "ANAM").Bytes;
        Assert.Equal(200, anam[0]);

        var data = Assert.Single(encoded.Subrecords, s => s.Signature == "DATA").Bytes;
        Assert.Equal(2, data.Length);
        Assert.Equal((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(data));

        var dnam = Assert.Single(encoded.Subrecords, s => s.Signature == "DNAM").Bytes;
        Assert.Equal(196, dnam.Length);

        var gnam = Assert.Single(encoded.Subrecords, s => s.Signature == "GNAM").Bytes;
        Assert.Equal(12, gnam.Length);
        Assert.Equal(0x111u, BinaryPrimitives.ReadUInt32LittleEndian(gnam.AsSpan(0, 4)));
    }

    // The 196-byte DNAM tail (fHeightUVScale0..2, then fAmplitude0..2) the WATR legacy-form cases expect.
    private static readonly float[] LegacyDataLoadedTail = [100f, 100f, 100f, 1f, 0.5f, 0.25f];
    private static readonly float[] StoredUvScalesZeroAmplitudes = [64f, 64f, 64f, 0f, 0f, 0f];

    [Fact]
    public void WatrEncoder_EncodeNew_LegacyDataFormWritesWhatTheEngineLoads()
    {
        // TESWaterForm::Load (tools/GhidraProject/water_rendering_decompiled.txt:5422-5444) reads the legacy
        // 186-byte DATA into its 196-byte shader data, then sets the UV scales to 100, the amplitude scales to
        // 1.0/0.5/0.25 and the damage to 0. The converted record must read in the game as the original did.
        var stored = ClassicVisualFields(ClassicWaterLoadRule.LegacyData186);
        var encoded = WatrEncoder.EncodeNew(OldWater(stored));

        var dnam = Assert.Single(encoded.Subrecords, s => s.Signature == "DNAM").Bytes;
        Assert.Equal(196, dnam.Length);
        Assert.Equal(0x00_30_20_10u, BinaryPrimitives.ReadUInt32LittleEndian(dnam.AsSpan(40, 4)));
        Assert.Equal(LegacyDataLoadedTail, FloatsAt(dnam, 172, 6));
        var data = Assert.Single(encoded.Subrecords, s => s.Signature == "DATA").Bytes;
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(data));

        // The stored dictionary keeps its own values.
        Assert.Equal(64f, stored["NoiseLayer1UVScale"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", stored.Keys);

        // Near miss: the same fields without the form fact encode as before, byte for byte the schema
        // serializer's zero fill (amplitudes 0) with the stored UV scales and damage.
        var unnamed = new Dictionary<string, object?>(stored);
        Assert.True(unnamed.Remove(ClassicWaterLoadRule.FormKey));
        var plain = WatrEncoder.EncodeNew(OldWater(unnamed));
        var plainDnam = Assert.Single(plain.Subrecords, s => s.Signature == "DNAM").Bytes;
        var schema = SubrecordSchemaRegistry.GetSchema("DNAM", "WATR", 196);
        Assert.NotNull(schema);
        Assert.Equal(SchemaDictionarySerializer.Serialize(schema, unnamed), plainDnam);
        Assert.Equal(StoredUvScalesZeroAmplitudes, FloatsAt(plainDnam, 172, 6));
        var plainData = Assert.Single(plain.Subrecords, s => s.Signature == "DATA").Bytes;
        Assert.Equal((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(plainData));
    }

    [Fact]
    public void WatrEncoder_EncodeNew_ShortDnamFormKeepsItsUvScalesAndDamage()
    {
        // The 184-byte DNAM: the engine reads it into the same struct with a 196-byte cap, so the amplitude
        // scales keep their prior values, 0 in the record's Xbox 360 twins (Inferred). Near miss: the DATA rule
        // would write 100 over the stored UV scales and zero the damage.
        var encoded = WatrEncoder.EncodeNew(OldWater(ClassicVisualFields(ClassicWaterLoadRule.Dnam184)));

        var dnam = Assert.Single(encoded.Subrecords, s => s.Signature == "DNAM").Bytes;
        Assert.Equal(StoredUvScalesZeroAmplitudes, FloatsAt(dnam, 172, 6));
        Assert.NotEqual(LegacyDataLoadedTail, FloatsAt(dnam, 172, 6));
        var data = Assert.Single(encoded.Subrecords, s => s.Signature == "DATA").Bytes;
        Assert.Equal((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(data));
    }

    private static Dictionary<string, object?> ClassicVisualFields(string form)
    {
        return new Dictionary<string, object?>
        {
            ["ShallowColor"] = 0x00_30_20_10u,
            ["NoiseLayer1UVScale"] = 64f,
            ["NoiseLayer2UVScale"] = 64f,
            ["NoiseLayer3UVScale"] = 64f,
            [ClassicWaterLoadRule.FormKey] = form
        };
    }

    private static WaterRecord OldWater(Dictionary<string, object?> visualProperties)
    {
        return new WaterRecord
        {
            FormId = 0x3701, EditorId = "OldWater", Damage = 5, VisualProperties = visualProperties
        };
    }

    private static float[] FloatsAt(byte[] bytes, int offset, int count)
    {
        var values = new float[count];
        for (var i = 0; i < count; i++)
        {
            var start = offset + i * sizeof(float);
            values[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(start, sizeof(float)));
        }

        return values;
    }

    // ====================================================================================
    // WthrEncoder
    // ====================================================================================

    [Fact]
    public void WthrEncoder_EncodeNew_EmitsTypedFieldsOnly()
    {
        var wthr = new WeatherRecord
        {
            FormId = 0x3800,
            EditorId = "SunnyDay",
            ImageSpaceModifier = 0x100,
            Sounds =
            [
                new WeatherSound { SoundFormId = 0x200, Type = 1 },
                new WeatherSound { SoundFormId = 0x300, Type = 2 }
            ]
        };

        var encoded = WthrEncoder.EncodeNew(wthr);
        var sigs = encoded.Subrecords.Select(s => s.Signature).ToList();
        Assert.Equal(["EDID", "INAM", "SNAM", "SNAM"], sigs);

        var snams = encoded.Subrecords.Where(s => s.Signature == "SNAM").ToList();
        Assert.Equal(8, snams[0].Bytes.Length);
        Assert.Equal(0x200u, BinaryPrimitives.ReadUInt32LittleEndian(snams[0].Bytes.AsSpan(0, 4)));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(snams[0].Bytes.AsSpan(4, 4)));
    }

    [Fact]
    public void WthrEncoder_EncodeNew_AlwaysWarnsAboutVisualSubrecords()
    {
        var wthr = new WeatherRecord { FormId = 0x3800, EditorId = "Any" };
        var encoded = WthrEncoder.EncodeNew(wthr);
        Assert.Contains(encoded.Warnings, w => w.Contains("visual subrecords"));
    }

    // ====================================================================================
    // Cross-encoder warning check
    // ====================================================================================

    [Fact]
    public void SchemaDrivenEncoders_EmitWarningWhenEditorIdMissing()
    {
        Assert.Contains(CstyEncoder.EncodeNew(new CombatStyleRecord { FormId = 1 }).Warnings,
            w => w.Contains("has no EditorId"));
        Assert.Contains(LgtmEncoder.EncodeNew(new LightingTemplateRecord { FormId = 1 }).Warnings,
            w => w.Contains("has no EditorId"));
        Assert.Contains(WatrEncoder.EncodeNew(new WaterRecord { FormId = 1 }).Warnings,
            w => w.Contains("has no EditorId"));
        Assert.Contains(WthrEncoder.EncodeNew(new WeatherRecord { FormId = 1 }).Warnings,
            w => w.Contains("has no EditorId"));
    }
}