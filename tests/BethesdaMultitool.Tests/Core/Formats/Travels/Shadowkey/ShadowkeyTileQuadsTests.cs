using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The one zone face rule (<see cref="ShadowkeyTileQuads" />), read from 6R51.APP's cell loop 0x10016D50..0x10017B08 and
///     quad drawer 0x1005D784 and emulated by the binding verifier 2026-10-26, which the zone reader's terrain and the 2D
///     floor plan share. The unique-code grid gives every surface byte of every cell that can reach a face its own
///     <c>.sur</c> row, so a face's surface names the one (cell, byte) it was read from: a wall must read its NEIGHBOR's
///     band slot and a horizontal face its own byte 30, 31 or 32, and each near miss (the drawn cell's own slots, the
///     bands swapped, band slots on horizontal faces) reads another row.
/// </summary>
public sealed class ShadowkeyTileQuadsTests
{
    /// <summary>The unique-code grid's side.</summary>
    private const int Side = 5;

    /// <summary>Codes the unique-code grid hands out: 21 cells x 8 band slots + 9 interior cells x 3 surfaces.</summary>
    private const int CodeCount = 195;

    /// <summary>Per cell of the unique-code grid, bytes 22..32 (0xFF where the cell can reach no face).</summary>
    private static readonly byte[][] UniqueCodes = BuildCodes();

    /// <summary>The golden grid's prototype 1, 2 and 3 band slots: downstands surface 2, risers surface 3.</summary>
    private static readonly byte[] GoldenSlots = [2, 2, 2, 2, 3, 3, 3, 3];

