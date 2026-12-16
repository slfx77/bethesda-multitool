using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     Blocks in which an Xbox 360 model holds some values in the PC's byte order, or a pair of small numbers as one
///     value. Each block is laid out by hand once for both platforms: the plain writers follow the file's order, the
///     raw ones always write the PC's. The converted block must equal the PC one byte for byte.
/// </summary>
public sealed class NifConsoleFieldLayoutTests
{
    private const uint Skyrim = 83;
    private const uint NewVegas = 34;

    /// <summary>The broad phase's property is raw; the collision filter before it is one big-endian value.</summary>
    [Theory]
    [InlineData(Skyrim)]
    [InlineData(NewVegas)]
    public void APhantom_KeepsItsPropertyAndTransform(uint stream)
    {
        AssertConverts(stream, "bhkSimpleShapePhantom", static writer =>
        {
            WorldObject(writer);
            writer.RawU32Le(0x11223344).RawU32Le(0x55667788);
            RawF32s(writer, 1, 0, 0, 0, 0, 0.5f, -0.75f, 0, 0, 0.75f, 0.5f, 0, 12.5f, -3, 2, 1);
        });
    }

    /// <summary>
    ///     A shape's properties have the type of a body's, yet the console holds them big-endian. ⚠ Near miss: a rule
    ///     by type keeps them, and the shape's capacity words come out as 0x00000080.
    /// </summary>
    [Fact]
    public void AConvexShape_SwapsItsProperties()
    {
        AssertConverts(Skyrim, "bhkConvexVerticesShape", static writer =>
        {
            writer.U32(0x9BE4A0C2).F32(0.05f).U32(0).U32(0).U32(0x80000000).U32(0).U32(0).U32(0x80000000);
            writer.U32(1).F32s(1, 2, 3, 0).U32(1).F32s(0, 0, 1, -0.5f);
        });
    }

    /// <summary>The first radius and scale are raw, the copies after them big-endian.</summary>
    [Fact]
    public void ACompressedMesh_KeepsItsFirstRadiusAndScale()
    {
        AssertConverts(Skyrim, "bhkCompressedMeshShape", static writer =>
        {
            writer.Ref(0).RawU32Le(0x0541C170);
            RawF32s(writer, 0.005f, 3.5e-29f, 1, 1.5f, 2, 0);
            writer.F32(0.005f).F32s(1, 1.5f, 2, 0).Ref(-1);
        });
    }

    /// <summary>The packed shape under most walls and floors of New Vegas: the same, its copies big-endian.</summary>
    [Fact]
    public void APackedShape_KeepsItsFirstRadiusAndScale()
    {
        AssertConverts(NewVegas, "bhkPackedNiTriStripsShape", static writer =>
        {
            writer.U32(0).RawU32Le(0x051A2BA0);
            RawF32s(writer, 0.1f);
            writer.RawU32Le(0);
            RawF32s(writer, 1.19f, 1.19f, 1.19f, 0);
            writer.F32(0.1f).F32s(1.19f, 1.19f, 1.19f, 0).Ref(-1);
        });
    }

    /// <summary>
    ///     A chunk counts the numbers of its vertices, three to a vertex. ⚠ Near miss: taking the count for vertices
    ///     swaps the rest of the block as 16-bit numbers, which leaves the one-chunk files of small doors looking right
    ///     but for their counts.
    /// </summary>
    [Fact]
    public void CollisionChunks_EndWhereTheirVerticesDo()
    {
        AssertConverts(Skyrim, "bhkCompressedMeshShapeData", static writer =>
        {
            writer.U32(17).U32(18).U32(0x3FFFF).U32(0x1FFFF).F32(0.001f).F32s(-1, -2, -3, 0, 1, 2, 3, 0);
            writer.U8(0).U8(1).U32(0).U32(0).U32(0).U32(1).U32(0x9BE4A0C2).U32(0x00000A01).U32(0);
            writer.U32(1).F32s(0, 0, 0, 0, 0, 0, 0, 1).U32(1).F32s(4, 5, 6, 0);
            writer.U32(1).U16(0).U16(1).U16(2).U32(3).U16(0x1234).U32(2);
            for (ushort chunk = 0; chunk < 2; chunk++)
            {
                writer.F32s(chunk, 0.25f, -8, 0).U32(chunk).U16(0xFFFF).U16(0);
                writer.U32(9).U16(1).U16(2).U16(3).U16(4).U16(5).U16(6).U16(7).U16(8).U16(0x0900);
                writer.U32(4).U16(0).U16(1).U16(2).U16(0x0102).U32(1).U16(4).U32(2).U16(0x3ED6).U16(0x0E86);
            }

            writer.U32(0);
        });
    }

