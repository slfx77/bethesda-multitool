using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class DefaultWorldspaceTests
{
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, "WastelandNV", true, 2)]
    [InlineData(BethesdaGame.FalloutNewVegas, "wastelandnv", true, 2)]
    [InlineData(BethesdaGame.FalloutNewVegas, "WastelandNV", false, 0)]
    [InlineData(BethesdaGame.FalloutNewVegas, "TheStripWorldNew", true, 0)]
    [InlineData(BethesdaGame.Skyrim, "WastelandNV", true, 0)]
    public void SelectsThePopulatedMojaveByEditorId(
        BethesdaGame game, string editorId, bool hasCells, int expectedIndex)
    {
        var data = new WorldViewData
        {
            Game = game,
            Worldspaces =
            [
                new WorldspaceRecord { EditorId = "FFEncounterWorld", Cells = [new CellRecord()] },
                new WorldspaceRecord { EditorId = "WastelandNVmini", Cells = [new CellRecord()] },
                new WorldspaceRecord { EditorId = editorId, Cells = hasCells ? [new CellRecord()] : [] }
            ],
            InteriorCells = [],
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = FormIdResolver.Empty,
            MapMarkers = [],
            MarkersByWorldspace = [],
            AllCells = [],
            CellByFormId = [],
            PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = []
        };

        Assert.Equal(expectedIndex, data.DefaultWorldspaceIndex);
    }
}
