using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire.Bs6SceneLightingFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     A lit level read (plan slice B10, <see cref="Bs6SceneLighting" />) on the synthetic fixture of
///     <see cref="Bs6SceneLightingFixtures" /> at A = 1,024: each face draws HTBL row min((b &lt;&lt; 8) + A, 0x3F00) &gt;&gt; 9
///     through an unlit variant whose PLTE is that row, worked out here from the ramp rule; row 31 is the read image byte for
///     byte (the control that the lit rule is the existing palette rule); a primitive spanning two rows splits; two faces
///     of one image and row share one variant; the HTBL-less texture draws through the previous ramp; solid planes keep
///     their material; the lighting row counts planes per row over the placements. Unlit readers are never lit.
/// </summary>
public sealed class Bs6SceneLightingTests
{
    private static readonly string[] LitMaterials = ["metl@row02", "torch@row02", "wall@row02", "wall@row31"];

    private static readonly string[] ReadMaterials = ["wall", "metl", "color_3fff", "torch"];

    private static readonly int[] RowTwoPlanes = [0, 2];

    private static readonly int[] RowThirtyOnePlanes = [1];

    private static readonly int[] RowTwoPoints = [0, 1, 2, 1, 4, 3];

    private static readonly int[] RowThirtyOnePoints = [1, 3, 2];

    private static readonly int[] SixIndices = [0, 1, 2, 3, 4, 5];

    private static BattlespireLevelLight Light()
    {
        return new BattlespireLevelLight(F.Ambient, "fixture LEVELS.TXT line");
    }

    private static ModelDocument ReadLit()
    {
        return F.Read(F.Level(), F.Companions(), Light());
    }

    /// <summary>
    ///     Every textured material is replaced by an unlit one named after its row and bound to a derived variant of its
    ///     image (recipe <see cref="Bs6SceneLighting.RecipeId" />); the solid colour plane keeps its material, lit by the
    ///     viewer and untextured, as before.
    /// </summary>
    [Fact]
    public void LitMaterials_AreUnlit_AndTheSolidPlaneKeepsItsMaterial()
    {
        var document = ReadLit();

        Assert.Equal(LitMaterials,
            document.Materials.Where(static material => material.Unlit).Select(static material => material.Name)
                .Order(StringComparer.Ordinal));
        foreach (var material in document.Materials.Where(static material => material.Unlit))
        {
            var image = document.Images[Assert.NotNull(material.Texture).ImageIndex];
            Assert.Equal(material.Name, image.Name);
            var source = Assert.IsType<SceneImageSource>(image.Source);
            Assert.Equal(SceneImageOrigin.Derived, source.Origin);
            Assert.Equal(Bs6SceneLighting.RecipeId, Assert.IsType<SceneImageDerivation>(source.Derivation).Recipe);
            Assert.Equal(Vector4.One, material.BaseColor);
        }

        var solid = Assert.Single(document.Materials, static material => material.Name == "color_3fff");
        Assert.False(solid.Unlit);
        Assert.Null(solid.Texture);
    }

