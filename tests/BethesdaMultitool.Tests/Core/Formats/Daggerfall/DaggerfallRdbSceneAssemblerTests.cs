using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Pins Daggerfall dungeon-block assembly: the 2,048-per-turn angle scale, FALL.EXE's
///     <c>Rz(Z) Rx(X) Ry(-Y)</c> composition in the native frame, and the model-slot lookup. Retail
///     figures come from an independent Python walk of all 187 RDB blocks (2026-09-06).
///     <para>
///         ⚑ The rotation expectations are FALL.EXE's own output: the render path (0xC7F14, then
///         <c>build_rotation_3x3</c> at 0x137000) emulated with unicorn on the shipped 1.07 bytes for retail
///         placements (RE-26; <c>TestOutput/fall-exe-chirality-re-20261006/receipts/corpus_rotation_check.json</c>,
///         <c>xzSamples</c>, rounded there to four decimals). None comes from the assembler or from
///         <c>System.Numerics</c>.
///     </para>
/// </summary>
public sealed class DaggerfallRdbSceneAssemblerTests
{
    private static XnGineTriangleMesh Mesh()
    {
        return new XnGineTriangleMesh(1, 1f, Vector3.One, [
            new XnGineSubMesh(0, 0,
                [new XnGineVertex(Vector3.Zero, Vector3.UnitY, Vector2.Zero)], [0, 0, 0])
        ]);
    }

    private static DaggerfallRdbModelResource Model(ushort index, int yRotation = 0, int xRotation = 0,
        int zRotation = 0)
    {
        return new DaggerfallRdbModelResource
        {
            XRotation = xRotation, YRotation = yRotation, ZRotation = zRotation, ModelIndex = index,
            TriggerFlagStartingLock = 0, SoundIndex = 0, ActionOffset = 0, Action = null
        };
    }

    private static DaggerfallRdbObject Placed(DaggerfallRdbModelResource? model, int x = 0, int y = 0, int z = 0)
    {
        return new DaggerfallRdbObject
        {
            Position = 0, Next = -1, Previous = -1, Index = 0, XPos = x, YPos = y, ZPos = z,
            Type = model is null ? DaggerfallRdbResourceType.Flat : DaggerfallRdbResourceType.Model,
            ResourceOffset = 0, Model = model, Flat = null, Light = null
        };
    }

    private static List<DaggerfallRdbModelReference> References(params string[] ids)
    {
        var list = new List<DaggerfallRdbModelReference>();
        foreach (var id in ids)
        {
            list.Add(new DaggerfallRdbModelReference(
                id, uint.TryParse(id, out var number) ? number : null, "GHF"));
        }

        return list;
    }

    [Fact]
    public void Assemble_PlacesEveryModelledObjectAndSkipsLightsAndFlats()
    {
        // 39,467 retail objects but only 22,961 are modelled — a lights-and-flats block must not
        // count toward Placed, or the resolve rate reads far worse than it is.
        var result = DaggerfallRdbSceneAssembler.Assemble(
            "N0000002.RDB",
            References("00100", "00200"),
            [Placed(Model(0)), Placed(null), Placed(Model(1))],
            _ => Mesh());

        Assert.Equal(2, result.Placed);
        Assert.Equal(2, result.Resolved);
        Assert.Empty(result.MissingIds);
    }

    [Fact]
    public void Assemble_ReportsUnresolvedIdsOnceWithoutFailing()
    {
        var result = DaggerfallRdbSceneAssembler.Assemble(
            "N0000002.RDB",
            References("00100", "00999"),
            [Placed(Model(0)), Placed(Model(1)), Placed(Model(1))],
            id => id == 100 ? Mesh() : null);

        Assert.Equal(3, result.Placed);
        Assert.Equal(1, result.Resolved);
        Assert.Equal<uint[]>([999], [.. result.MissingIds]);
    }

    [Fact]
    public void ModelIdOf_ReadsTheSlotDirectlyRatherThanScalingTheIndex()
    {
        // ⚠ ModelIndex is a SLOT NUMBER into the 750-entry reference table, not a byte offset.
        // Dividing or multiplying it lands on a neighbouring model and still resolves, which is
        // exactly the kind of wrong that renders convincingly.
        var references = References("00100", "00200", "00300");

        Assert.Equal(100u, DaggerfallRdbSceneAssembler.ModelIdOf(references, Model(0)));
        Assert.Equal(200u, DaggerfallRdbSceneAssembler.ModelIdOf(references, Model(1)));
        Assert.Equal(300u, DaggerfallRdbSceneAssembler.ModelIdOf(references, Model(2)));
    }

    [Fact]
    public void ModelIdOf_ReturnsNullForASlotHoldingLeftoverBytes()
    {
        // A block fills only the first few of its 750 slots; the tail is authoring leftovers whose
        // five characters need not parse. That is a skipped placement, never an exception.
        var references = References("00100", "junk");

        Assert.Null(DaggerfallRdbSceneAssembler.ModelIdOf(references, Model(1)));
        Assert.Null(DaggerfallRdbSceneAssembler.ModelIdOf(references, Model(700)));
    }