    /// <summary>The growth of a shape made of strips is raw; its scale after it is not.</summary>
    [Fact]
    public void AStripShape_KeepsItsGrowth()
    {
        AssertConverts(Skyrim, "bhkNiTriStripsShape", static writer =>
        {
            writer.U32(0x9BE4A0C2).F32(0.1f);
            for (var unused = 0u; unused < 5; unused++)
            {
                writer.RawU32Le(unused);
            }

            writer.RawU32Le(1).F32s(1, 1, 1, 0).U32(0).U32(0);
        });
    }

    /// <summary>A position's animation type and entry points are one 32-bit value, the entry points first.</summary>
    [Fact]
    public void AFurnitureMarker_KeepsItsAnimationTypeAndEntryPoints()
    {
        const uint sit = 1;
        const uint frontAndRight = 0x5;
        AssertConverts(Skyrim, "BSFurnitureMarkerNode", static writer => writer.StringIndex(-1).U32(2)
            .F32s(0, -10, 33.5f, 1.5f).U32((frontAndRight << 16) | sit)
            .F32s(40, -10, 33.5f, 0).U32((0x2 << 16) | 2));
    }

    /// <summary>The aspect flags of a particle system are raw.</summary>
    [Fact]
    public void AParticleSystem_KeepsItsAspectFlags()
    {
        AssertConverts(Skyrim, "NiPSysData", static writer =>
        {
            writer.I32(0).U16(9).U8(0).U8(0).Bool(true).U16(0).U32(0).Bool(false).F32s(0, 0, 0, 0).Bool(false);
            writer.U16(0).Ref(-1).Bool(true).U16(0).Bool(true).Bool(false).Bool(true).Bool(false).Bool(true);
            writer.U32(1).F32s(0, 0.25f, 0.5f, 0.75f).F32(0.9f).U16Le(1).F32s(1, 2, 3).Bool(true);
        });
        Assert.True(NifDecodeQuirks.IsLittleEndianInBigEndianFiles("AspectFlags"));
    }

    private static void WorldObject(NifTestBlockWriter writer)
    {
        writer.Ref(-1).U32(0x00010203).RawU32Le(0xAABBCCDD).U8(2).U8(0x3A).U8(0x5C).U8(0x50);
        writer.RawU32Le(0).RawU32Le(0).RawU32Le(0x80000000);
    }

    private static void RawF32s(NifTestBlockWriter writer, params float[] values)
    {
        foreach (var value in values)
        {
            writer.RawU32Le(BitConverter.SingleToUInt32Bits(value));
        }
    }

    private static void AssertConverts(uint stream, string type, Action<NifTestBlockWriter> write)
    {
        var xbox = Model(true);
        Assert.NotEqual(Block(Model(false)), Block(xbox));
        var result = NifConverter.Convert(xbox);

        Assert.True(result.Success, result.ErrorMessage);
        var converted = Assert.IsType<byte[]>(result.OutputData);
        Assert.False(Assert.IsType<NifInfo>(NifParser.Parse(converted)).IsBigEndian);
        Assert.Equal(Block(Model(false)), Block(converted));

        byte[] Model(bool bigEndian)
        {
            var file = new NifTestFileBuilder(bigEndian, stream, stream == Skyrim ? 12u : 11u);
            file.AddBlock("NiNode", node =>
            {
                if (stream == NewVegas)
                {
                    NifTestBlockLayouts.Node(node, stream, -1, []);
                    return;
                }

                NifTestBlockLayouts.ObjectNet(node, -1);
                node.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1).U32(0).U32(0);
            });
            file.AddBlock(type, write);
            return file.Build();
        }
    }

    private static byte[] Block(byte[] model)
    {
        var block = Assert.IsType<NifInfo>(NifParser.Parse(model)).Blocks[1];
        return model.AsSpan(block.DataOffset, block.Size).ToArray();
    }
}
