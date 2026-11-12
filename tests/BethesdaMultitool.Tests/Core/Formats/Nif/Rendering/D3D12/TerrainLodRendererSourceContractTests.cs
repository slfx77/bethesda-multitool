using System.Text.RegularExpressions;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins the Fallout 76 distant terrain renderer's constant blocks and draw-call choices (FO76-TERRLOD 4.11, T5,
///     revision 2 M4, revision 2a R2-M1).
///     <para>
///         A source-contract test, which the repo treats as a last resort, justified on the stated exception:
///         <c>TerrainLodRenderer12</c> is <c>#if WINDOWS_GUI</c> D3D12 constant-buffer filling and call ordering that
///         the cross-platform test TFM cannot compile or run, and every defect pinned here is silent. Swapping the fold
///         rectangle and the fold parameters, writing the fold rectangle into the unfolded block, choosing the per-run
///         block by the wrong flag or an index slot that ignores the corner flag all compile, and each draws either a
///         whole pit or no fold at all; a geometry bind without its grid bind draws the patch on the previous draw's
///         grid. The fold's own logic (which cells fold, the runs, the corners) is A's headless Core, tested for real.
///     </para>
/// </summary>
public sealed class TerrainLodRendererSourceContractTests
{
    // The lanes of the b2 block, term for term as the near terrain's color pass writes them (TerrainRenderer12).
    private const string LaneTerms =
        "_showTextures?1f:0f,DiffuseUvScale,_showVertexColors?1f:0f," +
        "_textureResolver.LandscapeNormalMappingEnabled?1f:0f);";

