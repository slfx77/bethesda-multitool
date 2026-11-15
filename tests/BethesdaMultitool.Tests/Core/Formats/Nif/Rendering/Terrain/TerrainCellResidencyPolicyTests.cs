using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Pins the terrain byte-budget plan. Expected values are computed here from the vertex/blend
///     stream formats and the arena's 16-byte sub-region rule — never by calling the policy, which
///     would make the assertions agree with any behaviour the policy happened to have.
///     <para>
///         These values have now changed four times, for the same reason each time — the policy
///         predicts what the renderer charges, so it moves whenever the renderer's allocation or
///         either stream's format does. A 33-grid cell was 262,144 bytes under per-cell committed
///         buffers, 148,112 once those became arena sub-allocations, 91,488 once the vertex narrowed
///         from the shared 72-byte GpuVertex to a 20-byte TerrainVertex, 82,768 once world X/Y left
///         the vertex for the shader, and 47,920 once the blend weights became UNORM16 — 5.5× less
///         than where this started. A predictor left behind at any of those would keep the planned
///         budget above real residency, and the byte bound would never evict a cell while still
///         logging a healthy-looking budget.
///     </para>
/// </summary>
public sealed class TerrainCellResidencyPolicyTests
{
    /// <summary>Shadow protection follows the original world-grid cell, never its canvas-Y mirror.</summary>
    /// <param name="gy">An asymmetric positive or negative world-grid Y coordinate.</param>
    [Theory]
    [InlineData(10)]
    [InlineData(-11)]
    public void ShadowPinsUseWorldYAndRejectTheMirroredCell(int gy)
    {
        var size = WorldGridConstants.CellSize;
        var footprint = new VisibilityCylinder(new Vector3(3.5f * size, (gy + 0.5f) * size, 100f), 1f);
        Assert.True(TerrainCellResidencyPolicy.IsShadowPinned(footprint, 3, gy));
        Assert.False(TerrainCellResidencyPolicy.IsShadowPinned(footprint, 3, -gy - 1));
        Assert.False(TerrainCellResidencyPolicy.IsShadowPinned(footprint, 4, gy));
        Assert.False(TerrainCellResidencyPolicy.IsShadowPinned(null, 3, gy));
    }

    // One arena sub-allocation per cell: align16(verts × 12) + verts × 32, whole range align16.
    private const long Cell33 = 47_920; // 1089 verts: 13,068→13,072 + 34,848
    private const long Cell65 = 185_904; // 4225 verts: 50,700→50,704 + 135,200
    private const long Cell129 = 732_208; // 16,641 verts: 199,692→199,696 + 532,512

    [Theory]
    [InlineData(33, Cell33)]
    [InlineData(65, Cell65)]
    [InlineData(129, Cell129)]
    public void EstimateCellGpuBytes_charges_one_arena_suballocation_for_both_streams(
        int gridSize, long expected)
    {
        Assert.Equal(expected, TerrainCellResidencyPolicy.EstimateCellGpuBytes(gridSize));
    }

    [Fact]
    public void EstimateCellGpuBytes_is_far_below_the_old_committed_buffer_charge()
    {
        // Guards the regression direction that matters: if this ever climbs back toward the
        // committed-buffer figure, the predictor has drifted away from the arena and the bound is
        // inert. 33-grid committed cost was 4 × 64 KiB = 262,144, and the shared-GpuVertex arena
        // charge was 148,112.
        Assert.True(TerrainCellResidencyPolicy.EstimateCellGpuBytes(33) < 148_112 * 0.35);
    }

    [Fact]
    public void A_degenerate_grid_costs_nothing()
    {
        Assert.Equal(0, TerrainCellResidencyPolicy.EstimateCellGpuBytes(0));
        Assert.Equal(0, TerrainCellResidencyPolicy.EstimateCellGpuBytes(-33));
    }

    [Theory]
    [InlineData(0, 1L)] // the camera's own cell
    [InlineData(1, 9L)]
    [InlineData(10, 441L)]
    [InlineData(-5, 1L)] // negative radius clamps to the single cell, never to a negative area
    public void MinimumResidentCells_is_the_square_ring(int retainRadius, long expected)
    {
        Assert.Equal(expected, TerrainCellResidencyPolicy.MinimumResidentCells(retainRadius));
    }

