using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Conversion;

/// <summary>
///     PROJ DATA of 68 bytes (every Fallout 3 projectile, some New Vegas PC records) is the 84-byte layout without
///     rotation and bounce: +56, +60 and +64 are Sound - Countdown, Sound - Disable and Default Weapon Source, three
///     FormIDs the Xbox 360 master stores little-endian (measured 2026-11-16 on the build masters). The fixture is
///     MineFragProjectile (0x000043FA) as the Fallout 3 Xbox 360 master stores its tail.
/// </summary>
public sealed class ProjectileShortDataSchemaTests
{
    private const uint Countdown = 0x00040D4F; // WPNMineTick
    private const uint Disable = 0x0007E91F; // WPNMineDisarm
    private const uint WeaponSource = 0x0000433C; // WeapMineFrag

    private static readonly int[] LittleEndianOffsets = [16, 20, 36, 40, 56, 60, 64];

    private static byte[] Data(bool bigEndian)
    {
        var data = new byte[68];
        if (bigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(52), 2.0f);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(52), 2.0f);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(56), Countdown);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(60), Disable);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(64), WeaponSource);
        return data;
    }

    [Fact]
    public void ShortLayout_IsTheLongLayoutWithoutRotationAndBounce()
    {
        var shortSchema = SubrecordSchemaRegistry.GetSchema("DATA", "PROJ", 68);
        var longSchema = SubrecordSchemaRegistry.GetSchema("DATA", "PROJ", 84);
        Assert.NotNull(shortSchema);
        Assert.NotNull(longSchema);

        Assert.Equal(68, shortSchema.Fields.Sum(field => field.EffectiveSize));
        Assert.Equal(longSchema.Fields.Take(shortSchema.Fields.Length), shortSchema.Fields);
        Assert.Equal(17, shortSchema.Fields.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShortData_ReadsTheThreeTailFormIds(bool bigEndian)
    {
        var view = SubrecordSchemaView.Read("DATA", "PROJ", Data(bigEndian), bigEndian);

        Assert.Equal(Countdown, view.UInt32("SoundCountdown"));
        Assert.Equal(Disable, view.UInt32("SoundDisable"));
        Assert.Equal(WeaponSource, view.UInt32("DefaultWeaponSource"));
        Assert.Equal(2.0f, view.Float("ImpactForce"));
        Assert.False(view.HasField("RotationX"));
    }

    [Fact]
    public void Converter_KeepsTheTailAndSwapsTheFloats()
    {
        var console = Data(true);

        var converted = SubrecordSchemaProcessor.ConvertWithSchema("DATA", console, "PROJ");

        Assert.NotNull(converted);
        Assert.Equal(Data(false), converted);
    }

    [Fact]
    public void Overlay_MarksSevenLittleEndianFormIds_ForFallout3AndNewVegasOnly()
    {
        var fallout3 = SubrecordSchemaRegistry.GetFixedLeLayout(BethesdaGame.Fallout3, "DATA", "PROJ", 68);

        Assert.NotNull(fallout3);
        Assert.Equal(LittleEndianOffsets, fallout3.Keys.Order());
        Assert.All(fallout3.Values, kind => Assert.Equal(LeFieldKind.LittleEndian, kind));
        Assert.Same(fallout3,
            SubrecordSchemaRegistry.GetFixedLeLayout(BethesdaGame.FalloutNewVegas, "DATA", "PROJ", 68));
        Assert.Null(SubrecordSchemaRegistry.GetFixedLeLayout(BethesdaGame.Skyrim, "DATA", "PROJ", 68));
        Assert.Null(SubrecordSchemaRegistry.GetFixedLeLayout(BethesdaGame.Oblivion, "DATA", "PROJ", 68));
    }

    [Fact]
    public void Fallout3RecordsView_DecodesTheTailAsLinks()
    {
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Fallout3);
        Assert.NotNull(schema);

        var fallout3 = Decode(schema["PROJ"], BethesdaGame.Fallout3);
        Assert.Equal(Countdown, FormIdAt(fallout3, "Sound - Countdown"));
        Assert.Equal(Disable, FormIdAt(fallout3, "Sound - Disable"));
        Assert.Equal(WeaponSource, FormIdAt(fallout3, "Default Weapon Source"));

        // The near miss: no overlay (a game outside the scope) reads the stored bytes big-endian.
        var none = Decode(schema["PROJ"], BethesdaGame.Oblivion);
        Assert.Equal(0x4F0D0400u, FormIdAt(none, "Sound - Countdown"));
    }

    private static DecodedNode Decode(RecordDef record, BethesdaGame game)
    {
        var tree = SchemaRecordDecoder.Decode(record, [new RawSubrecord("DATA", Data(true))], true, game: game);
        return Assert.Single(tree, node => node.Signature == "DATA" && !node.IsRaw);
    }

    private static uint? FormIdAt(DecodedNode data, string label)
    {
        return Assert.Single(data.Children, child => child.Label == label).FormId;
    }
}