    private static string Lane => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "TerrainLodRenderer12.cs");

    private static string Near => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "TerrainRenderer12.cs");

    private static string Render => SourceContract.Extract(
        Lane, "public int Render(Matrix4x4 viewProj", "public void Dispose()");

    [Fact]
    public void ThePerModeBlocksHoldTheLanesThenTheFoldRectangleThenTheFloor()
    {
        // 48 bytes: the near terrain's 16, the fold rectangle at byte 16, the fold parameters at byte 32 (the fold
        // permutation's PerMode, reflected by TerrainLodFoldShaderCompileTests under RUN_SHADER_COMPILE_TESTS).
        Assert.Contains("private const uint PerModeByteSize = 48;", Lane, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(
            Render,
            "TryAllocate(frameIndex, PerModeByteSize, out var foldedAlloc",
            "TryAllocate(frameIndex, PerModeByteSize, out var unfoldedAlloc",
            "var foldParameters = new Vector4(_foldFloor, 0f, 0f, 0f);",
            "var folded = (Vector4*)foldedAlloc.CpuPtr;",
            "folded[0] = lanes;",
            "folded[1] = plan.FoldRectangle;",
            "folded[2] = foldParameters;",
            "var unfolded = (Vector4*)unfoldedAlloc.CpuPtr;",
            "unfolded[0] = lanes;",
            "unfolded[1] = TerrainLodRingPlan.EmptyFoldRectangle;",
            "unfolded[2] = foldParameters;");

        // Near misses: the fold rectangle in the unfolded block (every run folds), or the empty one in the folded block
        // (nothing folds).
        Assert.Equal(1, SourceContract.CountOccurrences(Render, "plan.FoldRectangle"));
        Assert.Equal(1, SourceContract.CountOccurrences(Render, "TerrainLodRingPlan.EmptyFoldRectangle"));
    }

    [Fact]
    public void TheLanesMatchTheNearTerrainsColorPassTermForTerm()
    {
        var lane = Compact(Render);
        Assert.Contains("varlanes=newVector4(" + LaneTerms, lane, StringComparison.Ordinal);
        Assert.Contains("*(Vector4*)perModeAlloc.CpuPtr=newVector4(" + LaneTerms, Compact(Near),
            StringComparison.Ordinal);
    }

    [Fact]
    public void EachRunBindsTheBlockOfItsFoldClassAndTheIndexBufferOfItsDiagonal()
    {
        var render = Render;
        SourceContract.AssertContainsIgnoringWhitespace("var foldedRun = run.Folded ? 1 : 0;", render);
        SourceContract.AssertContainsIgnoringWhitespace(
            "cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv, " +
            "run.Folded ? foldedAlloc.GpuAddress : unfoldedAlloc.GpuAddress);",
            render);
        Assert.Equal(1, SourceContract.CountOccurrences(Lane, "GpuRootSignature12.Slots.PerModeCbv"));

        SourceContract.AssertContainsIgnoringWhitespace(
            "var indexBuffer = IndexBufferSlot(patch.Key.BtdLevel, run.SouthwestNortheast);", render);
        SourceContract.AssertContainsIgnoringWhitespace(
            "cmd.DrawIndexedInstanced((uint)run.Count, 1, (uint)run.Start, 0, 0);", render);

        // The slot honors the diagonal, and each level's two slots hold the buffer of that diagonal (R2-M1).
        SourceContract.AssertContainsIgnoringWhitespace(
            "private static int IndexBufferSlot(int btdLevel, bool southwestNortheast) =>" +
            "(btdLevel - TerrainLodPatchKey.FinestBtdLevel) * 2 + (southwestNortheast ? 1 : 0);",
            Lane);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_indexData[IndexBufferSlot(level, southwestNortheast: false)] =" +
            "TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast: false);",
            Lane);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_indexData[IndexBufferSlot(level, southwestNortheast: true)] =" +
            "TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast: true);",
            Lane);
    }

    [Fact]
    public void EveryGeometryBindAlsoBindsTheGridThroughTheSharedHelper()
    {
        var source = Lane;

        var geometryBinds = Regex.Count(source, @"IASetVertexBuffers\(\s*0\s*,\s*entry\.VertexView");
        var gridBinds = Regex.Count(source, @"BindCellGrid\(\s*cmd\s*,\s*entry\s*\)");

        Assert.Equal(1, geometryBinds);
        Assert.Equal(geometryBinds, gridBinds);
        Assert.Equal(gridBinds, SourceContract.CountOccurrences(source, "TerrainDrawBindings12.BindCellGrid(cmd, entry)"));
        Assert.DoesNotContain("void BindCellGrid(", source, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(
            Render,
            "cmd.IASetVertexBuffers(0, entry.VertexView());",
            "cmd.IASetVertexBuffers(1, entry.BlendWeightView());",
            "TerrainDrawBindings12.BindCellGrid(cmd, entry);",
            "plan.BuildRuns(patch, isFolded, _runs);",
            "cmd.DrawIndexedInstanced(");
    }

    [Fact]
    public void UpdateUploadsBeforeTheDrawnSetAndCountsPendingAfterIt()
    {
        // S1's counter contract (review F4, behavior-drawn): the drawn set sees this frame's uploads, and the capture
        // gate's pending count is the drawn set's, taken after them. Near misses: the drawn set computed before
        // UploadReady (a just-uploaded patch is pending and replaced by fallbacks for one more frame), or pending read
        // before the drawn set's Update (last frame's count).
        var update = SourceContract.Extract(
            Lane, "public void Update(Vector2 cameraXY, float renderDistance", "public int Render(Matrix4x4 viewProj");
        SourceContract.AssertOrderIgnoringWhitespace(
            update,
            "LastStats.NewUploads = UploadReady(plan);",
            "_drawnSet.Update(plan, _resident, _isFailed, isNearResident);",
            "LastStats.TerrainLodPatchesPending = _drawnSet.PendingCount;");
        Assert.Equal(1, SourceContract.CountOccurrences(Lane, "_drawnSet.Update("));
        Assert.Equal(1, SourceContract.CountOccurrences(Lane, "TerrainLodPatchesPending ="));
    }

    [Fact]
    public void RenderFoldsCoveredCellsTheNearTerrainHoldsAgainstThisFramesPlan()
    {
        // The renderer's own fold predicate and plan (final verification V1, V2-1). TerrainLodDrawnSetTests checks A's
        // BuildRuns under this predicate; this pins that the renderer uses it. Near misses: folding on plan.IsCovered
        // alone (a pit over a covered cell the near terrain does not hold), folding against a plan kept from an earlier
        // frame or the drawn set's own Plan, or Update not storing this frame's plan.
        var update = SourceContract.Extract(
            Lane, "public void Update(Vector2 cameraXY, float renderDistance", "public int Render(Matrix4x4 viewProj");
        SourceContract.AssertOrderIgnoringWhitespace(
            update,
            "var plan = TerrainLodRingPlan.Build(",
            "_plan = plan;",
            "_drawnSet.Update(plan, _resident, _isFailed, isNearResident);");
        Assert.Equal(1, SourceContract.CountOccurrences(Lane, "_plan = plan;"));

        var render = Render;
        SourceContract.AssertOrderIgnoringWhitespace(
            render,
            "if (!_loaded || _plan is not { } plan || _drawnSet.Drawn.Count == 0)",
            "bool IsFolded(int x, int y) => plan.IsCovered(x, y) && isCellResident(x, y);",
            "Func<int, int, bool> isFolded = IsFolded;",
            "plan.BuildRuns(patch, isFolded, _runs);");
        Assert.Equal(1, SourceContract.CountOccurrences(Lane, "_plan is not { } plan"));
        Assert.Equal(1, SourceContract.CountOccurrences(Render, "plan.IsCovered("));
        Assert.DoesNotContain("_drawnSet.Plan", Lane, StringComparison.Ordinal);
    }

    private static string Compact(string source)
    {
        return string.Concat(source.Where(character => !char.IsWhiteSpace(character)));
    }
}
