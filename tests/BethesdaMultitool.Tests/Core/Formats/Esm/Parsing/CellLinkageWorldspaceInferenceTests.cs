using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public class CellLinkageWorldspaceInferenceTests
{
    [Fact]
    public void InferCellWorldspaces_DoesNotAssignWhenBoundsOverlap()
    {
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x1000,
                GridX = 3,
                GridY = -2
            }
        };
        var worldspaces = new List<WorldspaceRecord>
        {
            CreateWorldspace(0x10, "Large", -3, 5, 7, -8),
            CreateWorldspace(0x20, "Small", -1, 5, 3, -3)
        };

        CellLinkageHandler.InferCellWorldspaces(cells, worldspaces);

        Assert.Null(cells[0].WorldspaceFormId);
        Assert.Equal("AmbiguousBounds", cells[0].WorldspaceAssignmentSource);
        Assert.Equal(new uint[] { 0x10, 0x20 }, cells[0].CandidateWorldspaceFormIds);
    }

    [Fact]
    public void ResolveRuntimeAnchoredCellRuns_AssignsAdjacentAmbiguousCellsToRuntimeAnchor()
    {
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x1000,
                GridX = 3,
                GridY = -1,
                WorldspaceFormId = 0x10,
                WorldspaceAssignmentSource = "RuntimeCellMap"
            },
            new()
            {
                FormId = 0x1001,
                GridX = 3,
                GridY = -2,
                WorldspaceAssignmentSource = "AmbiguousBounds",
                CandidateWorldspaceFormIds = [0x10, 0x20]
            },
            new()
            {
                FormId = 0x1002,
                GridX = 3,
                GridY = -3,
                WorldspaceAssignmentSource = "AmbiguousBounds",
                CandidateWorldspaceFormIds = [0x10, 0x20]
            }
        };
        var worldspaces = new List<WorldspaceRecord>
        {
            CreateWorldspace(0x10, "TheStripWorld", -3, 5, 7, -8),
            CreateWorldspace(0x20, "GreenhouseWorld01", -1, 5, 3, -3)
        };
        var runtimeMaps = new Dictionary<uint, RuntimeWorldspaceData>
        {
            [0x10] = new()
            {
                FormId = 0x10,
                Cells =
                [
                    new RuntimeCellMapEntry
                    {
                        CellFormId = 0x1000,
                        GridX = 3,
                        GridY = -1,
                        WorldspaceFormId = 0x10
                    }
                ]
            }
        };

        var reassigned = CellLinkageHandler.ResolveRuntimeAnchoredCellRuns(cells, worldspaces, runtimeMaps);

        Assert.Equal(2, reassigned);
        Assert.Equal(0x10u, cells[1].WorldspaceFormId);
        Assert.Equal(0x10u, cells[2].WorldspaceFormId);
        Assert.Equal("FragmentRun", cells[1].WorldspaceAssignmentSource);
        Assert.Equal("FragmentRun", cells[2].WorldspaceAssignmentSource);
    }

    [Fact]
    public void ResolveRuntimeAnchoredCellRuns_DoesNotAssignWhenAnchorWorldspaceIsNotCandidate()
    {
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x1000,
                GridX = 3,
                GridY = -1,
                WorldspaceFormId = 0x10,
                WorldspaceAssignmentSource = "RuntimeCellMap"
            },
            new()
            {
                FormId = 0x1001,
                GridX = 3,
                GridY = -2,
                WorldspaceAssignmentSource = "AmbiguousBounds",
                CandidateWorldspaceFormIds = [0x20]
            }
        };
        var worldspaces = new List<WorldspaceRecord>
        {
            CreateWorldspace(0x10, "TheStripWorld", -3, 5, 7, -8),
            CreateWorldspace(0x20, "Other", -1, 5, 3, -3)
        };
        var runtimeMaps = new Dictionary<uint, RuntimeWorldspaceData>
        {
            [0x10] = new()
            {
                FormId = 0x10,
                Cells =
                [
                    new RuntimeCellMapEntry
                    {
                        CellFormId = 0x1000,
                        GridX = 3,
                        GridY = -1,
                        WorldspaceFormId = 0x10
                    }
                ]
            }
        };

        var reassigned = CellLinkageHandler.ResolveRuntimeAnchoredCellRuns(cells, worldspaces, runtimeMaps);

        Assert.Equal(0, reassigned);
        Assert.Null(cells[1].WorldspaceFormId);
    }

    [Fact]
    public void CreateVirtualCells_UsesOffsetClusterAdjacencyForMissingExteriorTile()
    {
        var existingCells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x1000,
                GridX = -4,
                GridY = -1,
                WorldspaceFormId = 0x10,
                Offset = 0x2000,
                IsBigEndian = true
            },
            new()
            {
                FormId = 0x1001,
                GridX = -4,
                GridY = -2,
                WorldspaceFormId = 0x10,
                Offset = 0x2800,
                IsBigEndian = true
            }
        };
        var orphan = new ExtractedRefrRecord
        {
            Header = new DetectedMainRecord("REFR", 0, 0, 0x3000, 0x1F00, true),
            BaseFormId = 0x4000,
            Position = new PositionSubrecord(-5136, -3488, 1040, 0, 0, 0, 0x1F00, true)
        };
        var context = new RecordParserContext(new EsmRecordScanResult
        {
            RefrRecords = [orphan]
        });

        var virtualCells = CellLinkageHandler.CreateVirtualCells(existingCells, [orphan], context);

        var virtualCell = Assert.Single(virtualCells);
        Assert.False(virtualCell.IsUnresolvedBucket);
        // USER RULING 2026-09-03: rescue tiles are REAL cells — a virtual one is deleted by the
        // planner, taking the ref this pass exists to save. No EditorId (CK convention); the old
        // "[Virtual x,y <ws>]" label would have been emitted into the plugin.
        Assert.False(virtualCell.IsVirtual);
        Assert.Null(virtualCell.EditorId);
        Assert.Equal(0x10u, virtualCell.WorldspaceFormId);
        Assert.Equal(-2, virtualCell.GridX);
        Assert.Equal(-1, virtualCell.GridY);
        var placed = Assert.Single(virtualCell.PlacedObjects);
        Assert.Equal(0x3000u, placed.FormId);
        Assert.Equal("OffsetCluster", placed.AssignmentSource);
    }

    /// <summary>
    ///     A place within a unit of the origin is a place like any other in an interior the game itself names (New
    ///     Vegas's 0x64C70 stands at 0.74, 0.37, 2.25 of IsolatedCamp04Interior); one never set is no place.
    /// </summary>
    [Theory]
    [InlineData(0.7425f, 0.3659f, true, true)]
    [InlineData(0.7425f, 0.3659f, false, false)]
    [InlineData(0f, 0f, true, false)]
    [InlineData(1.4E-45f, 6.7E-44f, true, false)]
    public void CreateVirtualCells_KeepsAnInteriorsReferenceNearItsOrigin(float x, float y, bool interior, bool kept)
    {
        var cell = new CellRecord { FormId = 0x1000, Flags = interior ? 1u : 0u };
        var refr = new ExtractedRefrRecord
        {
            Header = new DetectedMainRecord("REFR", 0, 0x409, 0x3000, 0x1F00, true),
            BaseFormId = 0x4000,
            Position = new PositionSubrecord(x, y, 2.25f, 0, 0, 0, 0x1F00, true),
            ParentCellFormId = 0x1000,
            ParentCellIsInterior = interior
        };
        var cells = new List<CellRecord> { cell };

        var made = CellLinkageHandler.CreateVirtualCells(cells, [refr],
            new RecordParserContext(new EsmRecordScanResult { RefrRecords = [refr] }));

        uint[] expected = kept ? [0x3000] : [];
        Assert.Equal(expected,
            cells.Concat(made).SelectMany(c => c.PlacedObjects).Select(placed => placed.FormId));
    }

    [Theory]
    [InlineData(null, 0x1000u)]
    [InlineData(0x1000u, 0x1000u)]
    [InlineData(0x2000u, 0x2000u)]
    public void ParseAll_AReferenceAfterACapturedCell_GoesToTheCellItsMemoryNames(uint? named, uint expected)
    {
        // The CELL record at 0x100 is the nearest one before the reference in a dump without groups.
        var scan = new EsmRecordScanResult
        {
            Game = BethesdaGame.FalloutNewVegas,
            RefrRecords =
            [
                new ExtractedRefrRecord
                {
                    Header = new DetectedMainRecord("REFR", 0, 0x400, 0x3000, 0x200, true),
                    BaseFormId = 0x4000,
                    Position = new PositionSubrecord(8200f, 4097f, 30f, 0, 0, 0, 0x210, true),
                    ParentCellFormId = named,
                    ParentCellIsInterior = false
                }
            ]
        };
        scan.MainRecords.Add(new DetectedMainRecord("CELL", 0, 0, 0x1000, 0x100, true));
        scan.MainRecords.Add(new DetectedMainRecord("CELL", 0, 0, 0x2000, 0x9000, true));

        var cells = new RecordParser(scan).ParseAll(cancellationToken: TestContext.Current.CancellationToken).Cells;

        Assert.Equal([expected], cells.Where(c => c.PlacedObjects.Count > 0).Select(c => c.FormId));
    }

    [Fact]
    public void AssignRuntimeCellMapOwners_ResolvesCellPresentOnlyInPCellMapWithNoCandidates()
    {
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x000E456B
                // no worldspace, no grid, no candidates — only present in the pCellMap below
            }
        };
        var runtimeMaps = new Dictionary<uint, RuntimeWorldspaceData>
        {
            [0x10] = new()
            {
                FormId = 0x10,
                Cells =
                [
                    new RuntimeCellMapEntry { CellFormId = 0x000E456B, GridX = 5, GridY = -3, WorldspaceFormId = 0x10 }
                ]
            }
        };

        var assigned = CellLinkageHandler.AssignRuntimeCellMapOwners(cells, runtimeMaps);

        Assert.Equal(1, assigned);
        Assert.Equal(0x10u, cells[0].WorldspaceFormId);
        Assert.Equal("RuntimeCellMap", cells[0].WorldspaceAssignmentSource);
        Assert.Equal(5, cells[0].GridX);
        Assert.Equal(-3, cells[0].GridY);
        Assert.Equal(new uint[] { 0x10 }, cells[0].CandidateWorldspaceFormIds);
    }

    [Fact]
    public void AssignRuntimeCellMapOwners_DoesNotOverrideOwnedSkipsInteriorAndPersistent()
    {
        var cells = new List<CellRecord>
        {
            new() { FormId = 0x1000, WorldspaceFormId = 0x99 }, // already owned
            new() { FormId = 0x1001, Flags = 0x01 }, // interior
            new() { FormId = 0x1002, IsPersistentCell = true }, // persistent
            new() { FormId = 0x1003, GridX = 2, GridY = 2 } // null ws, resolvable
        };
        var runtimeMaps = new Dictionary<uint, RuntimeWorldspaceData>
        {
            [0x10] = new()
            {
                FormId = 0x10,
                Cells =
                [
                    new RuntimeCellMapEntry { CellFormId = 0x1000, GridX = 0, GridY = 0, WorldspaceFormId = 0x10 },
                    new RuntimeCellMapEntry { CellFormId = 0x1001, GridX = 0, GridY = 0, WorldspaceFormId = 0x10 },
                    new RuntimeCellMapEntry { CellFormId = 0x1002, GridX = 0, GridY = 0, WorldspaceFormId = 0x10 },
                    new RuntimeCellMapEntry { CellFormId = 0x1003, GridX = 2, GridY = 2, WorldspaceFormId = 0x10 }
                ]
            }
        };

        var assigned = CellLinkageHandler.AssignRuntimeCellMapOwners(cells, runtimeMaps);

        Assert.Equal(1, assigned);
        Assert.Equal(0x99u, cells[0].WorldspaceFormId); // unchanged
        Assert.Null(cells[1].WorldspaceFormId); // interior skipped
        Assert.Null(cells[2].WorldspaceFormId); // persistent skipped
        Assert.Equal(0x10u, cells[3].WorldspaceFormId); // resolved, grid preserved
        Assert.Equal(2, cells[3].GridX);
    }

    [Fact]
    public void NormalizeStructurallyInteriorCells_ReclassifiesWorldspaceLessGridLessExteriorCell()
    {
        var cells = new List<CellRecord>
        {
            new() { FormId = 0x000E456B, Flags = 0x52 }, // exterior, no ws, no grid → interior
            new()
            {
                FormId = 0x1001, Flags = 0x52, WorldspaceFormId = 0x10, GridX = 1, GridY = 1
            }, // valid exterior → untouched
            new() { FormId = 0x1002, Flags = 0x53 }, // already interior → untouched
            new() { FormId = 0x1003, Flags = 0x52, GridX = 0, GridY = 0 }, // has grid → untouched
            new() { FormId = 0x1004, Flags = 0x52, IsVirtual = true } // virtual → untouched
        };

        var reclassified = CellLinkageHandler.NormalizeStructurallyInteriorCells(cells);

        Assert.Equal(1, reclassified);
        Assert.True(cells[0].IsInterior);
        Assert.Equal(0x53u, cells[0].Flags); // 0x52 | 0x01
        Assert.False(cells[1].IsInterior);
        Assert.True(cells[2].IsInterior);
        Assert.False(cells[3].IsInterior);
        Assert.False(cells[4].IsInterior);
    }

    [Fact]
    public void MergeColocatedVirtualOrphanCells_MovesOrphanRefsIntoNonVirtualKeeper()
    {
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x0010EC42,
                WorldspaceFormId = 0x10,
                GridX = 0,
                GridY = 0,
                IsPersistentCell = true,
                PlacedObjects = [new PlacedReference { FormId = 0x5000 }]
            },
            new()
            {
                FormId = 0xFE800062,
                WorldspaceFormId = 0x10,
                GridX = 0,
                GridY = 0,
                IsVirtual = true,
                PlacedObjects =
                [
                    new PlacedReference { FormId = 0x5000 }, // duplicate — must not be re-added
                    new PlacedReference { FormId = 0x6001 },
                    new PlacedReference { FormId = 0x6002 }
                ]
            },
            new()
            {
                FormId = 0xFE800099,
                WorldspaceFormId = 0x10,
                GridX = 9,
                GridY = 9, // no co-located keeper → left as-is
                IsVirtual = true,
                PlacedObjects = [new PlacedReference { FormId = 0x7000 }]
            }
        };

        var merged = CellLinkageHandler.MergeColocatedVirtualOrphanCells(cells);

        Assert.Equal(2, merged); // 0x6001, 0x6002 (0x5000 deduped)
        var keeper = Assert.Single(cells, c => c.FormId == 0x0010EC42);
        Assert.Equal(3, keeper.PlacedObjects.Count);
        Assert.Contains(keeper.PlacedObjects, p => p.FormId == 0x6001);
        Assert.Contains(keeper.PlacedObjects, p => p.FormId == 0x6002);
        Assert.DoesNotContain(cells, c => c.FormId == 0xFE800062); // consumed virtual cell removed
        Assert.Contains(cells, c => c.FormId == 0xFE800099); // non-co-located virtual cell retained
    }

    [Fact]
    public void MergeColocatedVirtualOrphanCells_DoesNotMergeIntoMasterKeeper()
    {
        // A master cell (e.g. a live worldspace's persistent cell) must NOT receive orphan refs —
        // merging into it corrupts a real game cell and crashes on GridCellArray attach.
        var cells = new List<CellRecord>
        {
            new()
            {
                FormId = 0x0013B310, // master persistent cell (TheStripWorldNew)
                WorldspaceFormId = 0x0013B308,
                GridX = 0,
                GridY = 0,
                IsPersistentCell = true,
                PlacedObjects = []
            },
            new()
            {
                FormId = 0xFE800050,
                WorldspaceFormId = 0x0013B308,
                GridX = 0,
                GridY = 0,
                IsVirtual = true,
                PlacedObjects = [new PlacedReference { FormId = 0x6001 }, new PlacedReference { FormId = 0x6002 }]
            }
        };
        var masterFormIds = new HashSet<uint> { 0x0013B310 };

        var merged = CellLinkageHandler.MergeColocatedVirtualOrphanCells(cells, masterFormIds);

        Assert.Equal(0, merged);
        var master = Assert.Single(cells, c => c.FormId == 0x0013B310);
        Assert.Empty(master.PlacedObjects); // master cell untouched
        Assert.Contains(cells, c => c.FormId == 0xFE800050); // virtual cell left for emission dedup to drop
    }

    private static WorldspaceRecord CreateWorldspace(
        uint formId,
        string editorId,
        short nwX,
        short nwY,
        short seX,
        short seY)
    {
        return new WorldspaceRecord
        {
            FormId = formId,
            EditorId = editorId,
            MapNWCellX = nwX,
            MapNWCellY = nwY,
            MapSECellX = seX,
            MapSECellY = seY
        };
    }
}