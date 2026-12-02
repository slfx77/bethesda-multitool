using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Source contracts for Morrowind's exterior sea in the Windows-only renderer, its shader and the 3D host (App code
///     is not compiled in this target): the sea is drawn and probed everywhere in the exterior, the shader samples the
///     game's lattice, and without a frame or lattice nothing is drawn rather than a stand-in colour (map-3.md
///     section 4).
/// </summary>
public sealed class MorrowindSeaSourceContractTests
{
    [Fact]
    public void TheSeaAnswersEveryHeightProbeInTheExterior()
    {
        var renderer = ReadRenderer();

        var pointProbe = SourceContract.Extract(renderer, "public bool TryGetWaterHeightAt(",
            "public bool TryGetDominantVisibleWaterPlaneHeight(");
        SourceContract.AssertOrder(pointProbe,
            "if (_exteriorSea is { } sea)",
            "height = MathF.Max(height, sea.Height);",
            "found = true;",
            "if (!found) height = 0f;");

        var mirror = SourceContract.Extract(renderer, "public bool TryGetDominantVisibleWaterPlaneHeight(",
            "public void SetAppearance(");
        SourceContract.AssertOrder(mirror,
            "if (_exteriorSea is { } sea)",
            "return sea.Height < cameraZ;",
            "var radiusCells = cylinder.Radius / _waterGridCellSize;");

        // The partition helper counts the sea through the same gather the draw uses.
        var gather = SourceContract.Extract(renderer, "private int GatherVisibleWater(",
            "private int GatherVisibleNifPlanes(");
        SourceContract.AssertOrder(gather,
            "_spatialIndex.QueryWaterCellsInRadius(",
            "_exteriorSea?.AppendVisible(cylinder.Position, cylinder.Radius, _visibleWaterScratch);",
            "return _visibleWaterScratch.Count;");
        Assert.Equal(1, SourceContract.CountOccurrences(gather, "return _visibleWaterScratch.Count;"));
        Assert.Contains("_visibleWaterScratch.Count + GatherVisibleNifPlanes(cylinder) > 0", renderer,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EveryLoadStartsWithoutTheSeaAndOnlyTheMorrowindBindingGivesItBack()
    {
        var renderer = ReadRenderer();

        SourceContract.AssertOrder(SourceContract.Extract(renderer, "public void SetGame(",
                "public void SetLegacyAnimatedFrames("),
            "_waterProfile = WaterProfile.ForGame(game);", "_morrowindLattice = null;", "_exteriorSea = null;");
        SourceContract.AssertOrder(renderer,
            "_waterCells.Clear();", "_exteriorSea = null;", "RebuildWaterHeightLookup();");
        var binding = SourceContract.Extract(renderer, "internal void SetMorrowindWater(",
            "private void RebuildWaterHeightLookup()");
        SourceContract.AssertOrder(binding,
            "_waterHeightRevision = checked(_waterHeightRevision + 1);",
            "_waterProfile = WaterProfile.ForMorrowind(settings);",
            "_morrowindLattice = lattice;",
            "new MorrowindExteriorSea(lattice, sea)",
            "Log.Warn(");
    }

    [Fact]
    public void NoFrameOrLatticeDrawsNothingAndTheShaderHasNoStandInColour()
    {
        // MW-WAT-TILE and the invented uShallow fallback: the surface is the frame on the game's lattice, sampled at
        // (world xy - origin) / period, never worldXY / 819 and never the profile's default tint.
        var render = SourceContract.Extract(ReadRenderer(), "private int RenderCore(",
            "private static string DescribeTechnique(");
        SourceContract.AssertOrder(render,
            "if (_waterCells.Count == 0 && _nifWaterPlanes.Count == 0 && _exteriorSea is null) return 0;",
            "_waterProfile.ShaderVariant == WaterShaderVariant.MorrowindWater &&",
            "MorrowindExteriorSea.NoFramesReason;",
            "return 0;",
            "var started = StartTiming();",
            "MorrowindExteriorSea.ShaderLattice(lattice, cylinder.Position,",
            "isPerspectiveProjection && _exteriorSea is not null)",
            "Layer1 = layer1,");

        var shader = SourceContract.ReadShaderSource("water_morrowind.frag.hlsl");
        var surface = shader[shader.IndexOf("// ==== Morrowind's plain sea", StringComparison.Ordinal)..];
        SourceContract.AssertOrder(surface,
            "if (noiseIndex == 0xFFFFFFFFu)", "discard;",
            "float mwPeriod = max(uLayer1.z, 1.0);",
            "float2 mwUv = (input.vWorldPos.xy - uLayer1.xy) / mwPeriod;");
        Assert.DoesNotContain("uShallow", surface, StringComparison.Ordinal);
        Assert.DoesNotContain("uNoiseParams.y", surface, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHostGivesTheSeaToTheMorrowindExteriorOnlyAfterLoadData()
    {
        var cells = SourceContract.ReadAppSource("WorldView3DControl.Cells.cs");

        SourceContract.AssertOrder(
            SourceContract.Extract(cells, "private void TryBuildCellGrid(bool bindPreparedExterior)",
                "private void LoadDistantTerrain("),
            "var activeWorldspace = CurrentSelectedExteriorWorldspace();",
            "_water?.LoadData(_cellGridLookup, defaultWaterHeight, _spatialIndex, appearance, normalIndices);",
            "BindMorrowindWater(activeWorldspace);");
        SourceContract.AssertOrder(
            SourceContract.Extract(cells, "private void BuildInteriorCellGrid(CellRecord interior)",
                "private (float zMin, float zMax)? ComputeGridZExtent("),
            "_water?.LoadData(",
            "BindMorrowindWater(exteriorWorld: null);");
        SourceContract.AssertOrder(
            SourceContract.Extract(cells, "private void BindMorrowindWater(",
                "private uint?[]? ResolveWaterNormalIndices("),
            "data is not { Game: BethesdaGame.Morrowind }",
            "data.MorrowindWater is not { } settings",
            "MorrowindExteriorSea.TryCreateLattice(settings,",
            "TryGetStoredWidth(LegacyWaterAnimation.FramePath(0))",
            "_water.SetMorrowindWater(settings, lattice,",
            "data.WaterCatalog.Get(exteriorWorld.FormId).SeaHeight");
    }

    private static string ReadRenderer() => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "WaterRenderer12.cs");
}
