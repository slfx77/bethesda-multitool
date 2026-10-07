using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Pins whole-dungeon layout: FALL.EXE's grid offset, +2,048 per index on X and Z with nothing
///     negated in the native frame (rdb_parse_objects 0x366BF..0x3670B, RE-26). A wrong sign there
///     still produces a dungeon that looks entirely plausible block by block.
/// </summary>
public sealed class DaggerfallDungeonSceneAssemblerTests
{
    private static DaggerfallDungeonBlock Block(int x, int z)
    {
        return new DaggerfallDungeonBlock((sbyte)x, (sbyte)z, 0, 0, false);
    }

    [Fact]
    public void GridOffset_AddsBothIndicesUnnegatedInTheNativeFrame()
    {
        // ⚠⚠ THE rule. FALL.EXE adds (gx << 11) to X and (gz << 11) to Z. The blocks are native now (no per-block
        // mirror), so the offset is too; the exporter's half turn then writes Z negated, once, for the whole
        // dungeon. The former mirrored frame needed (2048 X, 0, -2048 Z); keeping that against native blocks
        // would reflect the grid and lay the dungeon out backwards.
        var offset = DaggerfallDungeonSceneAssembler.GridOffset(Block(3, 2));

        Assert.Equal(3 * 2048f, offset.Translation.X, 3);
        Assert.Equal(0f, offset.Translation.Y, 3);
        Assert.Equal(2 * 2048f, offset.Translation.Z, 3);
    }

    [Theory]
    [InlineData(0, 0, 0f, 0f)]
    [InlineData(1, 0, 2048f, 0f)]
    [InlineData(0, 1, 0f, 2048f)]
    [InlineData(-2, -3, -4096f, -6144f)]
    public void GridOffset_PlacesBlocksOnTheSignedGrid(int x, int z, float expectedX, float expectedZ)
    {
        // ⚠ X and Z are SIGNED — a dungeon grows in all four directions from its start block, so a
        // byte read would fold the negative half onto the positive one.
        var offset = DaggerfallDungeonSceneAssembler.GridOffset(Block(x, z));

        Assert.Equal(expectedX, offset.Translation.X, 3);
        Assert.Equal(expectedZ, offset.Translation.Z, 3);
    }

    [Fact]
    public void GridOffset_ComposesWithTheBlockTransformAsFallExeDoes()
    {
        // An object stored at (100, -50, 500) with Y = 512 in the block at grid (-1, 2). FALL.EXE, by hand:
        // X = 100 + (-1 << 11) = -1948, Y = -50, Z = 500 + (2 << 11) = 4596, and the mesh turns by Ry(-90 degrees),
        // so a point one unit along +X lands at (-1948, -50, 4597). The former reading (per-block mirror, negated
        // grid Z, Ry(+90 degrees)) put the object at Z = 2048 - 500 - 4096 = -2548.
        var model = new DaggerfallRdbModelResource
        {
            XRotation = 0, YRotation = 512, ZRotation = 0, ModelIndex = 0,
            TriggerFlagStartingLock = 0, SoundIndex = 0, ActionOffset = 0, Action = null
        };
        var placed = new DaggerfallRdbObject
        {
            Position = 0, Next = -1, Previous = -1, Index = 0, XPos = 100, YPos = -50, ZPos = 500,
            Type = DaggerfallRdbResourceType.Model, ResourceOffset = 0, Model = model, Flat = null, Light = null
        };

        var world = DaggerfallRdbSceneAssembler.TransformFor(placed, model) *
                    DaggerfallDungeonSceneAssembler.GridOffset(Block(-1, 2));
        var point = Vector3.Transform(Vector3.UnitX, world);

        Assert.Equal(-1948f, world.Translation.X, 3);
        Assert.Equal(-50f, world.Translation.Y, 3);
        Assert.Equal(4596f, world.Translation.Z, 3);
        Assert.Equal(-1948f, point.X, 3);
        Assert.Equal(4597f, point.Z, 3);
    }

    [Fact]
    public void Assemble_ReportsBlocksItCannotResolveWithoutFailing()
    {
        var result = DaggerfallDungeonSceneAssembler.Assemble(
            "PRIVATEER",
            [Block(0, 0), Block(1, 0)],
            _ => null,
            _ => null);

        Assert.Empty(result.Instances);
        Assert.Equal(0, result.BlocksPlaced);
        // Both references name the SAME block (index 0, number 0), so the missing list de-duplicates.
        Assert.Equal<string[]>(["N0000000.RDB"], [.. result.MissingBlockNames]);
    }

    [Fact]
    public void Assemble_NamesEachBlockThroughTheMeasuredLetterTable()
    {
        var asked = new List<string>();
        DaggerfallDungeonSceneAssembler.Assemble(
            "D",
            [new DaggerfallDungeonBlock(0, 0, 2, 0, true), new DaggerfallDungeonBlock(1, 0, 999, 3, false)],
            name =>
            {
                asked.Add(name);
                return null;
            },
            _ => null);

        Assert.Equal<string[]>(["N0000002.RDB", "S0000999.RDB"], [.. asked]);
    }

    [Fact]
    public void BlockGridUnits_MatchesTheDungeonBlockSide()
    {
        // ⚠ 2,048 — HALF the 4,096-unit RMB city block. Using the city side spreads a dungeon to
        // twice its footprint with every block still internally correct.
        Assert.Equal(2048, DaggerfallDungeonSceneAssembler.BlockGridUnits);
        Assert.Equal(DaggerfallRdbBlock.UnitsPerBlock, DaggerfallDungeonSceneAssembler.BlockGridUnits);
        Assert.NotEqual(DaggerfallBlockSceneAssembler.BlockSideUnits, DaggerfallDungeonSceneAssembler.BlockGridUnits);
    }
}