using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>The decals of a cell: which references are decals, and the box, quarter and state of each.</summary>
public sealed class PlacedDecalReaderTests
{
    private const uint Puddle = 0x100;

    [Fact]
    public void OnlyAReferenceToATextureSetIsADecal()
    {
        var found = Read([Reference(1, Puddle), Reference(2, 0x200)], Set());

        Assert.Equal(1u, Assert.Single(found).FormId);
    }

    [Fact]
    public void ABoxInTheReferenceIsTheDecalsBox()
    {
        var decal = Assert.Single(Read(
            [Reference(1, Puddle) with { DecalBox = new PlacedDecalBox { HalfExtents = new Vector3(10f, 20f, 30f) } }], Set()));

        Assert.False(decal.FindsSurface);
        Assert.Equal(new Vector3(100f, 200f, 300f), decal.Center);
        // Across the picture is the reference's X, down the picture its -Z, into the surface its Y.
        AssertNear(new Vector3(20f, 0f, 0f), Vector3.TransformNormal(Vector3.UnitX, decal.Box));
        AssertNear(new Vector3(0f, 0f, -60f), Vector3.TransformNormal(Vector3.UnitY, decal.Box));
        AssertNear(new Vector3(0f, 40f, 0f), Vector3.TransformNormal(Vector3.UnitZ, decal.Box));
        AssertNear(Vector3.UnitY, decal.Direction);
        Assert.Equal(MathF.Sqrt(10f * 10f + 20f * 20f + 30f * 30f), decal.Radius, 3);
    }

    [Fact]
    public void WithoutABoxTheSizeLiesBetweenTheLimitsOfTheTextureSet()
    {
        var references = Enumerable.Range(1, 200)
            .Select(id => Reference((uint)id, Puddle) with { DecalBox = new PlacedDecalBox { SizeFactors = new Vector2(2f, 1f) } })
            .ToList();
        var found = Read(references, Set());

        Assert.Equal(references.Count, found.Length);
        Assert.All(found, decal =>
        {
            Assert.True(decal.FindsSurface);
            Assert.InRange(Vector3.TransformNormal(Vector3.UnitX, decal.Box).Length(), 64f - 0.01f, 128f + 0.01f);
            Assert.InRange(Vector3.TransformNormal(Vector3.UnitY, decal.Box).Length(), 8f - 0.01f, 16f + 0.01f);
            Assert.Equal(24f, Vector3.TransformNormal(Vector3.UnitZ, decal.Box).Length(), 2);
        });
        Assert.Equal([1, 2, 3, 4], found.Select(static decal => decal.Quarter).Distinct().Order());
        Assert.Equal(found, Read(references, Set()));
    }

    [Fact]
    public void ASetThatIsOnePictureShowsAllOfIt()
    {
        var found = Read([Reference(1, Puddle), Reference(2, Puddle)], Set(TxstDecalData.WholeTexture));

        Assert.All(found, static decal => Assert.Equal(0, decal.Quarter));
    }

    [Fact]
    public void ASetWithoutDecalSettingsNeedsABox()
    {
        var bare = new TextureSetRecord { FormId = Puddle };

        Assert.Empty(Read([Reference(1, Puddle)], bare));
        var boxed = Assert.Single(Read(
            [Reference(1, Puddle) with { DecalBox = new PlacedDecalBox { HalfExtents = Vector3.One } }], bare));
        Assert.Equal(0, boxed.Quarter);
    }

    [Fact]
    public void ADecalWithoutASizeIsLeftOut()
    {
        Assert.Empty(Read(
            [Reference(1, Puddle) with { DecalBox = new PlacedDecalBox { HalfExtents = new Vector3(10f, 0f, 10f) } }], Set()));
    }

    [Fact]
    public void AReferenceThatStartsDisabledSaysSo()
    {
        var sets = new Dictionary<uint, TextureSetRecord> { [Puddle] = Set() };
        var cell = new CellRecord { PlacedObjects = [Reference(1, Puddle), Reference(2, Puddle)] };

        var found = PlacedDecalReader.Read(cell, sets, disabled: new HashSet<uint> { 2 });

        Assert.Equal([false, true], found.Select(static decal => decal.IsInitiallyDisabled));
    }

    [Fact]
    public void AStarfieldDecalLiesAlongTheReferencesZ()
    {
        var box = new PlacedDecalBox { HalfExtents = new Vector3(1f, 2f, 0.5f), Opacity = 0.4f };
        var decal = Assert.Single(ReadProjected(Reference(1, Puddle) with { DecalBox = box }));

        Assert.False(decal.FindsSurface);
        Assert.Equal(0.4f, decal.Opacity);
        AssertNear(new Vector3(2f, 0f, 0f), Vector3.TransformNormal(Vector3.UnitX, decal.Box));
        AssertNear(new Vector3(0f, 4f, 0f), Vector3.TransformNormal(Vector3.UnitY, decal.Box));
        AssertNear(new Vector3(0f, 0f, 1f), Vector3.TransformNormal(Vector3.UnitZ, decal.Box));
    }

    [Fact]
    public void AStarfieldDecalWithoutABoxHasTheSizeOfItsRecord()
    {
        var factors = new PlacedDecalBox { SizeFactors = new Vector2(2f, 0.5f) };
        var decal = Assert.Single(ReadProjected(Reference(1, Puddle) with { DecalBox = factors }));

        Assert.Equal(1f, decal.Opacity);
        AssertNear(new Vector3(6f, 0f, 0f), Vector3.TransformNormal(Vector3.UnitX, decal.Box));
        AssertNear(new Vector3(0f, 2f, 0f), Vector3.TransformNormal(Vector3.UnitY, decal.Box));
        AssertNear(new Vector3(0f, 0f, 1f), Vector3.TransformNormal(Vector3.UnitZ, decal.Box));
    }

    private static PlacedDecal[] ReadProjected(PlacedReference reference)
    {
        var decal = new ProjectedDecalRecord { FormId = Puddle, Size = new Vector3(3f, 4f, 1f) };
        return PlacedDecalReader.Read(new CellRecord { PlacedObjects = [reference] }, null,
            projected: new Dictionary<uint, ProjectedDecalRecord> { [Puddle] = decal });
    }

    private static PlacedDecal[] Read(List<PlacedReference> references, TextureSetRecord set)
    {
        return PlacedDecalReader.Read(
            new CellRecord { PlacedObjects = references },
            new Dictionary<uint, TextureSetRecord> { [Puddle] = set });
    }

    private static PlacedReference Reference(uint formId, uint baseFormId)
    {
        return new PlacedReference { FormId = formId, BaseFormId = baseFormId, X = 100f, Y = 200f, Z = 300f, Scale = 1f };
    }

    private static TextureSetRecord Set(byte flags = 0)
    {
        return new TextureSetRecord
        {
            FormId = Puddle,
            DiffuseTexture = "decals/puddle_d.dds",
            DecalData = new TxstDecalData
            {
                MinWidth = 32f,
                MaxWidth = 64f,
                MinHeight = 8f,
                MaxHeight = 16f,
                Depth = 24f,
                Flags = flags
            }
        };
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 0.001f, $"{expected} expected, {actual} found");
    }
}
