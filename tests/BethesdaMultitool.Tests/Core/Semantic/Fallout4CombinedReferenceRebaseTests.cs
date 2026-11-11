using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     A Fallout 4 cell's XCRI references (<see cref="CellRecord.CombinedReferenceFormIds" />) are stored file-local,
///     as its REFR FormIDs are, so a Load Order rebase must map each element with the function that maps the REFRs
///     (X8 of the precombined design: the storage Measured, the engine's mapping Inferred); otherwise the bake looks
///     up a rebased REFR in a list of unrebased FormIDs and hides nothing. The two mesh-key arrays are not FormIDs and
///     must never be remapped. The path under test is the one a Fallout 4 Load Order takes:
///     <see cref="Tes4LoadOrderFormIdMapper.Namespaced" /> (which calls <c>RecordCollectionFormIdRebaser.Rebase</c>),
///     then <see cref="RecordCollection.MergeWith" />.
/// </summary>
public sealed class Fallout4CombinedReferenceRebaseTests
{
    private const uint DlcCellFormId = 0x01000801;
    private const uint DlcReferenceFormId = 0x01000A01;
    private const uint DlcMeshKey = 0x40000001;

    // Six plugins with no primary: DLCCoast.esm takes slot 5, so its own records move 0x01xxxxxx -> 0x05xxxxxx and
    // its references to Fallout4.esm (local index 0) stay at slot 0.
    private static readonly string[] LoadOrder =
    [
        "Fallout4.esm",
        "DLCRobot.esm",
        "DLCworkshop01.esm",
        "DLCworkshop02.esm",
        "DLCworkshop03.esm",
        "DLCCoast.esm"
    ];

    [Fact]
    public void Rebase_MapsXcriReferencesLikeTheirRefs()
    {
        var mapper = CreateMapper();
        var coast = new RecordCollection
        {
            Cells =
            [
                new CellRecord
                {
                    FormId = DlcCellFormId,
                    PlacedObjects = [new PlacedReference { FormId = DlcReferenceFormId, BaseFormId = 0x0001F000 }],
                    CombinedMeshKeys = [DlcMeshKey],
                    CombinedReferenceFormIds = [DlcReferenceFormId],
                    CombinedReferenceMeshKeys = [DlcMeshKey],
                    CombinedObjectDefiningPlugin = "DLCCoast.esm"
                }
            ]
        };

        var rebased = mapper.Namespaced(coast, "DLCCoast.esm");

        Assert.NotSame(coast, rebased);
        var cell = Assert.Single(rebased.Cells);
        Assert.Equal(0x05000801u, cell.FormId);
        var reference = Assert.Single(cell.PlacedObjects);
        Assert.Equal(0x05000A01u, reference.FormId);
        Assert.Equal(0x0001F000u, reference.BaseFormId); // a Fallout4.esm base stays at slot 0
        // The XCRI reference is mapped exactly as the REFR it names, so the bake's lookup by the REFR's FormID hits.
        Assert.Equal([0x05000A01u], cell.CombinedReferenceFormIds);
        Assert.Equal(reference.FormId, cell.CombinedReferenceFormIds![0]);
        // The mesh keys carry flag bits, not a file index: a FormID mapping would have read 0x40 as index 0x40
        // (past the master count, so "own record") and written 0x05000001.
        Assert.Equal([DlcMeshKey], cell.CombinedMeshKeys);
        Assert.Equal([DlcMeshKey], cell.CombinedReferenceMeshKeys);
        // The defining plugin is a parse-time string: the rebase does not touch it (R7, PR-12).
        Assert.Equal("DLCCoast.esm", cell.CombinedObjectDefiningPlugin);

        // The source collection is not changed in place.
        Assert.Equal([DlcReferenceFormId], coast.Cells[0].CombinedReferenceFormIds);
    }

    [Fact]
    public void Rebase_MapsOnlyTheRegisteredArray()
    {
        // Near miss of the test above: an unregistered uint[] of the same shape passes through unmapped. Here the
        // REFR's FormID sits in the reference-key array, which is not registered, and it stays 0x01000A01: had
        // CombinedReferenceFormIds been left unregistered, the REFR (0x05000A01) would not be found in its own
        // cell's list and would never be hidden.
        Assert.True(EsmFormIdPropertyRegistry.IsFormIdProperty(nameof(CellRecord.CombinedReferenceFormIds)));
        Assert.False(EsmFormIdPropertyRegistry.IsFormIdProperty(nameof(CellRecord.CombinedMeshKeys)));
        Assert.False(EsmFormIdPropertyRegistry.IsFormIdProperty(nameof(CellRecord.CombinedReferenceMeshKeys)));

        var mapper = CreateMapper();
        var coast = new RecordCollection
        {
            Cells =
            [
                new CellRecord
                {
                    FormId = DlcCellFormId,
                    PlacedObjects = [new PlacedReference { FormId = DlcReferenceFormId }],
                    CombinedMeshKeys = [DlcMeshKey],
                    CombinedReferenceFormIds = [DlcReferenceFormId],
                    CombinedReferenceMeshKeys = [DlcReferenceFormId]
                }
            ]
        };

        var cell = Assert.Single(mapper.Namespaced(coast, "DLCCoast.esm").Cells);

        Assert.Equal(0x05000A01u, Assert.Single(cell.PlacedObjects).FormId);
        Assert.Equal([0x05000A01u], cell.CombinedReferenceFormIds);
        Assert.Equal([DlcReferenceFormId], cell.CombinedReferenceMeshKeys);
        Assert.DoesNotContain(Assert.Single(cell.PlacedObjects).FormId, cell.CombinedReferenceMeshKeys!);
    }