    [Theory]
    [InlineData(0, 100f, 0f)]
    [InlineData(512, 0f, 100f)]
    [InlineData(1024, -100f, 0f)]
    [InlineData(1536, 0f, -100f)]
    public void TransformFor_TurnsTheFourCardinalsIntoRightAngles(int rotation, float expectedX, float expectedZ)
    {
        // 2,048 units per turn: 96.0% of the 22,961 retail RDB Y rotations are multiples of the
        // 512-unit right angle. Written as literals, never derived from the constant under test —
        // under the 63.28-per-turn reading 512 becomes 32.7 degrees and every case here fails.
        // FALL.EXE turns +X onto native +Z at Y = 512 (Ry(-90 degrees)). ⚠ An X probe cannot see the
        // chirality: the former mirrored Ry(+90 degrees) also sent it to +Z. The FALL.EXE matrices below can.
        // ⚠ Asserted on the ORIENTATION, not the translation: unlike an RMB sub-block, an RDB
        // object's rotation lives on its model resource and does not orbit its position, so the
        // translation is identical for all four and could not discriminate anything.
        var facing = Vector3.TransformNormal(
            new Vector3(100, 0, 0),
            DaggerfallRdbSceneAssembler.TransformFor(Placed(Model(0)), Model(0, rotation)));

        Assert.Equal(expectedX, facing.X, 3);
        Assert.Equal(expectedZ, facing.Z, 3);
    }

    [Fact]
    public void TransformFor_KeepsNegativeYBecauseDungeonsDescend()
    {
        // ⚠ Retail Y spans −4,608..3,009. Clamping or mirroring Y would hide the half of every
        // dungeon that lies below its entrance.
        Assert.Equal(-4608f, DaggerfallRdbSceneAssembler.TransformFor(
            Placed(Model(0), y: -4608), Model(0)).Translation.Y, 3);
    }

    [Theory]
    [InlineData(-3072, -512, 0, 0f, 0f, 1f, 0f, -1f, 0f, 1f, 0f, 0f)]
    [InlineData(-1536, -1024, 512, 0f, -1f, 0f, 0f, 0f, 1f, -1f, 0f, 0f)]
    [InlineData(-1776, 0, -16, 0.9988f, -0.0491f, 0f, 0.033f, 0.6708f, 0.741f, -0.0364f, -0.7401f, 0.6716f)]
    [InlineData(-1664, -512, 0, 0f, 0.9239f, -0.3827f, 0f, 0.3827f, 0.9239f, 1f, 0f, 0f)]
    public void TransformFor_MatchesFallExeOnRetailAngles(int x, int y, int z,
        float xx, float xy, float xz, float yx, float yy, float yz, float zx, float zy, float zz)
    {
        // Stored (X, Y, Z) words of retail placements and the images of native +X, +Y and +Z under the engine's
        // matrix (the columns of corpus_rotation_check.json's "engine"). Readings these reject, each by at least
        // one row: the former Ry(+Y) with the per-block mirror (determinant -1 everywhere), Ry(+Y) alone (row 1),
        // X negated (rows 3 and 4), Z negated (row 3), the reversed order and the transpose (row 3).
        var transform = DaggerfallRdbSceneAssembler.TransformFor(Placed(Model(0)), Model(0, y, x, z));

        AssertVector(new Vector3(xx, xy, xz), Vector3.TransformNormal(Vector3.UnitX, transform));
        AssertVector(new Vector3(yx, yy, yz), Vector3.TransformNormal(Vector3.UnitY, transform));
        AssertVector(new Vector3(zx, zy, zz), Vector3.TransformNormal(Vector3.UnitZ, transform));
        Assert.Equal(1f, transform.GetDeterminant(), 3);
    }

    [Fact]
    public void TransformFor_PlacesTheObjectAtItsStoredPositionUnreflected()
    {
        // FALL.EXE places an RDB object with nothing negated (rdb_parse_objects 0x366B1..0x3670D), and the
        // exporter's half turn is the only frame map. The former per-block mirror wrote z as 2048 - z (2048 and
        // 1048 here).
        Assert.Equal(0f, DaggerfallRdbSceneAssembler.TransformFor(
            Placed(Model(0), z: 0), Model(0)).Translation.Z, 3);
        Assert.Equal(1000f, DaggerfallRdbSceneAssembler.TransformFor(
            Placed(Model(0), z: 1000), Model(0)).Translation.Z, 3);
    }

    [Fact]
    public void TransformFor_AppliesTheRotationsBeforeTheTranslation()
    {
        // Row-vector composition: a rotation placed AFTER the translation would orbit the object
        // about the block origin instead of spinning it where it stands. A quarter-turned object at
        // x=100 must stay at x=100 — orbiting would send it to x=0.
        var spun = DaggerfallRdbSceneAssembler.TransformFor(
            Placed(Model(0), 100, z: 0), Model(0, 512));

        Assert.Equal(100f, spun.Translation.X, 3);
        Assert.Equal(0f, spun.Translation.Z, 3);
    }

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        // The engine values are rounded to four decimals in the receipt.
        Assert.Equal(expected.X, actual.X, 1e-3f);
        Assert.Equal(expected.Y, actual.Y, 1e-3f);
        Assert.Equal(expected.Z, actual.Z, 1e-3f);
    }

    [Fact]
    public void AngleUnitsPerTurn_MatchesTheRmbAndBattlespireAssemblers()
    {
        // One engine, one angle unit. A divergence here is a decode bug, not a per-format quirk.
        Assert.Equal(2048f, DaggerfallRdbSceneAssembler.AngleUnitsPerTurn);
        Assert.Equal(
            DaggerfallBlockSceneAssembler.AngleUnitsPerTurn, DaggerfallRdbSceneAssembler.AngleUnitsPerTurn);
    }
}