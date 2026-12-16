using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

/// <summary>
///     Pins the two Bethesda 20.2 NiParticleSystem inheritance layouts independently of the production
///     parser. Synthetic records cover both byte orders; installed retail fixtures prove the same cursors
///     against Skyrim LE (BS 83) and Fallout 4 (BS 130).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifModernParticleSystemParserTests
{
    /// <summary>The Skyrim LE Steam build's meshes archive, relative to <c>Sample/</c>; it ships the fixture below.</summary>
    private const string SkyrimMeshesArchive =
        @"Builds\The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)\Data\Skyrim - Meshes.bsa";

    private const string SkyrimFixture = @"meshes\effects\fxdustbursttiny.nif";

    /// <summary>Fallout 4 is not in the build corpus (excluded), so its archive resolves from the Steam install.</summary>
    private const string Fallout4MeshesArchive = @"Data\Fallout4 - Meshes.ba2";

    private const string Fallout4Fixture = @"meshes\effects\mpssmokedustdrift.nif";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Parse_SkyrimNiGeometryLayout_RetainsOrderedChainInBothByteOrders(bool bigEndian)
    {
        var (data, nif) = BuildFixture(83, bigEndian, 30);

        var definition = Assert.IsType<ParticleSystemDefinition>(
            NifParticleSystemParser.Parse(data, nif, 0));

        Assert.Equal(ParticleSystemSourceLayout.SkyrimNiGeometry, definition.SourceLayout);
        Assert.Equal(30, definition.Capacity);
        Assert.True(definition.WorldSpace);
        Assert.Equal(1.5f, definition.AspectRatio, 4);
        Assert.Equal([2, 3], definition.Modifiers.Select(modifier => modifier.BlockIndex));
        AssertCylinderEmitter(definition);
        Assert.Contains("BSPSysScaleModifier", definition.UnsupportedSimulatorSteps[0]);
        Assert.Contains("partial", definition.SupportTelemetry);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Parse_Fallout4BsGeometryLayout_RetainsOrderedChainInBothByteOrders(bool bigEndian)
    {
        var (data, nif) = BuildFixture(130, bigEndian, 90);

        var definition = Assert.IsType<ParticleSystemDefinition>(
            NifParticleSystemParser.Parse(data, nif, 0));

        Assert.Equal(ParticleSystemSourceLayout.BsGeometry, definition.SourceLayout);
        Assert.Equal(90, definition.Capacity);
        Assert.True(definition.WorldSpace);
        Assert.Equal([2, 3], definition.Modifiers.Select(modifier => modifier.BlockIndex));
        AssertCylinderEmitter(definition);
        Assert.Equal("BSPSysScaleModifier", definition.Modifiers[1].SourceTypeName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_size_curve_is_read_in_both_byte_orders(bool bigEndian)
    {
        var (data, nif) = BuildFixture(83, bigEndian, 30, [0.8f, 1.5f]);

        var definition = Assert.IsType<ParticleSystemDefinition>(NifParticleSystemParser.Parse(data, nif, 0));

        Assert.Equal([0.8f, 1.5f], Assert.IsType<ScaleModifierDefinition>(definition.Modifiers[1]).Curve);
        Assert.Empty(definition.UnsupportedSimulatorSteps);
    }

    [Fact]
    public void Parse_InstalledSkyrimFixture_NormalizesBothRetailSystems()
    {
        BucketBTestGuard.SkipUnlessEnabled();

        var archive = RealAssetPaths.SampleFile(SkyrimMeshesArchive)
                      ?? RealAssetPaths.SteamGameFile("Skyrim", @"Data\Skyrim - Meshes.bsa");
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(SkyrimMeshesArchive));

        var (data, nif) = Load(archive, SkyrimFixture);
        var systems = ParseSystems(data, nif);

        Assert.Equal(2, systems.Length);
        Assert.Equal([30, 6], systems.Select(system => system.Capacity));
        Assert.All(systems, system =>
        {
            Assert.Equal(ParticleSystemSourceLayout.SkyrimNiGeometry, system.SourceLayout);
            Assert.IsType<ParticleEmitterDefinition>(system.Emitter);
            Assert.False(string.IsNullOrWhiteSpace(system.DiffuseTexturePath));
            Assert.Contains(system.Modifiers, modifier => modifier.SourceTypeName == "BSPSysScaleModifier");
            Assert.Contains(system.UnsupportedSimulatorSteps, step => step.Contains("BSPSysLODModifier"));
        });
        Assert.Equal(14, systems[0].Modifiers.Count);
        Assert.Equal(12, systems[1].Modifiers.Count);
    }

    [Fact]
    public void Parse_InstalledFallout4Fixture_NormalizesRetailSystem()
    {
        BucketBTestGuard.SkipUnlessEnabled();

        var archive = RealAssetPaths.SteamGameFile("Fallout 4", Fallout4MeshesArchive);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Fallout 4's " + Fallout4MeshesArchive));

        var (data, nif) = Load(archive, Fallout4Fixture);
        var definition = Assert.Single(ParseSystems(data, nif));

        Assert.Equal(ParticleSystemSourceLayout.BsGeometry, definition.SourceLayout);
        Assert.Equal(90, definition.Capacity);
        Assert.Equal(14, definition.Modifiers.Count);
        Assert.False(string.IsNullOrWhiteSpace(definition.DiffuseTexturePath));
        Assert.Equal(ParticleEmitterShape.Cylinder,
            Assert.IsType<ParticleEmitterDefinition>(definition.Emitter).Shape);
        Assert.Contains(definition.Modifiers, modifier => modifier is ScaleModifierDefinition { Curve.Length: > 1 });
        Assert.Contains(definition.UnsupportedSimulatorSteps, step => step.Contains("BSWindModifier"));
    }

    [Fact]
    public void IsParticleSystem_AcceptsOnlySchemaBackedBethesdaAlias()
    {
        Assert.True(NifParticleSystemParser.IsParticleSystem("BSStripParticleSystem"));
        Assert.False(NifParticleSystemParser.IsParticleSystem("BSParticleSystem"));
        Assert.False(NifParticleSystemParser.IsParticleSystem("NiPSParticleSystem"));
    }

    private static void AssertCylinderEmitter(ParticleSystemDefinition definition)
    {
        var emitter = Assert.IsType<ParticleEmitterDefinition>(definition.Emitter);
        Assert.Equal(ParticleEmitterShape.Cylinder, emitter.Shape);
        Assert.Equal(3f, emitter.Speed, 4);
        Assert.Equal(2f, emitter.LifeSpan, 4);
        Assert.Equal(4f, emitter.Radius, 4);
        Assert.Equal(8f, emitter.Height, 4);
    }

    private static ParticleSystemDefinition[] ParseSystems(byte[] data, NifInfo nif)
    {
        return nif.Blocks.Select((block, index) => (block, index))
            .Where(item => NifParticleSystemParser.IsParticleSystem(item.block.TypeName))
            .Select(item => NifParticleSystemParser.Parse(data, nif, item.index))
            .OfType<ParticleSystemDefinition>()
            .ToArray();
    }

    /// <summary>Reads one entry out of a retail archive (BSA or BA2) through the production archive reader.</summary>
    private static (byte[] Data, NifInfo Nif) Load(string archivePath, string entry)
    {
        using var archive = GameFileSystem.OpenArchive(archivePath);
        var data = archive.TryReadAllBytes(entry);
        Assert.True(data is not null, $"{entry} is not in {archivePath}.");
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }

    private static (byte[] Data, NifInfo Nif) BuildFixture(
        uint bsVersion, bool bigEndian, ushort capacity, float[]? sizes = null)
    {
        var blocks = new (string Type, byte[] Payload)[]
        {
            ("NiParticleSystem", BuildSystem(bsVersion, bigEndian)),
            ("NiPSysData", BuildData(capacity, bigEndian)),
            ("NiPSysCylinderEmitter", BuildCylinderEmitter(bigEndian)),
            ("BSPSysScaleModifier", BuildScaleModifier(bigEndian, sizes ?? [])),
            ("BSEffectShaderProperty", []),
            ("NiAlphaProperty", [])
        };

        var nif = new NifInfo
        {
            BinaryVersion = 0x14020007,
            UserVersion = 12,
            BsVersion = bsVersion,
            IsBigEndian = bigEndian,
            BlockCount = blocks.Length
        };
        using var stream = new MemoryStream();
        for (var index = 0; index < blocks.Length; index++)
        {
            var offset = checked((int)stream.Length);
            stream.Write(blocks[index].Payload);
            nif.Blocks.Add(new BlockInfo
            {
                Index = index,
                TypeName = blocks[index].Type,
                DataOffset = offset,
                Size = blocks[index].Payload.Length
            });
        }

        return (stream.ToArray(), nif);
    }

    private static byte[] BuildSystem(uint bsVersion, bool be)
    {
        using var stream = new MemoryStream();
        WriteI32(stream, 0, be); // Name
        WriteU32(stream, 0, be); // Extra data count
        WriteI32(stream, -1, be); // Controller
        WriteU32(stream, bsVersion < 100 ? 0x0008000Eu : 0x0000000Eu, be);
        WriteZeros(stream, 12 + 36);
        WriteF32(stream, 1f, be); // Scale
        WriteI32(stream, -1, be); // Collision

        if (bsVersion < 100)
        {
            WriteI32(stream, 1, be); // Data
            WriteI32(stream, -1, be); // Skin
            WriteMaterialData(stream, be);
            WriteI32(stream, 4, be); // Shader
            WriteI32(stream, 5, be); // Alpha
        }
        else
        {
            WriteZeros(stream, 16); // Bounding sphere
            WriteI32(stream, -1, be); // Skin
            WriteI32(stream, 4, be); // Shader
            WriteI32(stream, 5, be); // Alpha
            WriteU64(stream, 0x0840200002000031UL, be); // Vertex descriptor
        }

        WriteU16(stream, 10, be);
        WriteU16(stream, 20, be);
        WriteU16(stream, 30, be);
        WriteU16(stream, 40, be);
        if (bsVersion >= 100)
        {
            WriteI32(stream, 1, be); // Data moved behind the distance bands
        }

        stream.WriteByte(1); // World space
        WriteU32(stream, 2, be);
        WriteI32(stream, 2, be);
        WriteI32(stream, 3, be);
        return stream.ToArray();
    }

    private static byte[] BuildData(ushort capacity, bool be)
    {
        var data = new byte[55];
        WriteU16(data.AsSpan(4), capacity, be); // Group ID precedes BS Max Vertices
        data[8] = 1; // Has Vertices (runtime storage; no serialized array in Bethesda 20.2)
        WriteF32(data.AsSpan(51), 1.5f, be); // Aspect ratio after empty Subtexture Offsets
        return data;
    }

    private static byte[] BuildCylinderEmitter(bool be)
    {
        var data = new byte[81];
        WriteU32(data.AsSpan(4), 1000, be); // Modifier order
        WriteI32(data.AsSpan(8), 0, be); // Target system
        data[12] = 1; // Active
        WriteF32(data.AsSpan(13), 3f, be); // Speed
        WriteF32(data.AsSpan(13 + 24), 1f, be); // Initial color R
        WriteF32(data.AsSpan(13 + 28), 1f, be);
        WriteF32(data.AsSpan(13 + 32), 1f, be);
        WriteF32(data.AsSpan(13 + 36), 1f, be);
        WriteF32(data.AsSpan(13 + 40), 1f, be); // Initial radius
        WriteF32(data.AsSpan(13 + 48), 2f, be); // Lifespan
        WriteI32(data.AsSpan(13 + 56), -1, be); // Emitter object
        WriteF32(data.AsSpan(13 + 60), 4f, be); // Cylinder radius
        WriteF32(data.AsSpan(13 + 64), 8f, be); // Cylinder height
        return data;
    }

    private static byte[] BuildScaleModifier(bool be, float[] sizes)
    {
        var data = new byte[17 + sizes.Length * 4];
        WriteU32(data.AsSpan(4), 3000, be);
        WriteI32(data.AsSpan(8), 0, be);
        data[12] = 1;
        WriteU32(data.AsSpan(13), (uint)sizes.Length, be);
        for (var index = 0; index < sizes.Length; index++)
        {
            WriteF32(data.AsSpan(17 + index * 4), sizes[index], be);
        }

        return data;
    }

    private static void WriteMaterialData(Stream stream, bool be)
    {
        WriteU32(stream, 0, be);
        WriteI32(stream, -1, be);
        stream.WriteByte(0);
    }

    private static void WriteZeros(Stream stream, int count)
    {
        stream.Write(new byte[count]);
    }

    private static void WriteI32(Stream stream, int value, bool be)
    {
        Span<byte> bytes = stackalloc byte[4];
        WriteI32(bytes, value, be);
        stream.Write(bytes);
    }

    private static void WriteI32(Span<byte> bytes, int value, bool be)
    {
        if (be) BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        else BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
    }

    private static void WriteU16(Stream stream, ushort value, bool be)
    {
        Span<byte> bytes = stackalloc byte[2];
        WriteU16(bytes, value, be);
        stream.Write(bytes);
    }

    private static void WriteU16(Span<byte> bytes, ushort value, bool be)
    {
        if (be) BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        else BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
    }

    private static void WriteU32(Stream stream, uint value, bool be)
    {
        Span<byte> bytes = stackalloc byte[4];
        WriteU32(bytes, value, be);
        stream.Write(bytes);
    }

    private static void WriteU32(Span<byte> bytes, uint value, bool be)
    {
        if (be) BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        else BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
    }

    private static void WriteU64(Stream stream, ulong value, bool be)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (be) BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        else BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    private static void WriteF32(Stream stream, float value, bool be)
    {
        Span<byte> bytes = stackalloc byte[4];
        WriteF32(bytes, value, be);
        stream.Write(bytes);
    }

    private static void WriteF32(Span<byte> bytes, float value, bool be)
    {
        WriteI32(bytes, BitConverter.SingleToInt32Bits(value), be);
    }
}