using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire.Bs6SceneLightingFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     A lit level read with a point light (plan slice B10) on <see cref="Bs6SceneLightingFixtures.LevelWithLight" /> at
///     A = 1,024. Worked out here, independently, from the lighting doc: the light (I' 2,048, slope 8) sits 1 unit in front
///     of the first lamp, so each of its faces below 0x3F00 registers it and adds trunc(2,048 - 8 d^2) at its centroid:
///     planes 0, 2 and 3 (d^2 1.22, 2.89 and 4.22) reach L 3,062, 3,048 and 3,038, row 5 instead of row 2; the solid plane 4
///     (byte 6, L_face 2,560, d^2 1.56) reaches 4,595, row 8 instead of 5; plane 1 (byte 63) is already at 0x3F00 and
///     registers nothing. The second lamp, 100 units off, keeps the ambient rows. The near torch (d^2 66) draws row 4, the
///     far one row 2.
/// </summary>
public sealed class Bs6ScenePointLightTests
{
    private static readonly string[] NearLampMaterials = ["metl@row05", "wall@row05", "wall@row31"];

    private static readonly string[] FarLampMaterials = ["metl@row02", "wall@row02", "wall@row31"];

    private static readonly string[] TorchMaterials = ["torch@row04", "torch@row02"];

    private static ModelDocument ReadLit()
    {
        return F.Read(F.LevelWithLight(), F.Companions(),
            new BattlespireLevelLight(F.Ambient, "fixture LEVELS.TXT line"));
    }

    /// <summary>
    ///     The lighting row counts every drawn plane per placement at the row it draws, {2: 3, 5: 4, 8: 1, 31: 2}, against
    ///     the ambient alone (the near miss: {2: 6, 5: 2, 31: 2}); four faces register one light, four none, and the two
    ///     byte-63 faces none because their own light is already 0x3F00 (the near miss without that skip would count them
    ///     among the one-light faces).
    /// </summary>
    [Fact]
    public void ThePointLight_RaisesTheRowsOfTheFacesItReaches()
    {
        using var row = Lighting(ReadLit());
        var root = row.RootElement;

        Assert.Equal(Rows((2, 3), (5, 4), (8, 1), (31, 2)), Rows(root.GetProperty("planesByRow")));
        Assert.Equal(Rows((2, 6), (5, 2), (31, 2)), Rows(root.GetProperty("planesByRowWithoutLights")));
        var lights = root.GetProperty("pointLights");
        Assert.Equal((1, 1, 0), (lights.GetProperty("litd").GetInt32(), lights.GetProperty("used").GetInt32(),
            lights.GetProperty("rejected").GetInt32()));
        Assert.Equal(Rows((0, 4), (1, 4), (2, 0), (3, 0), (4, 0), (5, 0)),
            Rows(lights.GetProperty("facesByRegisteredLights")));
        Assert.Equal((2, 4, 1), (lights.GetProperty("facesAtFullLight").GetInt32(),
            lights.GetProperty("planesMoved").GetInt32(), lights.GetProperty("placementsReached").GetInt32()));
    }

    /// <summary>
    ///     Placements that draw different rows get different documents: the near lamp's materials are metl@row05,
    ///     wall@row05 and wall@row31, the far lamp's metl@row02, wall@row02 and wall@row31; both keep the solid plane's read
    ///     material; two lit mesh documents.
    /// </summary>
    [Fact]
    public void PlacementsThatDrawDifferentRows_GetTheirOwnDocuments()
    {
        var document = ReadLit();

        var unlit = document.Materials.Where(static material => material.Unlit).Select(static material => material.Name)
            .ToList();
        Assert.Equal(NearLampMaterials.Concat(FarLampMaterials).Concat(TorchMaterials).Order(StringComparer.Ordinal),
            unlit.Order(StringComparer.Ordinal));
        Assert.Equal(2, document.Materials.Count(static material => material.Name == "color_3fff" && !material.Unlit));
        using var row = Lighting(document);
        Assert.Equal(2, row.RootElement.GetProperty("documents").GetProperty("meshes").GetInt32());
        Assert.Equal(2, row.RootElement.GetProperty("documents").GetProperty("flats").GetInt32());
    }