    /// <summary>
    ///     The wall primitive (planes 0 and 2 at row 2, plane 1 at row 31) becomes two primitives that keep exactly their
    ///     planes: the row-2 part six vertices of source points 0, 1, 2 and 1, 4, 3, two triangles, two faces of planes 0
    ///     and 2; the row-31 part three vertices of points 1, 3, 2, one triangle, one face of plane 1.
    /// </summary>
    [Fact]
    public void AMixedPrimitive_IsSplitByRow_KeepingItsPlanes()
    {
        var document = ReadLit();

        var rowTwo = PrimitiveOf(document, "wall@row02");
        var rowThirtyOne = PrimitiveOf(document, "wall@row31");

        Assert.EndsWith("@row02", rowTwo.Name, StringComparison.Ordinal);
        Assert.EndsWith("@row31", rowThirtyOne.Name, StringComparison.Ordinal);
        Assert.Equal(6, rowTwo.Vertices.Count);
        Assert.Equal(SixIndices, rowTwo.Indices);
        Assert.Equal(RowTwoPlanes, Planes(rowTwo));
        Assert.NotNull(rowTwo.PointIndices);
        Assert.NotNull(rowTwo.Faces);
        Assert.NotNull(rowThirtyOne.PointIndices);
        Assert.Equal(RowTwoPoints, rowTwo.PointIndices.Values);
        Assert.Equal(2, rowTwo.Faces.FaceCount);
        Assert.Equal(3, rowThirtyOne.Vertices.Count);
        Assert.Equal(SixIndices.Take(3), rowThirtyOne.Indices);
        Assert.Equal(RowThirtyOnePlanes, Planes(rowThirtyOne));
        Assert.Equal(RowThirtyOnePoints, rowThirtyOne.PointIndices.Values);
        Assert.Equal(rowTwo.PointIndices.SourceDomainId, rowThirtyOne.PointIndices.SourceDomainId);
    }

    /// <summary>
    ///     A variant is the read image with the row's palette: the row-2 variant's PLTE is the ramp rule's row 2 of WALL's
    ///     colours and its IDAT is the read image's (every index unchanged); the row-31 variant IS the read image, byte for
    ///     byte, because row 31 is the HICL (the control the read image's own PLTE confirms); the row-2 variant is not.
    /// </summary>
    [Fact]
    public void Variants_AreTheRowPalette_AndRow31IsTheReadImage()
    {
        var document = ReadLit();

        var rowTwo = Assert.Single(document.Images, static image => image.Name == "wall@row02");
        var rowThirtyOne = Assert.Single(document.Images, static image => image.Name == "wall@row31");
        var read = document.Images[Assert.Single(Derivation(rowTwo).InputImageIndices)];
        Assert.Equal("wall", read.Name);
        var readPng = F.Png(read);

        Assert.Equal(readPng, F.Png(rowThirtyOne));
        Assert.Equal(F.ExpectedPlte(F.WallColour, 31), F.Chunk(readPng, "PLTE"));
        Assert.NotEqual(readPng, F.Png(rowTwo));
        Assert.Equal(F.ExpectedPlte(F.WallColour, 2), F.Chunk(F.Png(rowTwo), "PLTE"));
        Assert.Equal(F.Chunk(readPng, "IDAT"), F.Chunk(F.Png(rowTwo), "IDAT"));
        var rowTwoJson = Derivation(rowTwo).DetailsJson;
        Assert.NotNull(rowTwoJson);
        using var details = JsonDocument.Parse(rowTwoJson);
        Assert.Equal(2, details.RootElement.GetProperty("row").GetInt32());
        Assert.Equal("own", details.RootElement.GetProperty("ramp").GetString());
    }

    /// <summary>
    ///     Two faces of one image at one row share one variant: the wall's planes 0 and 2 draw one image named
    ///     <c>wall@row02</c>, bound by the one material of their part; the read makes four distinct variants (wall at rows 2
    ///     and 31, metl at row 2 through wall's ramp, the torch at row 2), one image row each, every one bound (the lamp's
    ///     two placements draw the same rows, so they share one document and the composer copies its images once).
    /// </summary>
    [Fact]
    public void TwoFacesOfOneImageAndRow_ShareOneVariant()
    {
        var document = ReadLit();

        var rowTwo = PrimitiveOf(document, "wall@row02");
        var image = document.Images[Assert.NotNull(document.Materials[Assert.NotNull(rowTwo.MaterialIndex)].Texture).ImageIndex];
        Assert.Equal("wall@row02", image.Name);
        Assert.Single(document.Images, static candidate => candidate.Name == "wall@row02");
        Assert.NotNull(rowTwo.Faces);
        Assert.Equal(2, rowTwo.Faces.FaceCount);

        using var row = Lighting(document);
        var variants = row.RootElement.GetProperty("variants");
        Assert.Equal(4, variants.GetProperty("distinct").GetInt32());
        Assert.Equal(4, variants.GetProperty("imageRows").GetInt32());
        Assert.Equal(4, variants.GetProperty("boundImages").GetInt32());
        Assert.Equal(0, variants.GetProperty("reboundMaterials").GetInt32());
        Assert.Equal(1, row.RootElement.GetProperty("documents").GetProperty("meshes").GetInt32());
        Assert.Equal(4, document.Images.Count(static candidate => candidate.Source?.Origin == SceneImageOrigin.Derived));
    }

