using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class WaterAppearanceSelectionResolverTests
{
    [Fact]
    public void Resolve_RetainedCellXcwtWinsOverWorldspaceNam2()
    {
        var cellWater = Water(0x100, "CellWater");
        var worldWater = Water(0x200, "WorldWater");
        var cell = new CellRecord { FormId = 0x10, WaterFormId = cellWater.FormId };
        var worldspace = new WorldspaceRecord
        {
            FormId = 0x20,
            WaterFormId = worldWater.FormId
        };

        var result = WaterAppearanceSelectionResolver.Resolve(
            cell, worldspace, Index(cellWater, worldWater));

        Assert.Same(cellWater, result.Water);
        Assert.Equal(cellWater.FormId, result.WaterFormId);
        Assert.Equal(WaterAppearanceSelectionSource.CellXcwt, result.Source);
        Assert.Equal("cell-xcwt", result.SourceTelemetry);
        Assert.Equal(cell.FormId, result.CellFormId);
        Assert.Equal(worldspace.FormId, result.WorldspaceFormId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(0x999u)]
    public void Resolve_MissingZeroOrUnresolvedCellXcwtFallsBackToWorldspaceNam2(uint? cellWaterFormId)
    {
        var worldWater = Water(0x200, "WorldWater");
        var cell = new CellRecord { FormId = 0x10, WaterFormId = cellWaterFormId };
        var worldspace = new WorldspaceRecord
        {
            FormId = 0x20,
            WaterFormId = worldWater.FormId
        };

        var result = WaterAppearanceSelectionResolver.Resolve(
            cell, worldspace, Index(worldWater));

        Assert.Same(worldWater, result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.WorldspaceNam2, result.Source);
        Assert.Equal("worldspace-nam2", result.SourceTelemetry);
    }

    [Fact]
    public void Resolve_NoRetainedCellOrWorldspaceWaterIsUnavailable()
    {
        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = 0x100 },
            new WorldspaceRecord { FormId = 0x20, WaterFormId = 0x200 },
            new Dictionary<uint, WaterRecord>());

        Assert.Null(result.Water);
        Assert.Null(result.WaterFormId);
        Assert.Equal(WaterAppearanceSelectionSource.Unavailable, result.Source);
        Assert.Equal("unavailable", result.SourceTelemetry);
    }

    /// <summary>
    ///     Interiors have no worldspace, so an interior with no XCWT used to resolve to nothing and the
    ///     renderer substituted the FNV exterior-lake preset — blue-lake tints and the NVCleanWater
    ///     surface defaults, in a cistern. ~46% of the watery FNV interiors sampled carry no XCWT.
    /// </summary>
    [Fact]
    public void Resolve_XcwtLessFnvInteriorFallsBackToDefaultInteriorWater()
    {
        var interiorDefault = Water(0x0000421E, "DefaultInteriorWater");
        var exteriorDefault = Water(0x00000018, "DefaultWater");

        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = null },
            null,
            Index(interiorDefault, exteriorDefault),
            BethesdaGame.FalloutNewVegas,
            true);

        Assert.Same(interiorDefault, result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.EngineDefault, result.Source);
        Assert.Equal("engine-default", result.SourceTelemetry);
    }

    [Fact]
    public void Resolve_XcwtLessFnvExteriorFallsBackToDefaultWater()
    {
        var interiorDefault = Water(0x0000421E, "DefaultInteriorWater");
        var exteriorDefault = Water(0x00000018, "DefaultWater");

        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = null },
            null,
            Index(interiorDefault, exteriorDefault),
            BethesdaGame.FalloutNewVegas);

        Assert.Same(exteriorDefault, result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.EngineDefault, result.Source);
    }

    /// <summary>The engine-default tier must never outrank authored data.</summary>
    [Fact]
    public void Resolve_AuthoredXcwtStillWinsOverTheEngineDefault()
    {
        var cellWater = Water(0x100, "1ECisternWater");
        var interiorDefault = Water(0x0000421E, "DefaultInteriorWater");

        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = cellWater.FormId },
            null,
            Index(cellWater, interiorDefault),
            BethesdaGame.FalloutNewVegas,
            true);

        Assert.Same(cellWater, result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.CellXcwt, result.Source);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void OblivionUsesOnlyTheNumericDefaultInEitherCellContext(bool recordInterior, bool selectedInterior)
    {
        var retained = Water(0x18, "Renamed");
        var cell = new CellRecord { FormId = 1, Flags = recordInterior ? 1u : 0u };
        var world = new WorldspaceRecord { FormId = 2, WaterFormId = 0x300 };
        var worldWater = Water(0x300, "WorldWater");
        var waters = Index(retained, Water(0x421E, "DefaultInteriorWater"), Water(0x1018, "DefaultWater"), worldWater);
        var result = WaterAppearanceSelectionResolver.Resolve(cell, world, waters, BethesdaGame.Oblivion, selectedInterior);
        var interior = selectedInterior || recordInterior;
        Assert.Same(interior ? retained : worldWater, result.Water);
        Assert.Equal(interior ? WaterAppearanceSelectionSource.EngineDefault : WaterAppearanceSelectionSource.WorldspaceNam2,
            result.Source);

        var fallback = WaterAppearanceSelectionResolver.Resolve(cell, null, waters, BethesdaGame.Oblivion, selectedInterior);
        Assert.Same(retained, fallback.Water);
        var explicitWater = WaterAppearanceSelectionResolver.Resolve(cell with { WaterFormId = 0x300 }, null, waters,
            BethesdaGame.Oblivion, selectedInterior);
        Assert.Same(worldWater, explicitWater.Water);
        Assert.Equal(WaterAppearanceSelectionSource.CellXcwt, explicitWater.Source);
    }

    [Fact]
    public void OblivionCreatesTheSeededWaterWhenTheTypedFormIsMissing()
    {
        var result = WaterAppearanceSelectionResolver.Resolve(null, null, Index(Water(0x1018, "DefaultWater")),
            BethesdaGame.Oblivion);
        var water = Assert.IsType<WaterRecord>(result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.EngineDefault, result.Source);
        Assert.Equal(0x18u, water.FormId);
        Assert.Equal((byte)75, water.Opacity);
        Assert.Equal(@"Water\water00.dds", water.SurfaceTexture);
        var appearance = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water));
        Assert.Equal(((byte)0, (byte)128, (byte)128), appearance.Shallow);
        Assert.Equal(((byte)0, (byte)0, (byte)25), appearance.Deep);
    }

    [Theory]
    [InlineData("root", 0x300u, "inherited")]
    [InlineData("empty", 0x18u, "inherited")]
    [InlineData("missing", 0x18u, "missing-parent")]
    [InlineData("cycle", 0x18u, "parent-cycle")]
    public void OblivionExteriorUsesOnlyTheRootWaterEvenWithLocalNam2(string scenario, uint expected, string status)
    {
        var child = new WorldspaceRecord { FormId = 1, WaterFormId = 0x100, ParentWorldspaceFormId = 2,
            DefaultWaterHeight = 55 };
        var parent = new WorldspaceRecord { FormId = 2, WaterFormId = 0x200, ParentWorldspaceFormId = 3 };
        var root = new WorldspaceRecord { FormId = 3, WaterFormId = scenario == "empty" ? null : 0x300u,
            ParentWorldspaceFormId = scenario == "cycle" ? 1u : null };
        var catalog = WorldWaterCatalog.Create(scenario == "missing" ? [child, parent] : [child, parent, root],
            BethesdaGame.Oblivion);
        var waters = Index(Water(0x18, "Renamed"), Water(0x100, "Local"), Water(0x200, "Parent"), Water(0x300, "Root"));
        var result = WaterAppearanceSelectionResolver.Resolve(null, child, waters, BethesdaGame.Oblivion,
            worldWaterCatalog: catalog);
        Assert.Equal(expected, result.WaterFormId);
        Assert.Equal(status, catalog.Get(1).Status);
        Assert.Equal(55f, catalog.Get(1).Height);
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Unknown)]
    public void Resolve_UnqualifiedGamesDoNotAcquireTheFalloutInteriorDefault(BethesdaGame game)
    {
        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = null },
            null,
            Index(Water(0x0000421E, "DefaultInteriorWater"), Water(0x00000018, "DefaultWater")),
            game,
            true);

        Assert.Null(result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.Unavailable, result.Source);
    }

    /// <summary>Renumbered data still resolves, because the EditorID is searched too.</summary>
    [Fact]
    public void Resolve_EngineDefaultIsFoundByEditorIdWhenTheFormIdWasRenumbered()
    {
        var renumbered = Water(0x0B00421E, "DefaultInteriorWater");

        var result = WaterAppearanceSelectionResolver.Resolve(
            new CellRecord { FormId = 0x10, WaterFormId = null },
            null,
            Index(renumbered),
            BethesdaGame.Fallout3,
            true);

        Assert.Same(renumbered, result.Water);
        Assert.Equal(WaterAppearanceSelectionSource.EngineDefault, result.Source);
    }

    private static WaterRecord Water(uint formId, string editorId)
    {
        return new WaterRecord { FormId = formId, EditorId = editorId };
    }

    private static Dictionary<uint, WaterRecord> Index(params WaterRecord[] waters)
    {
        return waters.ToDictionary(water => water.FormId);
    }
}