    [Fact]
    public void An_unknown_vram_budget_means_no_bound_rather_than_evict_everything()
    {
        // WARP / iGPU / a failed IDXGIAdapter3 query all surface as a non-positive local budget.
        // Returning a tiny budget there would blank terrain on exactly the machines least able to
        // afford rebuild churn, so 0 must mean "apply no byte bound".
        Assert.Equal(0, TerrainCellResidencyPolicy.PlanBudgetBytes(0, 33, 5_000, 10));
        Assert.Equal(0, TerrainCellResidencyPolicy.PlanBudgetBytes(-1, 33, 5_000, 10));
        Assert.Equal(0, TerrainCellResidencyPolicy.PlanBudgetBytes(8L << 30, 33, 0, 10));
    }

    [Fact]
    public void The_plan_is_the_vram_share_when_it_sits_between_the_floor_and_the_worldspace()
    {
        // 8 GiB × 0.35 = 3,006,477,107 B, against a 129-grid Appalachia-sized worldspace: floor
        // 441 × 732,208 = 308 MiB, whole worldspace 41,219 × 732,208 = 28.1 GiB.
        //
        // This scenario used the 33 grid until the blend weights narrowed, at which point the whole
        // 41,219-cell worldspace came to 1.84 GiB — BELOW the 8 GiB adapter's share, so the plan is
        // clamped by the worldspace and the "share wins" case no longer exists there. That is the
        // program's goal showing up as a broken test premise: a Fallout-family worldspace now fits
        // entirely in a mid-range card's terrain budget. The premise assertion below is what caught
        // it rather than the test silently asserting the wrong branch.
        const long budget = 8L << 30;
        var expected = (long)(budget * TerrainCellResidencyPolicy.TerrainShare);
        Assert.True(expected > 441L * Cell129 && expected < 41_219L * Cell129, "scenario premise broken");

        Assert.Equal(expected, TerrainCellResidencyPolicy.PlanBudgetBytes(budget, 129, 41_219, 10));
    }

    [Fact]
    public void The_floor_wins_over_a_small_vram_share()
    {
        // 441 retained 129-grid cells cost 441 × 732,208 = 308 MiB. A 512 MiB adapter's 35% share
        // is 179 MiB — below it. Planning the share would guarantee the sweep evicted visible
        // terrain the instant a new cell was built, which is the flicker the floor exists to stop.
        // (A 1 GiB adapter used to lose this race; after the format shrink its share clears the
        // floor, so the case now needs the weakest hardware we still intend to run on.)
        var floor = 441L * Cell129;

        var plan = TerrainCellResidencyPolicy.PlanBudgetBytes(512L << 20, 129, 41_219, 10);

        Assert.Equal(floor, plan);
        Assert.True(plan > (long)((512L << 20) * TerrainCellResidencyPolicy.TerrainShare));
    }

    [Fact]
    public void The_plan_never_exceeds_the_whole_worldspace()
    {
        // A 24 GiB adapter against a 200-cell interior-ish worldspace: no point reserving more
        // than every cell it has.
        const int cells = 200;

        Assert.Equal(cells * Cell33, TerrainCellResidencyPolicy.PlanBudgetBytes(24L << 30, 33, cells, 10));
    }

    [Fact]
    public void A_worldspace_smaller_than_the_retain_ring_floors_at_its_own_cell_count()
    {
        // 9 cells with a radius-10 ring: the floor must not claim 441 cells' worth of budget for a
        // worldspace that only has 9 (which would also push the plan above the whole worldspace).
        var plan = TerrainCellResidencyPolicy.PlanBudgetBytes(1L << 20, 33, 9, 10);

        Assert.Equal(9L * Cell33, plan);
    }

    [Fact]
    public void The_plan_grows_monotonically_with_available_vram()
    {
        var previous = 0L;
        foreach (var gib in new[] { 1, 2, 4, 8, 12, 16, 24 })
        {
            var plan = TerrainCellResidencyPolicy.PlanBudgetBytes((long)gib << 30, 129, 41_219, 10);
            Assert.True(plan >= previous, $"plan shrank at {gib} GiB: {plan} < {previous}");
            previous = plan;
        }
    }

    [Fact]
    public void The_backstop_headroom_sits_above_the_plan_but_stays_bounded()
    {
        // The LRU cascade is the backstop behind the distance sweep; it must not fire first (>1)
        // and must not be so loose it stops bounding anything.
        Assert.True(TerrainCellResidencyPolicy.BackstopHeadroom > 1.0);
        Assert.True(TerrainCellResidencyPolicy.BackstopHeadroom <= 1.5);

        // Terrain must claim a real share but leave room for reference geometry, textures, shadow
        // cascades and render targets. (Asserting `share is > 0 and < 1` on a const the compiler can
        // fold is a tautology — CS8793 — so bound it where the value actually has to live.)
        Assert.InRange(TerrainCellResidencyPolicy.TerrainShare, 0.15, 0.60);
    }
}