    /// <summary>
    ///     One image row per variant: wall@row31 is drawn by both lamp documents, so the composed scene holds it twice, and
    ///     the far lamp's material is moved onto the first row (same PNG payload); seven variants bind seven of the eight
    ///     variant rows, and every lit material binds an image whose PNG is its variant's.
    /// </summary>
    [Fact]
    public void TheComposedScene_BindsOneImageRowPerVariant()
    {
        var document = ReadLit();

        using var row = Lighting(document);
        var variants = row.RootElement.GetProperty("variants");
        Assert.Equal((7, 8, 7, 1), (variants.GetProperty("distinct").GetInt32(),
            variants.GetProperty("imageRows").GetInt32(), variants.GetProperty("boundImages").GetInt32(),
            variants.GetProperty("reboundMaterials").GetInt32()));
        var fullLight = document.Materials.Where(static material => material.Name == "wall@row31").ToList();
        Assert.Equal(2, fullLight.Count);
        Assert.Equal(fullLight[0].Texture?.ImageIndex, fullLight[1].Texture?.ImageIndex);
        Assert.Equal(2, document.Images.Count(static image => image.Name == "wall@row31"));
        foreach (var material in document.Materials.Where(static material => material.Unlit))
        {
            Assert.Equal(material.Name, document.Images[Assert.NotNull(material.Texture).ImageIndex].Name);
        }
    }

    /// <summary>
    ///     The near lamp's row-5 wall variant is row 5 of WALL's ramp (worked out by the ramp rule here), not row 2 (the far
    ///     lamp's, the near miss), and its IDAT is the read image's.
    /// </summary>
    [Fact]
    public void TheRaisedVariant_IsTheRaisedRow()
    {
        var document = ReadLit();

        var raised = F.Png(Assert.Single(document.Images, static image => image.Name == "wall@row05"));
        var ambient = F.Png(Assert.Single(document.Images, static image => image.Name == "wall@row02"));

        Assert.Equal(F.ExpectedPlte(F.WallColour, 5), F.Chunk(raised, "PLTE"));
        Assert.NotEqual(F.Chunk(ambient, "PLTE"), F.Chunk(raised, "PLTE"));
        Assert.Equal(F.Chunk(ambient, "IDAT"), F.Chunk(raised, "IDAT"));
    }

    /// <summary>
    ///     Flats: the near torch (d^2 = 66) draws 1,024 + trunc(2,048 - 528) = 2,544, row 4, the far one the ambient's row 2;
    ///     the notes state the point lights, the centroid sample and what is assumed.
    /// </summary>
    [Fact]
    public void Flats_TakeTheLightAtTheirPosition_AndTheNotesStateTheApproximations()
    {
        var document = ReadLit();

        using var row = Lighting(document);
        Assert.Equal(Rows((2, 1), (4, 1)), Rows(row.RootElement.GetProperty("flatsByRow")));
        Assert.Equal(Rows((2, 2)), Rows(row.RootElement.GetProperty("flatsByRowWithoutLights")));
        var note = Assert.Single(document.Diagnostics,
                static diagnostic => diagnostic.Code == Bs6SceneDiagnostics.LightPointLights).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("centroid", note, StringComparison.Ordinal);
        Assert.Contains("every 8 pixels", note, StringComparison.Ordinal);
        Assert.Contains("Assumed", note, StringComparison.Ordinal);
        Assert.Contains("flicker", note, StringComparison.Ordinal);
        Assert.Contains("1 light(s) 4", note, StringComparison.Ordinal);
    }

    private static JsonDocument Lighting(ModelDocument document)
    {
        return JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
    }

    private static List<(int Key, int Count)> Rows(params (int Key, int Count)[] rows)
    {
        return [.. rows];
    }

    private static List<(int Key, int Count)> Rows(JsonElement rows)
    {
        return rows.EnumerateObject()
            .Select(static property => (int.Parse(property.Name, CultureInfo.InvariantCulture), property.Value.GetInt32()))
            .OrderBy(static pair => pair.Item1).ToList();
    }
}
