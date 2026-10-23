using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers.Encoders;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     The FO3/FNV WATR visual struct's two simulator starting sizes carry the engine's names: +72 is
///     fRainSize (RainStartingSize) and +92 is fDisplacementSize (DisplacementStartingSize), as WaterShaderData
///     in the FNV MemDebug PDB names them (Core/Formats/Esm/Runtime/pdb_layouts.json). xEdit labels them the
///     other way, and so did BMT's schema: that swapped reading is the near miss every case here rejects. Labels
///     only, so the Xbox 360 converter and the dictionary round trip stay byte for byte as they were.
/// </summary>
public sealed class ClassicWaterSimulatorNameTests
{
    // Oblivion's rain size and displacement size defaults (16 of 17 and 17 of 17 retail waters), which
    // FalloutNV.esm keeps at +72 (52 of 78) and +92 (71 of 78).
    private const float RainSize = 0.01f;
    private const float DisplacementSize = 0.05f;

    [Theory]
    [InlineData("DNAM", 196)]
    [InlineData("DNAM", 184)]
    [InlineData("DATA", 186)]
    public void EachStartingSizeLabelSitsAtItsEngineOffset(string signature, int length)
    {
        var schema = SubrecordSchemaRegistry.GetSchema(signature, "WATR", length);
        Assert.NotNull(schema);

        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var offset = 0;
        foreach (var field in schema.Fields)
        {
            if (field.Type != SubrecordFieldType.Padding)
            {
                offsets[field.Name] = offset;
            }

            offset += field.EffectiveSize;
        }

        Assert.Equal(length, offset);
        Assert.Equal(68, offsets["RainDampner"]);
        Assert.Equal(72, offsets["RainStartingSize"]);
        Assert.Equal(76, offsets["DisplacementForce"]);
        Assert.Equal(88, offsets["DisplacementDampner"]);
        Assert.Equal(92, offsets["DisplacementStartingSize"]);
    }

    [Theory]
    [InlineData("DNAM", 196, false)]
    [InlineData("DNAM", 196, true)]
    [InlineData("DNAM", 184, false)]
    [InlineData("DATA", 186, false)]
    public void TheSchemaReadsEachSizeUnderTheEngineName(string signature, int length, bool bigEndian)
    {
        var payload = new byte[length];
        WriteFloat(payload, 72, RainSize, bigEndian);
        WriteFloat(payload, 92, DisplacementSize, bigEndian);

        var fields = SubrecordSchemaReader.ReadFields(signature, payload, "WATR", bigEndian);

        // Near miss: xEdit's labels read 0.05 as the rain size and 0.01 as the displacement size.
        Assert.Equal(RainSize, fields["RainStartingSize"]);
        Assert.Equal(DisplacementSize, fields["DisplacementStartingSize"]);
    }

    [Fact]
    public void TheWaterSurfaceAgreesWithOblivionsLayout()
    {
        // FO3/FNV through the schema, sizes at +72 and +92.
        var dnam = new byte[196];
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(40, 4), 0x00_30_20_10u);
        WriteFloat(dnam, 72, RainSize, false);
        WriteFloat(dnam, 92, DisplacementSize, false);
        var classic = Assert.IsType<WaterAppearance>(WaterAppearance.FromVisualProperties(
            SubrecordSchemaReader.ReadFields("DNAM", dnam, "WATR", false), null)).Surface;
        Assert.Equal(RainSize, classic.RainStartingSize);
        Assert.Equal(DisplacementSize, classic.DisplacementStartingSize);

        // Oblivion's 102-byte DATA reader (its own offsets, +76 and +96) is unchanged and now agrees.
        var data = new byte[102];
        WriteFloat(data, 76, RainSize, false);
        WriteFloat(data, 96, DisplacementSize, false);
        var properties = MiscEnvironmentHandler.ReadOblivionWaterData(data, false);
        properties["ShallowColor"] = 0x00_30_20_10u;
        var oblivion = Assert.IsType<WaterAppearance>(
            WaterAppearance.FromVisualProperties(properties, null)).Surface;
        Assert.Equal(classic.RainStartingSize, oblivion.RainStartingSize);
        Assert.Equal(classic.DisplacementStartingSize, oblivion.DisplacementStartingSize);
    }

    [Fact]
    public void TheConverterAndTheRoundTripStayByteForByte()
    {
        // Every field keeps its offset and type: a distinct value per field, written both ways (the two unused
        // dwords at +28 and +52 stay zero, which is what the converter and the serializer leave there).
        var schema = SubrecordSchemaRegistry.GetSchema("DNAM", "WATR", 196);
        Assert.NotNull(schema);
        var little = new byte[196];
        var big = new byte[196];
        var offset = 0;
        foreach (var field in schema.Fields)
        {
            if (field.Type == SubrecordFieldType.Float)
            {
                WriteFloat(little, offset, 1.25f + offset, false);
                WriteFloat(big, offset, 1.25f + offset, true);
            }
            else if (field.Type == SubrecordFieldType.UInt32)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(little.AsSpan(offset, 4), 0x00_10_20_30u + (uint)offset);
                BinaryPrimitives.WriteUInt32BigEndian(big.AsSpan(offset, 4), 0x00_10_20_30u + (uint)offset);
            }

            offset += field.EffectiveSize;
        }

        // The Xbox 360 -> PC converter turns the big-endian image into the little-endian one.
        Assert.Equal(little, SubrecordSchemaProcessor.ConvertWithSchema("DNAM", big, "WATR"));

        // Schema read, then SchemaDictionarySerializer: the same bytes from either byte order.
        Assert.Equal(little, SchemaDictionarySerializer.Serialize(
            schema, SubrecordSchemaReader.ReadFields("DNAM", little, "WATR", false)));
        Assert.Equal(little, SchemaDictionarySerializer.Serialize(
            schema, SubrecordSchemaReader.ReadFields("DNAM", big, "WATR", true)));
    }

    private static void WriteFloat(byte[] destination, int offset, float value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(destination.AsSpan(offset, sizeof(float)), value);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(destination.AsSpan(offset, sizeof(float)), value);
        }
    }
}
