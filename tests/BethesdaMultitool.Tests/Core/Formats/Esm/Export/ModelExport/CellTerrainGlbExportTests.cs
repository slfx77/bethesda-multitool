using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.ModelExport;

/// <summary>
///     The cell terrain GLB export shared by <c>world cell --export-glb</c> and the Maps pane's "Export as GLB (cell
///     terrain)": offered only for an exterior, gridded cell with a loaded terrain mesh, and written whole or not at all.
/// </summary>
public sealed class CellTerrainGlbExportTests
{
    /// <summary>Only an exterior cell on the grid with a runtime terrain mesh can be exported.</summary>
    [Fact]
    public void Only_an_exterior_gridded_cell_with_a_mesh_is_offered()
    {
        var mesh = FlatMesh();

        Assert.True(CellTerrainGlbExport.TryGetTerrain(Exterior(3, -2) with { RuntimeTerrainMesh = mesh },
            out var terrain));
        Assert.Same(mesh, terrain.Mesh);
        Assert.Equal((3, -2), (terrain.GridX, terrain.GridY));

        Assert.False(CellTerrainGlbExport.TryGetTerrain(null, out _));
        Assert.False(CellTerrainGlbExport.TryGetTerrain(Exterior(3, -2), out _));
        Assert.False(CellTerrainGlbExport.TryGetTerrain(
            Exterior(3, -2) with { RuntimeTerrainMesh = mesh, Flags = 0x01 }, out _));
        Assert.False(CellTerrainGlbExport.TryGetTerrain(
            new CellRecord { FormId = 0x10, RuntimeTerrainMesh = mesh }, out _));
    }

    /// <summary>The suggested name carries the editor ID, made file-system safe, and the grid square.</summary>
    [Fact]
    public void The_suggested_name_is_the_editor_id_and_grid_square()
    {
        var cell = Exterior(3, -2) with { EditorId = "Good/Springs", RuntimeTerrainMesh = FlatMesh() };
        Assert.True(CellTerrainGlbExport.TryGetTerrain(cell, out var terrain));

        Assert.Equal("Good_Springs_3_-2_terrain.glb", CellTerrainGlbExport.SuggestedFileName(cell, terrain));
        Assert.Equal("cell_3_-2_terrain.glb",
            CellTerrainGlbExport.SuggestedFileName(cell with { EditorId = null }, terrain));
    }

    /// <summary>The export writes a glTF binary at the target, replacing an existing file, and leaves no temporary file.</summary>
    [Fact]
    public async Task The_export_writes_a_glb_and_replaces_the_target_whole()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-cell-terrain-glb-" + Guid.NewGuid().ToString("N"));
        try
        {
            var target = Path.Combine(root, "nested", "cell.glb");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
            Assert.True(CellTerrainGlbExport.TryGetTerrain(Exterior(0, 0) with { RuntimeTerrainMesh = FlatMesh() },
                out var terrain));

            await CellTerrainGlbExport.WriteAsync(terrain, target, TestContext.Current.CancellationToken);

            var bytes = await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
            Assert.Equal("glTF", Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal(new[] { target }, Directory.GetFiles(Path.GetDirectoryName(target)!));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>A cancelled export leaves an existing target exactly as it was.</summary>
    [Fact]
    public async Task A_cancelled_export_leaves_the_existing_file()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-cell-terrain-glb-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var target = Path.Combine(root, "cell.glb");
            await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
            Assert.True(CellTerrainGlbExport.TryGetTerrain(Exterior(0, 0) with { RuntimeTerrainMesh = FlatMesh() },
                out var terrain));
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => CellTerrainGlbExport.WriteAsync(terrain, target, cancelled.Token));

            Assert.Equal("old", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
            Assert.Equal(new[] { target }, Directory.GetFiles(root));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static CellRecord Exterior(int gridX, int gridY) => new()
    {
        FormId = 0x0010B901,
        WorldspaceFormId = 0x0000003C,
        GridX = gridX,
        GridY = gridY
    };

    /// <summary>A complete 33 × 33 grid at 128-unit spacing, flat at height 10.</summary>
    private static RuntimeTerrainMesh FlatMesh()
    {
        var vertices = new float[RuntimeTerrainMesh.VertexCount * 3];
        for (var i = 0; i < RuntimeTerrainMesh.VertexCount; i++)
        {
            vertices[i * 3] = i % RuntimeTerrainMesh.GridSize * 128f;
            vertices[(i * 3) + 1] = i / RuntimeTerrainMesh.GridSize * 128f;
            vertices[(i * 3) + 2] = 10f;
        }

        return new RuntimeTerrainMesh { Vertices = vertices };
    }
}