    /// <summary>
    ///     METL.BSI carries no HTBL and is loaded after WALL.BSI, so it draws through wall's ramp: its row-2 variant's PLTE is
    ///     row 2 of WALL's colours, not row 2 of its own colours (the control); variants carry no typed palette of their own
    ///     (the PLTE is the row); the lighting row and the notes name it with the ramp it inherits.
    /// </summary>
    [Fact]
    public void AnHtblLessTexture_DrawsThroughThePreviousRamp()
    {
        var document = ReadLit();

        var metal = Assert.Single(document.Images, static image => image.Name == "metl@row02");
        var wall = Assert.Single(document.Images, static image => image.Name == "wall@row02");
        Assert.Equal(F.ExpectedPlte(F.WallColour, 2), F.Chunk(F.Png(metal), "PLTE"));
        Assert.NotEqual(F.ExpectedPlte(F.MetalColour, 2), F.Chunk(F.Png(metal), "PLTE"));
        Assert.Null(metal.Source?.PaletteIndex);
        Assert.Null(wall.Source?.PaletteIndex);
        var metalJson = Derivation(metal).DetailsJson;
        Assert.NotNull(metalJson);
        using var details = JsonDocument.Parse(metalJson);
        Assert.Equal("inherited", details.RootElement.GetProperty("ramp").GetString());
        Assert.Equal("wall", details.RootElement.GetProperty("rampSource").GetString());

        using var row = Lighting(document);
        var inherited = Assert.Single(row.RootElement.GetProperty("inherited").EnumerateArray());
        Assert.Equal("metl", inherited.GetProperty("texture").GetString());
        Assert.Equal("wall", inherited.GetProperty("rampSource").GetString());
        Assert.Equal(2, inherited.GetProperty("planes").GetInt32());
        Assert.Contains("metl inherits wall's ramp (2 planes)",
            Message(document, Bs6SceneDiagnostics.LightInheritedRamps), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The lighting row counts every drawn plane once per placement (the lamp is placed twice): rows 2 (planes 0, 2
    ///     and 3), 5 (the solid plane, byte 6) and 31 (plane 1), so {2: 6, 5: 2, 31: 2}; 8 planes lit, 2 solid; one drawn
    ///     flat at row 2; A 1,024; and the notes name the omissions.
    /// </summary>
    [Fact]
    public void TheLightingRow_CountsPlanesPerRowOverPlacements_AndNamesTheOmissions()
    {
        var document = ReadLit();

        using var row = Lighting(document);
        var root = row.RootElement;
        Assert.Equal(1024, root.GetProperty("a").GetInt32());
        Assert.Equal(2, root.GetProperty("placements").GetInt32());
        Assert.Equal(1, root.GetProperty("flats").GetInt32());
        Assert.Equal(2, root.GetProperty("flatRow").GetInt32());
        var planes = root.GetProperty("planesByRow");
        Assert.Equal(3, planes.EnumerateObject().Count());
        Assert.Equal((6, 2, 2), (planes.GetProperty("2").GetInt32(), planes.GetProperty("5").GetInt32(),
            planes.GetProperty("31").GetInt32()));
        Assert.Equal(1, Assert.Single(root.GetProperty("flatsByRow").EnumerateObject()).Value.GetInt32());
        Assert.Equal((8, 2, 0, 0, 0, 1), (root.GetProperty("litPlanes").GetInt32(),
            root.GetProperty("solidPlanes").GetInt32(), root.GetProperty("unboundPlanes").GetInt32(),
            root.GetProperty("noRampPlanes").GetInt32(), root.GetProperty("unlitPlanes").GetInt32(),
            root.GetProperty("litFlats").GetInt32()));

        var note = Message(document, Bs6SceneDiagnostics.Lighting);
        Assert.Contains("A = 1024", note, StringComparison.Ordinal);
        Assert.Contains("row 2 6; row 5 2; row 31 2", note, StringComparison.Ordinal);
        Assert.Contains("point lights", note, StringComparison.Ordinal);
        Assert.Contains("haze", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The registered reader has no light, and a lit reader never lights a read that decodes no pixel: neither carries a
    ///     lighting row, an unlit material or a derived image, and their materials are the read ones.
    /// </summary>
    [Fact]
    public void UnlitReads_AreNeverLit()
    {
        var plain = F.Read(F.Level(), F.Companions(), null);
        var inspected = F.Read(F.Level(), F.Companions(), Light(), ModelReadPurpose.Inspection);

        foreach (var document in new[] { plain, inspected })
        {
            Assert.DoesNotContain(document.NativeStates, static row => row.Kind == Bs6SceneNativeState.LightingKind);
            Assert.DoesNotContain(document.Materials, static material => material.Unlit);
            Assert.DoesNotContain(document.Images, static image => image.Source?.Origin == SceneImageOrigin.Derived);
            Assert.DoesNotContain(document.Diagnostics, static row => row.Code == Bs6SceneDiagnostics.Lighting);
        }

        Assert.Equal(ReadMaterials, plain.Materials.Select(static material => material.Name));
    }

    /// <summary>
    ///     A document whose primitives are not laid out as the record's planes say is drawn exactly as read at every
    ///     placement, and its tally names why; the record's planes are still counted per row.
    /// </summary>
    [Fact]
    public void AMismatchedDocument_IsDrawnAsRead()
    {
        var lighting = new Bs6SceneLighting(Light(), []);
        var primitive = new ScenePrimitive("not-the-reader's",
            [new SceneVertex(Vector3.Zero, Vector3.UnitY, Vector4.One, Vector2.Zero)], [0, 0, 0], 0);
        var document = new ModelDocument("test", "test", [new SceneDefinition("test", [0])],
            [new SceneNode("test", Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh("test", [primitive])],
            materials: [new SceneMaterial("wall", Vector4.One)]);

        lighting.PrepareMesh(document, F.LampMesh());
        var lit = lighting.PlaceMesh(document, new Bs6Object(1, 0, default, default, 0),
            TestContext.Current.CancellationToken);

        Assert.Same(document, lit);
        var tally = Assert.IsType<Bs6SceneLightTally>(lighting.TallyOf(lit));
        Assert.Contains("not laid out", tally.Unlit, StringComparison.Ordinal);
        Assert.Equal(5, tally.UnlitPlanes);
        Assert.Equal(3, lighting.Census.PlanesByRow[2]);
        Assert.Equal(0, lighting.DistinctVariants);
    }

    private static ScenePrimitive PrimitiveOf(ModelDocument document, string material)
    {
        return Assert.Single(document.Meshes.SelectMany(static mesh => mesh.Primitives),
            primitive => primitive.MaterialIndex is { } index && document.Materials[index].Name == material);
    }

    private static int[] Planes(ScenePrimitive primitive)
    {
        var stream = Assert.Single(primitive.Attributes,
            static candidate => candidate.Name == XnGineModelGeometry.PlaneAttributeName);
        return Enumerable.Range(0, stream.Count)
            .Select(index => BinaryPrimitives.ReadInt32LittleEndian(stream.GetTupleBytes(index))).ToArray();
    }

    private static SceneImageDerivation Derivation(SceneImage image)
    {
        return Assert.IsType<SceneImageDerivation>(Assert.IsType<SceneImageSource>(image.Source).Derivation);
    }

    private static JsonDocument Lighting(ModelDocument document)
    {
        return JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
    }

    private static string Message(ModelDocument document, string code)
    {
        return Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == code).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
