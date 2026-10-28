using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's terrain generator 0x153990 (<see cref="DaggerfallTerrainRandom" />): s = (s &amp; 0xFFFF) x 797 mod 4,099,
///     and its halving draw, against hand arithmetic, and the six static tables the terrain reads
///     (<see cref="DaggerfallTerrainTables" />) against the SHA-256 of their bytes in FALL.EXE 1.07 and the 1.0 CD (equal
///     in both builds; receipt <c>design/out/d05_table_digests.json</c> of the wilderness package).
/// </summary>
public sealed class DaggerfallTerrainRandomTests
{
    /// <summary>
    ///     Seed 1 draws 797, 3,963, 2,281, 2,100, 1,308, 1,330 (hand: 797 x 797 = 635,209 = 154 x 4,099 + 3,963, and so on).
    ///     ⚠ Near miss: the C runtime generator the RMB and dungeon code use (<see cref="DaggerfallRandom" />) draws 16,838
    ///     first.
    /// </summary>
    [Fact]
    public void Seed1_FirstDraws()
    {
        var random = new DaggerfallTerrainRandom(1);

        int[] draws = [random.Next(), random.Next(), random.Next(), random.Next(), random.Next(), random.Next()];

        Assert.Equal([797, 3963, 2281, 2100, 1308, 1330], draws);
        Assert.Equal(6, random.Calls);
        Assert.Equal(1330u, random.State);
        Assert.Equal(16838, new DaggerfallRandom(1).Next());
    }

    /// <summary>
    ///     The multiply keeps the state's low 16 bits: seed 0x10001 draws 797. ⚠ Near miss: a 32-bit state draws 65,537 x 797
    ///     mod 4,099 = 3,531.
    /// </summary>
    [Fact]
    public void StateKeepsSixteenBits()
    {
        var random = new DaggerfallTerrainRandom(0x10001);

        Assert.Equal(797, random.Next());
        Assert.Equal(797u, random.State);
    }

    /// <summary>
    ///     Draw(mask, limit) halves a draw while it exceeds the limit: seed 3,626 draws 127 (3,626 x 797 mod 4,099), so
    ///     Draw(0x7F, 100) is 63; seed 463 draws 101, so 50. ⚠ Near miss: clamping to the limit gives 100 both times. A
    ///     reseed restarts the sequence and counts on.
    /// </summary>
    [Fact]
    public void DrawHalvesAboveTheLimit()
    {
        var random = new DaggerfallTerrainRandom(3626);
        Assert.Equal(63, random.Draw(0x7F, 100));

        random.Seed(463);
        Assert.Equal(50, random.Draw(0x7F, 100));
        Assert.Equal(2, random.Calls);
        Assert.Equal(101u, random.State);
    }

    /// <summary>
    ///     Every static table is FALL.EXE's byte for byte: HeightUnits as little-endian dwords (0xC29B8), BaseClass (0xC2362),
    ///     Despeckle (0xC2352), AutotileRecord (0x153A00), AutotileFlip (0x153B00) and MonthSeason (0x17A288). ⚠ Near miss:
    ///     any single changed entry changes its digest.
    /// </summary>
    [Fact]
    public void EveryTableIsFallExes()
    {
        var heights = new byte[DaggerfallTerrainTables.HeightUnits.Length * 4];
        for (var i = 0; i < DaggerfallTerrainTables.HeightUnits.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(heights.AsSpan(4 * i), DaggerfallTerrainTables.HeightUnits[i]);
        }

        Assert.Equal(128, DaggerfallTerrainTables.HeightUnits.Length);
        Assert.Equal("a40ab0c2e1563dbf5a8fbf60f410fa036a05a934f44fafedd942b5f0c5ee8ab7",
            DaggerfallTerrainFixture.Sha256(heights));
        Assert.Equal("ed84496a4197bf1007cefd3bb45744259e392afcab019cc5a57abbf025f9c521",
            DaggerfallTerrainFixture.Sha256(DaggerfallTerrainTables.BaseClass));
        Assert.Equal("72beea9b1e28364a828b0a949641d7d568e19b5722bacb922996f99f869a06e8",
            DaggerfallTerrainFixture.Sha256(DaggerfallTerrainTables.Despeckle));
        Assert.Equal("c43254a2ec79fc8023fe7c118f9f4cea159315e7617b9f67513d539604f88b05",
            DaggerfallTerrainFixture.Sha256(DaggerfallTerrainTables.AutotileRecord));
        Assert.Equal("af103543c1482030a4cc5d0c3a925c2cb796fd1b3cbe8f136f3d1350c855952f",
            DaggerfallTerrainFixture.Sha256(DaggerfallTerrainTables.AutotileFlip));
        Assert.Equal("a63875fa657fdbe3c8ac42f938a0d917f3cacf74fa6ff2a295619e123b4ea066",
            DaggerfallTerrainFixture.Sha256(DaggerfallTerrainTables.MonthSeason));
        Assert.Equal(680, DaggerfallTerrainTables.Units(44));
        Assert.Equal(7760, DaggerfallTerrainTables.Units(127));
        Assert.Equal(23, DaggerfallTerrainTables.DespeckleRead(8));
        Assert.Equal(DaggerfallTerrainTables.BaseClass[0], DaggerfallTerrainTables.DespeckleRead(16));
        Assert.Equal(-1, DaggerfallTerrainTables.DespeckleRead(80));
    }
}