    /// <summary>
    ///     The golden 5 x 4 zone, the Python oracle's <c>golden_zone</c> byte for byte
    ///     (<c>tools/scripts/gate2/shadowkey_cover.py</c>). Interior cells (1..3, 1..2): (1, 1) flat P0 (light 0, clamped);
    ///     (2, 1) the slope P1 (floor 0, 64, 128, 0; underside 0xFF, so its top is a sky lid); (3, 1) blocked P3 (floor 0x80,
    ///     ceiling 0x200: its top and walls); (1, 2) the slope with k = 2 (flags 0x20); (2, 2) flat; (3, 2) the raised P2
    ///     (floor 0x100, ceiling 0x300, hidden top 4, nudge 1 at grid corner (3, 2)). Border: P0 but the raised (2, 0) and
    ///     (0, 2). Lights 0x400 + 0x100 (x + 2 y), cell (1, 1) 0 and (4, 3) 0x4000. Surfaces: 0 (1, 1, 0, 0, 0, t0), 1 (2, 2,
    ///     32, -16, 0, t1), 2 (3, 3, 0, 0, negate u, t0), 3 (4, 4, 100, -60, negate v, t1), 4 (hidden). Derived by hand: 26
    ///     drawn faces (5 floors, 3 undersides, 5 tops, 8 risers, 5 downstands) of 29 records, 4 zero-area triangles.
    /// </summary>
    internal static ShadowkeyTestBuilder.Zone GoldenZone()
    {
        var lights = new ushort[20];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 5; x++)
            {
                lights[y * 5 + x] = (ushort)(0x400 + 0x100 * (x + 2 * y));
            }
        }

        lights[1 * 5 + 1] = 0;
        lights[3 * 5 + 4] = 0x4000;
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = "golden",
            Width = 5,
            Height = 4,
            Cells =
            [
                (0, 0), (0, 0), (0, 2), (0, 0), (0, 0),
                (0, 0), (0, 0), (0, 1), (ShadowkeyMapCell.BlockedFlag, 3), (0, 0),
                (0, 2), (0x20, 1), (0, 0), (0, 2), (0, 0),
                (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)
            ],
            Lights = lights,
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                new ShadowkeyTestBuilder.Prototype([0, 64, 128, 0], [0x400, 0x400, 0x400, 0x400])
                {
                    WallSlots = GoldenSlots, Underside = ShadowkeyCellPrototype.NoSurface, Top = 1
                },
                new ShadowkeyTestBuilder.Prototype([0x100, 0x100, 0x100, 0x100], [0x300, 0x300, 0x300, 0x300])
                {
                    WallSlots = GoldenSlots, Top = 4, Nudge = 1
                },
                new ShadowkeyTestBuilder.Prototype([0x80, 0x80, 0x80, 0x80], [0x200, 0x200, 0x200, 0x200])
                {
                    WallSlots = GoldenSlots, Top = 1
                }
            ],
            Surfaces =
            [
                new ShadowkeyTestBuilder.Surface(1, 1, 0, 0, 0, 0),
                new ShadowkeyTestBuilder.Surface(2, 2, 32, -16, 0, 1),
                new ShadowkeyTestBuilder.Surface(3, 3, 0, 0, ShadowkeySurface.NegateUFlag, 0),
                new ShadowkeyTestBuilder.Surface(4, 4, 100, -60, ShadowkeySurface.NegateVFlag, 1),
                new ShadowkeyTestBuilder.Surface(1, 1, 0, 0, ShadowkeySurface.HiddenFlag, 0)
            ]
        };
    }

    /// <summary>A built zone's grid, prototypes and surfaces, parsed by the production readers.</summary>
    internal static (ShadowkeyZoneMap Map, ShadowkeyCellPrototypes Prototypes, IReadOnlyList<ShadowkeySurface> Surfaces)
        Parse(ShadowkeyTestBuilder.Zone zone)
    {
        var files = zone.Build();
        var stem = zone.Stem;
        var map = ShadowkeyZoneMap.Parse(ShadowkeyCompressedFile.Inflate(files[stem + ".zmp"], stem + ".zmp"),
            stem + ".zmp");
        var prototypes = ShadowkeyCellPrototypes.Parse(
            ShadowkeyCompressedFile.Inflate(files[stem + ".zcp"], stem + ".zcp"), stem + ".zcp");
        var surfaces = ShadowkeyZoneFiles.ParseSur(files[stem + ".sur"], stem + ".sur");
        return (map, prototypes, surfaces);
    }

    [Fact]
    public void EveryFace_ReadsTheByteTheRuleNames_AndEveryNearMissReadsAnother()
    {
        var (map, prototypes, surfaces) = Parse(UniqueZone());
        var decode = Decoder();

        var faces = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).ToList();

        // Hand count: the five even interior cells draw both walls on all four edges, the four odd ones only toward the
        // border (their even neighbors are lower), and every interior cell its floor, underside and top.
        Assert.Equal(75, faces.Count);
        Assert.Equal(24, faces.Count(static f => f.Kind == ShadowkeyTileQuadKind.Riser));
        Assert.Equal(24, faces.Count(static f => f.Kind == ShadowkeyTileQuadKind.Downstand));
        Assert.Equal(9, faces.Count(static f => f.Kind == ShadowkeyTileQuadKind.Floor));
        Assert.Equal(9, faces.Count(static f => f.Kind == ShadowkeyTileQuadKind.Underside));
        Assert.Equal(9, faces.Count(static f => f.Kind == ShadowkeyTileQuadKind.Top));
        foreach (var face in faces)
        {
            // Border cells emit nothing: every face is an interior cell's.
            Assert.True(IsInterior(face.X, face.Y), $"a face of border cell ({face.X}, {face.Y})");
            var expected = ExpectedByte(face);
            var owner = face.IsWall ? Index(face.PassedX, face.PassedY) : Index(face.X, face.Y);
            Assert.Equal((owner, expected), decode[face.Surface]);
            if (face.IsWall)
            {
                // Near misses: the drawn cell's own slot for that side, and the neighbor's other band.
                Assert.NotEqual(Code(Index(face.X, face.Y), expected), face.Surface);
                Assert.NotEqual(Code(owner, expected < 26 ? expected + 4 : expected - 4), face.Surface);
            }
            else
            {
                // Near miss: a band slot of the cell itself.
                Assert.NotEqual(Code(owner, 22), face.Surface);
            }
        }

        // An interior cell's wall toward a border cell is painted with the border cell's slot.
        Assert.Contains(faces, static f => f.IsWall && !IsInterior(f.PassedX, f.PassedY));
    }

    /// <summary>
    ///     Cell (1, 1) of the unique-code grid (floor 0, ceiling 0x400; its east and +row neighbors 0x80 / 0x380, its west
    ///     and -row neighbors the border's 0x100 / 0x300) in the game's order, each face with the drawer's vertex order,
    ///     raw corner heights, the passed cell and the u mode.
    /// </summary>
    [Fact]
    public void OneCell_EmitsItsFacesInTheGamesOrder_WithTheDrawersVertices()
    {
        var (map, prototypes, surfaces) = Parse(UniqueZone());

        var faces = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).Take(11).ToList();

        Assert.All(faces, static f => Assert.Equal((1, 1), (f.X, f.Y)));
        AssertFace(faces[0], ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.East, (2, 1), ShadowkeyTileQuads.EastWallMode,
            (2, 1, 0x80), (2, 1, 0), (2, 2, 0), (2, 2, 0x80));
        AssertFace(faces[1], ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.East, (2, 1),
            ShadowkeyTileQuads.EastWallMode, (2, 1, 0x400), (2, 1, 0x380), (2, 2, 0x380), (2, 2, 0x400));
        AssertFace(faces[2], ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.West, (0, 1), ShadowkeyTileQuads.WestWallMode,
            (1, 2, 0x100), (1, 2, 0), (1, 1, 0), (1, 1, 0x100));
        AssertFace(faces[3], ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.West, (0, 1),
            ShadowkeyTileQuads.WestWallMode, (1, 2, 0x400), (1, 2, 0x300), (1, 1, 0x300), (1, 1, 0x400));
        AssertFace(faces[4], ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.PlusRow, (1, 2),
            ShadowkeyTileQuads.PlusRowWallMode, (2, 2, 0x80), (2, 2, 0), (1, 2, 0), (1, 2, 0x80));
        AssertFace(faces[5], ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.PlusRow, (1, 2),
            ShadowkeyTileQuads.PlusRowWallMode, (2, 2, 0x400), (2, 2, 0x380), (1, 2, 0x380), (1, 2, 0x400));
        AssertFace(faces[6], ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.MinusRow, (1, 0),
            ShadowkeyTileQuads.MinusRowWallMode, (1, 1, 0x100), (1, 1, 0), (2, 1, 0), (2, 1, 0x100));
        AssertFace(faces[7], ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.MinusRow, (1, 0),
            ShadowkeyTileQuads.MinusRowWallMode, (1, 1, 0x400), (1, 1, 0x300), (2, 1, 0x300), (2, 1, 0x400));
        AssertFace(faces[8], ShadowkeyTileQuadKind.Floor, null, (1, 1), ShadowkeyTileQuads.FloorMode,
            (1, 2, 0), (2, 2, 0), (2, 1, 0), (1, 1, 0));
        AssertFace(faces[9], ShadowkeyTileQuadKind.Underside, null, (1, 1), ShadowkeyTileQuads.CeilingMode,
            (1, 1, 0x400), (2, 1, 0x400), (2, 2, 0x400), (1, 2, 0x400));
        AssertFace(faces[10], ShadowkeyTileQuadKind.Top, null, (1, 1), ShadowkeyTileQuads.CeilingMode,
            (1, 2, 0x400), (2, 2, 0x400), (2, 1, 0x400), (1, 1, 0x400));
    }

    /// <summary>
    ///     On an x edge both faces are skipped when the neighbor's downstand slot is 0xFF, records and all; a 0xFF riser
    ///     slot alone leaves the downstand and keeps the riser's record (which the drawer refuses). Control: the unchanged
    ///     grid draws both east faces of (1, 1).
    /// </summary>
    [Fact]
    public void AnXEdge_IsSkippedOnlyByTheNeighborsDownstandSlot()
    {
        var (map, prototypes, surfaces) = Parse(UniqueZone(static codes => codes[Index(2, 1)][0] = 0xFF));
        var (riserMap, riserPrototypes, riserSurfaces) = Parse(UniqueZone(static codes => codes[Index(2, 1)][4] = 0xFF));
        var (plainMap, plainPrototypes, plainSurfaces) = Parse(UniqueZone());

        Assert.DoesNotContain(ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces, includeUndrawn: true), EastOf11);
        var riserRecords = ShadowkeyTileQuads.Enumerate(riserMap, riserPrototypes, riserSurfaces, includeUndrawn: true)
            .Where(EastOf11).ToList();
        Assert.Equal(new[] { ShadowkeyTileQuadKind.Riser, ShadowkeyTileQuadKind.Downstand }, riserRecords.Select(static f => f.Kind));
        Assert.Equal(ShadowkeyCellPrototype.NoSurface, riserRecords[0].Surface);
        Assert.Equal(new[] { ShadowkeyTileQuadKind.Downstand },
            ShadowkeyTileQuads.Enumerate(riserMap, riserPrototypes, riserSurfaces).Where(EastOf11).Select(static f => f.Kind));
        Assert.Equal(2, ShadowkeyTileQuads.Enumerate(plainMap, plainPrototypes, plainSurfaces).Count(EastOf11));
    }

    /// <summary>
    ///     The row edges have no skip: a 0xFF +row downstand slot still emits the face record (with its 0xFF surface,
    ///     returned under <c>includeUndrawn</c>) and the drawer refuses it, so the default enumeration drops it; the riser
    ///     beside it is drawn.
    /// </summary>
    [Fact]
    public void ARowEdge_IsNotSkipped_ItsUndrawnFaceIsARecordTheDrawerRefuses()
    {
        var (map, prototypes, surfaces) = Parse(UniqueZone(static codes => codes[Index(1, 2)][2] = 0xFF));

        var records = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces, includeUndrawn: true)
            .Where(static f => (f.X, f.Y, f.Edge) == (1, 1, ShadowkeyWallEdge.PlusRow)).ToList();
        var drawn = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces)
            .Where(static f => (f.X, f.Y, f.Edge) == (1, 1, ShadowkeyWallEdge.PlusRow)).ToList();

        Assert.Equal(new[] { ShadowkeyTileQuadKind.Riser, ShadowkeyTileQuadKind.Downstand }, records.Select(static f => f.Kind));
        Assert.Equal(ShadowkeyCellPrototype.NoSurface, records[1].Surface);
        Assert.Equal(new[] { ShadowkeyTileQuadKind.Riser }, drawn.Select(static f => f.Kind));
    }

    /// <summary>
    ///     Flag 0x02 on the neighbor's DOWNSTAND slot's <c>.sur</c> row swaps the u mode of both x-edge faces (east 1 to 0,
    ///     west 0 to 1); on the riser slot's row it changes nothing, and a row edge ignores it.
    /// </summary>
    [Fact]
    public void Flag0x02_OnTheDownstandSlotsRow_SwapsTheXEdgeModes()
    {
        var east = Modes(Parse(UniqueZone(flagged: [Code(Index(2, 1), 22)])), ShadowkeyWallEdge.East);
        var eastRiserRow = Modes(Parse(UniqueZone(flagged: [Code(Index(2, 1), 26)])), ShadowkeyWallEdge.East);
        var west = Modes(Parse(UniqueZone(flagged: [Code(Index(0, 1), 23)])), ShadowkeyWallEdge.West);
        var row = Modes(Parse(UniqueZone(flagged: [Code(Index(1, 2), 24)])), ShadowkeyWallEdge.PlusRow);

        Assert.Equal(new[] { ShadowkeyTileQuads.WestWallMode, ShadowkeyTileQuads.WestWallMode }, east);
        Assert.Equal(new[] { ShadowkeyTileQuads.EastWallMode, ShadowkeyTileQuads.EastWallMode }, eastRiserRow);
        Assert.Equal(new[] { ShadowkeyTileQuads.EastWallMode, ShadowkeyTileQuads.EastWallMode }, west);
        Assert.Equal(new[] { ShadowkeyTileQuads.PlusRowWallMode, ShadowkeyTileQuads.PlusRowWallMode }, row);
    }

    /// <summary>
    ///     An open cell beside a blocked one draws the STEP rule toward it, not the former full wall: a riser from its floor
    ///     to the neighbor's (0 to 0x100) and a downstand from its ceiling to the neighbor's (0x400 to 0x300). Control: the
    ///     former reading's one wall from 0 to 0x400 is not among its faces. The blocked cell draws its top.
    /// </summary>
    [Fact]
    public void AnOpenCellBesideABlockedOne_DrawsTheStepsNotAFullWall()
    {
        var (map, prototypes, surfaces) = Parse(new ShadowkeyTestBuilder.Zone
        {
            Width = 4,
            Height = 3,
            Cells = [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (ShadowkeyMapCell.BlockedFlag, 1), (0, 0),
                (0, 0), (0, 0), (0, 0), (0, 0)],
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                new ShadowkeyTestBuilder.Prototype([0x100, 0x100, 0x100, 0x100], [0x300, 0x300, 0x300, 0x300])
                {
                    WallSlots = [0, 0, 0, 0, 1, 1, 1, 1]
                }
            ]
        });

        var faces = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).ToList();
        var east = faces.Where(static f => (f.X, f.Y, f.Edge) == (1, 1, ShadowkeyWallEdge.East)).ToList();

        Assert.Equal(2, east.Count);
        AssertFace(east[0], ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.East, (2, 1), ShadowkeyTileQuads.EastWallMode,
            (2, 1, 0x100), (2, 1, 0), (2, 2, 0), (2, 2, 0x100));
        Assert.Equal(1, east[0].Surface);
        AssertFace(east[1], ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.East, (2, 1),
            ShadowkeyTileQuads.EastWallMode, (2, 1, 0x400), (2, 1, 0x300), (2, 2, 0x300), (2, 2, 0x400));
        Assert.Equal(0, east[1].Surface);
        Assert.DoesNotContain(faces, static f => f.IsWall && new[] { f.V0, f.V1, f.V2, f.V3 }.Min(static c => c.Height) == 0 &&
                                                 new[] { f.V0, f.V1, f.V2, f.V3 }.Max(static c => c.Height) == 0x400);
        Assert.Equal(new[] { ShadowkeyTileQuadKind.Top },
            faces.Where(static f => (f.X, f.Y) == (2, 1)).Select(static f => f.Kind));
    }

    /// <summary>
    ///     A blocked interior cell draws its walls and its ceiling top, and no floor or underside; the same cell open draws
    ///     those two as well.
    /// </summary>
    [Fact]
    public void ABlockedInteriorCell_DrawsItsTopAndWalls()
    {
        ShadowkeyTestBuilder.Zone Pit(byte flags)
        {
            var border = new ShadowkeyTestBuilder.Prototype([0x100, 0x100, 0x100, 0x100], [0x300, 0x300, 0x300, 0x300])
            {
                WallSlots = [0, 0, 0, 0, 1, 1, 1, 1]
            };
            return new ShadowkeyTestBuilder.Zone
            {
                Width = 3,
                Height = 3,
                Cells = [(0, 1), (0, 1), (0, 1), (0, 1), (flags, 0), (0, 1), (0, 1), (0, 1), (0, 1)],
                Prototypes = [ShadowkeyTestBuilder.Prototype.Flat, border]
            };
        }

        var (map, prototypes, surfaces) = Parse(Pit(ShadowkeyMapCell.BlockedFlag));
        var (openMap, openPrototypes, openSurfaces) = Parse(Pit(0));

        var blocked = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).ToList();
        var open = ShadowkeyTileQuads.Enumerate(openMap, openPrototypes, openSurfaces).ToList();

        Assert.Equal(9, blocked.Count);
        Assert.Equal(8, blocked.Count(static f => f.IsWall));
        Assert.Equal(ShadowkeyTileQuadKind.Top, blocked[8].Kind);
        Assert.DoesNotContain(blocked, static f => f.Kind is ShadowkeyTileQuadKind.Floor or ShadowkeyTileQuadKind.Underside);
        Assert.Equal(11, open.Count);
    }

    /// <summary>
    ///     A riser keeps its raw corners: where the neighbor's floor is higher at one shared corner and lower at the other,
    ///     the face folds (v2 at the cell's 0x100 above v3 at the neighbor's 0). Control: the former clamp to the higher
    ///     floor would put v3 at 0x100.
    /// </summary>
    [Fact]
    public void AFoldedRiser_KeepsItsRawCorners()
    {
        var (map, prototypes, surfaces) = Parse(FoldZone(0));

        var riser = Assert.Single(ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces),
            static f => (f.X, f.Y, f.Kind, f.Edge) == (1, 1, ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.East));

        AssertFace(riser, ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.East, (2, 1), ShadowkeyTileQuads.EastWallMode,
            (2, 1, 0x80), (2, 1, 0), (2, 2, 0x100), (2, 2, 0));
        Assert.NotEqual(Math.Max(riser.V2.Height, riser.V3.Height), riser.V3.Height);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 0, 0)]
    public void TheCornerSlots_AreTheMeasuredTable(int slot, int dx, int dy)
    {
        Assert.Equal((dx, dy), ShadowkeyTileQuads.CornerOffset(slot));
        Assert.Equal(ShadowkeyTileQuads.CornerOffset(slot), ShadowkeyZoneSceneBuilder.CornerOffset(slot));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void ACornerSlotOutsideTheRecord_Throws(int slot)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyTileQuads.CornerOffset(slot));
    }

    /// <summary>
    ///     The golden grid's hand count: 26 drawn faces of 29 records; the undrawn three are the two slope cells' 0xFF
    ///     undersides and the raised cell's hidden (flag 0x20) top.
    /// </summary>
    [Fact]
    public void TheGoldenGrid_DrawsTheHandDerivedFaces()
    {
        var (map, prototypes, surfaces) = Parse(GoldenZone());

        var drawn = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).ToList();
        var records = ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces, includeUndrawn: true).ToList();

        Assert.Equal(5, drawn.Count(static f => f.Kind == ShadowkeyTileQuadKind.Floor));
        Assert.Equal(3, drawn.Count(static f => f.Kind == ShadowkeyTileQuadKind.Underside));
        Assert.Equal(5, drawn.Count(static f => f.Kind == ShadowkeyTileQuadKind.Top));
        Assert.Equal(8, drawn.Count(static f => f.Kind == ShadowkeyTileQuadKind.Riser));
        Assert.Equal(5, drawn.Count(static f => f.Kind == ShadowkeyTileQuadKind.Downstand));
        Assert.Equal(26, drawn.Count);
        Assert.Equal(29, records.Count);
        var undrawn = records.Except(drawn).ToList();
        Assert.Equal(new[] { (2, 1, ShadowkeyTileQuadKind.Underside), (1, 2, ShadowkeyTileQuadKind.Underside),
            (3, 2, ShadowkeyTileQuadKind.Top) }, undrawn.Select(static f => (f.X, f.Y, f.Kind)));
    }

    [Fact]
    public void IsDrawn_RefusesNoSurfaceAHiddenRowAndAMissingRow_AndIgnoresTheScrollFlags()
    {
        IReadOnlyList<ShadowkeySurface> surfaces =
        [
            new(1, 1, 0, 0, 0, 0), new(1, 1, 0, 0, ShadowkeySurface.HiddenFlag, 0),
            new(1, 1, 0, 0, ShadowkeySurface.ScrollUFlag | ShadowkeySurface.ScrollVFlag, 0)
        ];

        Assert.True(ShadowkeyTileQuads.IsDrawn(0, surfaces));
        Assert.False(ShadowkeyTileQuads.IsDrawn(1, surfaces));
        Assert.True(ShadowkeyTileQuads.IsDrawn(2, surfaces));
        Assert.False(ShadowkeyTileQuads.IsDrawn(3, surfaces));
        Assert.False(ShadowkeyTileQuads.IsDrawn(ShadowkeyCellPrototype.NoSurface, surfaces));
    }

    /// <summary>A cell naming a missing prototype, or a prototype a missing surface, throws on the call, before any face.</summary>
    [Fact]
    public void AMissingPrototypeOrSurface_ThrowsBeforeAnyFace()
    {
        var zone = GoldenZone();
        var files = zone.Build();
        var zmp = ShadowkeyCompressedFile.Inflate(files["golden.zmp"], "golden.zmp");
        BinaryPrimitives.WriteUInt16LittleEndian(zmp.AsSpan(ShadowkeyZoneMap.HeaderLength + 4), 9);
        var badMap = ShadowkeyZoneMap.Parse(zmp, "golden.zmp");
        var (map, prototypes, surfaces) = Parse(zone);
        var (_, badPrototypes, _) = Parse(new ShadowkeyTestBuilder.Zone
        {
            Stem = "golden",
            Width = 5,
            Height = 4,
            Cells = zone.Cells,
            Prototypes = [.. zone.Prototypes[..3], zone.Prototypes[3] with { Top = 7 }],
            Surfaces = zone.Surfaces
        });

        var missingPrototype = Assert.Throws<InvalidDataException>(() =>
            ShadowkeyTileQuads.Enumerate(badMap, prototypes, surfaces));
        Assert.Contains("indexes prototype 9", missingPrototype.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ShadowkeyTileQuads.Enumerate(map, badPrototypes, surfaces));
        Assert.Equal(26, ShadowkeyTileQuads.Enumerate(map, prototypes, surfaces).Count());
    }

    /// <summary>
    ///     The fold zone (4 x 3): cell (1, 1) floor (0, 0x100, 0, 0) beside (2, 1) floor (0, 0, 0, 0x80) whose slots paint
    ///     walls (downstands 0, risers 1); <paramref name="flags" /> on (1, 1).
    /// </summary>
    internal static ShadowkeyTestBuilder.Zone FoldZone(byte flags)
    {
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = "fold",
            Width = 4,
            Height = 3,
            Cells = [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (flags, 1), (0, 2), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)],
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                new ShadowkeyTestBuilder.Prototype([0, 0x100, 0, 0], [0x400, 0x400, 0x400, 0x400]),
                new ShadowkeyTestBuilder.Prototype([0, 0, 0, 0x80], [0x400, 0x400, 0x400, 0x400])
                {
                    WallSlots = [0, 0, 0, 0, 1, 1, 1, 1]
                }
            ]
        };
    }

    private static bool EastOf11(ShadowkeyTileQuad face)
    {
        return (face.X, face.Y, face.Edge) == (1, 1, ShadowkeyWallEdge.East);
    }

    private static int[] Modes(
        (ShadowkeyZoneMap Map, ShadowkeyCellPrototypes Prototypes, IReadOnlyList<ShadowkeySurface> Surfaces) grid,
        ShadowkeyWallEdge edge)
    {
        return ShadowkeyTileQuads.Enumerate(grid.Map, grid.Prototypes, grid.Surfaces)
            .Where(f => (f.X, f.Y, f.Edge) == (1, 1, edge)).Select(static f => f.UvMode).ToArray();
    }

    private static void AssertFace(ShadowkeyTileQuad face, ShadowkeyTileQuadKind kind, ShadowkeyWallEdge? edge,
        (int X, int Y) passed, int mode, (int X, int Y, int H) v0, (int X, int Y, int H) v1, (int X, int Y, int H) v2,
        (int X, int Y, int H) v3)
    {
        Assert.Equal((kind, edge), (face.Kind, face.Edge));
        Assert.Equal(passed, (face.PassedX, face.PassedY));
        Assert.Equal(mode, face.UvMode);
        Assert.Equal(new[] { v0, v1, v2, v3 },
            new[] { face.V0, face.V1, face.V2, face.V3 }.Select(static c => (c.X, c.Y, (int)c.Height)));
    }

    /// <summary>The byte of the passed cell's prototype a face reads (see the type remarks).</summary>
    private static int ExpectedByte(ShadowkeyTileQuad face)
    {
        if (!face.IsWall)
        {
            return face.Kind switch
            {
                ShadowkeyTileQuadKind.Floor => 32,
                ShadowkeyTileQuadKind.Underside => 30,
                _ => 31
            };
        }

        var side = face.Edge switch
        {
            ShadowkeyWallEdge.East => 0,
            ShadowkeyWallEdge.West => 1,
            ShadowkeyWallEdge.PlusRow => 2,
            _ => 3
        };
        return (face.Kind == ShadowkeyTileQuadKind.Riser ? 26 : 22) + side;
    }

    private static int Index(int x, int y)
    {
        return y * Side + x;
    }

    private static bool IsInterior(int x, int y)
    {
        return x is >= 1 and <= Side - 2 && y is >= 1 and <= Side - 2;
    }

    private static byte Code(int cell, int recordByte)
    {
        return UniqueCodes[cell][recordByte - 22];
    }

    private static byte[][] BuildCodes()
    {
        var codes = new byte[Side * Side][];
        var next = 0;
        for (var cell = 0; cell < codes.Length; cell++)
        {
            var (x, y) = (cell % Side, cell / Side);
            codes[cell] = Enumerable.Repeat(ShadowkeyCellPrototype.NoSurface, 11).ToArray();
            var corner = (x == 0 || x == Side - 1) && (y == 0 || y == Side - 1);
            if (corner)
            {
                continue;
            }

            var reached = IsInterior(x, y) ? 11 : 8;
            for (var b = 0; b < reached; b++)
            {
                codes[cell][b] = (byte)next++;
            }
        }

        if (next != CodeCount)
        {
            throw new InvalidOperationException("The unique-code grid hands out " + next + " codes.");
        }

        return codes;
    }

    /// <summary>Every code back to its (cell, record byte).</summary>
    private static Dictionary<byte, (int Cell, int Byte)> Decoder()
    {
        var decode = new Dictionary<byte, (int, int)>();
        for (var cell = 0; cell < UniqueCodes.Length; cell++)
        {
            for (var b = 0; b < 11; b++)
            {
                if (UniqueCodes[cell][b] != ShadowkeyCellPrototype.NoSurface)
                {
                    decode.Add(UniqueCodes[cell][b], (cell, 22 + b));
                }
            }
        }

        return decode;
    }

    /// <summary>
    ///     The unique-code grid (5 x 5, cell i using prototype i): interior cells with x + y even floor 0, ceiling 0x400,
    ///     odd 0x80, 0x380, border cells 0x100, 0x300; bytes 22..32 from <see cref="UniqueCodes" /> (after
    ///     <paramref name="edit" />); <see cref="CodeCount" /> plain <c>.sur</c> rows (1, 1, 0, 0, 0, texture 0), flag 0x02
    ///     on the rows in <paramref name="flagged" />.
    /// </summary>
    private static ShadowkeyTestBuilder.Zone UniqueZone(Action<byte[][]>? edit = null, int[]? flagged = null)
    {
        var codes = UniqueCodes.Select(static c => c.ToArray()).ToArray();
        edit?.Invoke(codes);
        var prototypes = new ShadowkeyTestBuilder.Prototype[Side * Side];
        for (var cell = 0; cell < prototypes.Length; cell++)
        {
            var (x, y) = (cell % Side, cell / Side);
            short floor = 0x100, ceiling = 0x300;
            if (IsInterior(x, y))
            {
                (floor, ceiling) = (x + y) % 2 == 0 ? ((short)0, (short)0x400) : ((short)0x80, (short)0x380);
            }

            prototypes[cell] = new ShadowkeyTestBuilder.Prototype([floor, floor, floor, floor],
                [ceiling, ceiling, ceiling, ceiling])
            {
                WallSlots = codes[cell][..8], Underside = codes[cell][8], Top = codes[cell][9],
                FloorSurface = codes[cell][10]
            };
        }

        var surfaces = Enumerable.Range(0, CodeCount).Select(code => new ShadowkeyTestBuilder.Surface(1, 1, 0, 0,
            flagged?.Contains(code) == true ? ShadowkeySurface.NegateUFlag : (byte)0, 0)).ToArray();
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = "unique",
            Width = Side,
            Height = Side,
            Cells = Enumerable.Range(0, Side * Side).Select(static i => ((byte)0, (ushort)i)).ToArray(),
            Prototypes = prototypes,
            Surfaces = surfaces
        };
    }
}