    [Fact]
    public void MergeWith_KeepsTheWinningOverridesArrays()
    {
        var mapper = CreateMapper();
        const uint commonwealthCell = 0x0000FEC0;
        var fallout4 = new RecordCollection
        {
            Cells =
            [
                new CellRecord
                {
                    FormId = commonwealthCell,
                    PlacedObjects = [new PlacedReference { FormId = 0x0001A001 }],
                    CombinedMeshKeys = [0x00000001],
                    CombinedReferenceFormIds = [0x0001A001],
                    CombinedReferenceMeshKeys = [0x00000001],
                    CombinedObjectDefiningPlugin = "Fallout4.esm"
                },
                new CellRecord
                {
                    FormId = 0x0000FEC1,
                    CombinedMeshKeys = [0x00000002],
                    CombinedReferenceFormIds = [0x0001A002],
                    CombinedReferenceMeshKeys = [0x00000002],
                    CombinedObjectDefiningPlugin = "Fallout4.esm"
                }
            ]
        };
        var coast = new RecordCollection
        {
            Cells =
            [
                // The DLC re-ships the Commonwealth cell's header with a new precombine (local index 0 = its master).
                new CellRecord
                {
                    FormId = commonwealthCell,
                    PlacedObjects = [new PlacedReference { FormId = 0x01000B01 }],
                    CombinedMeshKeys = [0x40000002],
                    CombinedReferenceFormIds = [0x0001A001, 0x01000B01],
                    CombinedReferenceMeshKeys = [0x40000002, 0x40000002],
                    CombinedObjectDefiningPlugin = "Fallout4.esm"
                },
                // ... and a header override of the second cell without XCRI.
                new CellRecord { FormId = 0x0000FEC1 }
            ]
        };

        // Fallout4.esm sits at its own slot with no masters: its rebase is the identity.
        var baseRecords = mapper.Namespaced(fallout4, "Fallout4.esm");
        Assert.Same(fallout4, baseRecords);
        var merged = baseRecords.MergeWith(mapper.Namespaced(coast, "DLCCoast.esm"));

        var overridden = Assert.Single(merged.Cells, c => c.FormId == commonwealthCell);
        // The winning override's arrays, rebased: its own REFR moves to slot 5, the master's stays at 0.
        Assert.Equal([0x40000002u], overridden.CombinedMeshKeys);
        Assert.Equal([0x0001A001u, 0x05000B01u], overridden.CombinedReferenceFormIds);
        Assert.Equal([0x40000002u, 0x40000002u], overridden.CombinedReferenceMeshKeys);
        Assert.Equal("Fallout4.esm", overridden.CombinedObjectDefiningPlugin);
        // Both REFRs are in the merged cell, and each is named by the merged list.
        Assert.Equal([0x0001A001u, 0x05000B01u], overridden.PlacedObjects.Select(r => r.FormId).Order().ToArray());
        Assert.All(overridden.PlacedObjects, r => Assert.Contains(r.FormId, overridden.CombinedReferenceFormIds!));

        // SA-3: the winning record's XCRI is used as stored, so a winner without XCRI leaves the cell without one
        // (the base's arrays do not fill in).
        var withoutXcri = Assert.Single(merged.Cells, c => c.FormId == 0x0000FEC1);
        Assert.Null(withoutXcri.CombinedMeshKeys);
        Assert.Null(withoutXcri.CombinedReferenceFormIds);
        Assert.Null(withoutXcri.CombinedReferenceMeshKeys);
        Assert.Null(withoutXcri.CombinedObjectDefiningPlugin);
    }

    private static Tes4LoadOrderFormIdMapper CreateMapper()
    {
        var mapper = Tes4LoadOrderFormIdMapper.TryCreate(LoadOrder, mastersReader: path =>
            Path.GetFileName(path).Equals("Fallout4.esm", StringComparison.OrdinalIgnoreCase)
                ? []
                : ["Fallout4.esm"]);
        return mapper ?? throw new InvalidOperationException("Six plugins must give a mapper.");
    }
}
