using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     What the world view's placement list holds for a placed Morrowind actor when no actor catalog is open: a
///     creature by the one model its record names, at the product of the record's scale and the reference's
///     (Morrowind.exe 0x4c6915), and no person, whose body parts nothing composes there. The plugins go through the
///     real loader and the list through the real cache.
/// </summary>
public sealed class MorrowindPlacedActorTests
{
    private const string Id = "mudcrab";
    private const string Model = @"r\mudcrab.nif";

    /// <summary>
    ///     Near misses: no entry (the cache skips every ACRE), the reference's scale alone (2), the record's alone
    ///     (1.5), and a stored <see cref="PlacedReference.Scale" /> changed to the product.
    /// </summary>
    [Fact]
    public async Task ACreatureDrawsItsOwnModelAtTheProductOfBothScales()
    {
        var (records, _) = await LoadAsync(
            Record("CREA", ("NAME", Z(Id)), ("MODL", Z(Model)), ("XSCL", F32(1.5f))), CellPlacingAt(Id, 2f));

        var placed = Assert.Single(records.Cells.SelectMany(static cell => cell.PlacedObjects));
        var drawn = Assert.Single(Drawn(records));

        Assert.Equal((2f, 1.5f, 3f), (placed.Scale, placed.BaseScale, placed.DrawnScale));
        Assert.Equal((placed.FormId, placed.BaseFormId, Model), (drawn.FormId, drawn.BaseFormId, drawn.ModelPath));
        Assert.Equal(3f, Vector3.TransformNormal(Vector3.UnitX, drawn.WorldMatrix).Length(), 4);
        Assert.Equal(new Vector3(10, 20, 30), Vector3.Transform(Vector3.Zero, drawn.WorldMatrix));
    }

    /// <summary>A record without a scale leaves the reference's alone.</summary>
    [Fact]
    public async Task ACreatureWithoutAScaleKeepsTheReferencesScale()
    {
        var (records, _) = await LoadAsync(
            Record("CREA", ("NAME", Z(Id)), ("MODL", Z(Model))), CellPlacingAt(Id, 0.5f));

        var placed = Assert.Single(records.Cells.SelectMany(static cell => cell.PlacedObjects));

        Assert.Null(placed.BaseScale);
        Assert.Equal(0.5f, Vector3.TransformNormal(Vector3.UnitX, Assert.Single(Drawn(records)).WorldMatrix).Length(),
            4);
    }

    /// <summary>A person's body is drawn from parts, whatever its MODL names, so the list has no entry.</summary>
    [Fact]
    public async Task APersonIsNotDrawnByItsModelAlone()
    {
        var (records, _) = await LoadAsync(
            Record("NPC_", ("NAME", Z(Id)), ("MODL", Z(Model))), CellPlacingAt(Id, 1f));

        var placed = Assert.Single(records.Cells.SelectMany(static cell => cell.PlacedObjects));

        Assert.Equal(("ACHR", Model), (placed.RecordType, placed.ModelPath));
        Assert.Empty(Drawn(records));
    }

    /// <summary>Every other game's creature names a skeleton and still needs its catalog entry.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Unknown)]
    public void AnotherGamesCreatureIsNotDrawnWithoutACatalog(BethesdaGame game)
    {
        var placed = new PlacedReference
        {
            FormId = 2,
            BaseFormId = 1,
            RecordType = "ACRE",
            ModelPath = @"creatures\dog\skeleton.nif"
        };
        var records = new RecordCollection
        {
            Game = game,
            Cells = [new CellRecord { FormId = 3, PlacedObjects = [placed] }]
        };

        Assert.False(RenderableReference.DrawsOwnModel(placed, game));
        Assert.Null(RenderableReference.TryBuild(placed, game: game));
        Assert.Empty(Drawn(records));
    }

    private static RenderableReference[] Drawn(RecordCollection records)
    {
        var cell = Assert.Single(records.Cells);
        var world = new WorldspaceRecord { FormId = 0x200, Cells = [cell] };
        var cache = WorldMapOverlayBuilder.BuildCaptureCache(records with { Worldspaces = [world] }, world, null);
        return [.. cache.GetPlacementList(cell)];
    }

    private static byte[] CellPlacingAt(string baseId, float scale)
    {
        return Record("CELL",
            ("NAME", Z("Test Room")),
            ("DATA", Join(S32(1), S32(0), S32(0))),
            ("FRMR", U32(1)),
            ("NAME", Z(baseId)),
            ("XSCL", F32(scale)),
            ("DATA", Join(F32(10), F32(20), F32(30), F32(0), F32(0), F32(0))));
    }
}
