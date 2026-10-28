using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The retail Shadowkey zones drawn by palette light program (adoption 7.3) through the world source as Explore &gt;
///     Maps attaches it: all 21 zones programmed and valid, and the control that ties the vertex light to the October 26
///     stand-in on every retail triangle.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyPaletteLightRetailTests
{
    private const int RetailZones = 21;

    /// <summary>
    ///     The drawn triangles over the 21 zones, the terrain census <c>ShadowkeyZoneTexturesRetailTests</c> pins (zone
    ///     texture doc section 8.2): a lit build draws the same triangles.
    /// </summary>
    private const int RetailTriangles = 1_575_616;

    /// <summary>
    ///     Every retail zone's geometry is programmed when the source is attached: an environment published for it, one
    ///     programmed material per drawn texture, no light-row variant image, and Shared's document rules pass. Near miss:
    ///     the unattached source reads the same zone with its variants and no program.
    /// </summary>
    [Fact]
    public async Task EveryZone_IsProgrammed_AndValidates()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        await using var lit = OpenRetail();
        lit.AttachPaletteLights(environment =>
        {
            lock (published)
            {
                published.Add(environment);
            }
        });
        await using var plain = OpenRetail();
        var zones = await Zones(lit);
        await plain.LoadCatalogResultAsync();
        Assert.Equal(RetailZones, zones.Count);

        foreach (var key in zones)
        {
            var document = Assert.IsType<ModelDocument>(await lit.LoadModelAsync(ShadowkeyWorldIds.Zone(key), default));
            var programs = document.Materials.Select(static m => m.Source?.PaletteLight)
                .OfType<ScenePaletteLightProgram>().ToList();
            Assert.NotEmpty(programs);
            var environment = published.Single(e => e.Id == programs[0].Environment);
            Assert.All(programs, p => Assert.Equal(environment.Id, p.Environment));
            Assert.Empty(ScenePaletteLightValidation.CheckDocument(document,
                id => id == environment.Id ? environment : null));
            Assert.DoesNotContain(document.Images,
                static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);

            var unlit = Assert.IsType<ModelDocument>(await plain.LoadModelAsync(ShadowkeyWorldIds.Zone(key), default));
            Assert.DoesNotContain(unlit.Materials, static m => m.Source?.PaletteLight is not null);
            Assert.Contains(unlit.Images, static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);
            Assert.Equal(Terrain(unlit).Sum(static p => p.Vertices.Count), Terrain(document).Sum(static p => p.Vertices.Count));
        }

        Assert.Equal(RetailZones, published.Select(static e => e.Id).Distinct().Count());
    }

    /// <summary>
    ///     Control (design 7.3): on EVERY retail triangle the vertex light evaluated at the centroid at zero view distance,
    ///     with the camera's cell out of range, is the stand-in's row (L0 + L1 + L2) / 768 + k, compared triangle by
    ///     triangle against the stand-in program's row stream (the same zone read with the TriangleRow request: the same
    ///     primitives, triangles and order), and per zone, mesh, texture and row against the unattached read's variant
    ///     primitives; the lit triangles total <see cref="RetailTriangles" />. Near miss: the camera at each zone's first
    ///     lit cell adds the player light and moves rows somewhere.
    /// </summary>
    [Fact]
    public async Task AtZeroDistance_EveryRetailTriangle_DrawsTheStandInsRow()
    {
        await using var source = OpenRetail();
        var zones = await Zones(source);
        var catalog = source.CatalogResult!;
        var moved = 0;
        var total = 0;
        foreach (var key in zones)
        {
            var zone = catalog.Zones[key];
            var vertex = await source.ReadGeometryAsync(zone,
                new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.VertexLight), default);
            var standIn = await source.ReadGeometryAsync(zone,
                new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.TriangleRow), default);
            var unlit = (await source.ReadGeometryAsync(zone, null, default)).Document;
            var document = vertex.Document;
            var environment = Assert.IsType<ScenePaletteLightEnvironment>(vertex.Environment);
            Assert.NotNull(standIn.Environment);
            var expected = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (mesh, primitive) in TerrainByMesh(unlit))
            {
                var name = mesh + "|" + primitive.Name[primitive.Name.IndexOf("ztx", StringComparison.Ordinal)..];
                expected[name] = expected.GetValueOrDefault(name) + primitive.Indices.Count / 3;
            }

            var far = Rows(document, environment, new Vector3(1_000_000, 1_000_000, 0));
            var standInRows = TerrainByMesh(standIn.Document)
                .SelectMany(static pair => Ints(pair.Primitive, ShadowkeyZonePaletteLight.TriangleRowStream)
                    .Select(static r => (long)r))
                .ToList();
            Assert.Equal(standInRows, far.Select(static r => r.Row));
            total += far.Count;
            var measured = far.GroupBy(static r => r.Key).ToDictionary(static g => g.Key, static g => g.Count(),
                StringComparer.Ordinal);
            Assert.Equal(expected.OrderBy(static p => p.Key, StringComparer.Ordinal),
                measured.OrderBy(static p => p.Key, StringComparer.Ordinal));

            var (column, row) = FirstCell(document);
            var near = Rows(document, environment, new Vector3(column * 256 + 128, row * 256 + 128, 0));
            moved += Enumerable.Range(0, far.Count).Count(i => near[i].Key != far[i].Key);
        }

        Assert.Equal(RetailTriangles, total);
        Assert.True(moved > 0, "the player light moved no row");
    }

    /// <summary>Every triangle's key (mesh, texture, row) at its centroid at zero depth from an eye, in document order.</summary>
    private static List<(string Key, long Row)> Rows(ModelDocument document, ScenePaletteLightEnvironment environment,
        Vector3 eye)
    {
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var rows = new List<(string, long)>();
        foreach (var (mesh, primitive) in TerrainByMesh(document))
        {
            var program = document.Materials[primitive.MaterialIndex!.Value].Source!.PaletteLight!;
            var stored = Ints(primitive, ShadowkeyZonePaletteLight.LightStream);
            var cells = Ints(primitive, ShadowkeyZonePaletteLight.CellStream);
            var offsets = Ints(primitive, ShadowkeyZonePaletteLight.OffsetStream);
            var texture = primitive.Name[primitive.Name.IndexOf("ztx", StringComparison.Ordinal)..];
            for (var t = 0; t < offsets.Count; t++)
            {
                long sum = 0;
                for (var c = 0; c < 3; c++)
                {
                    var v = 3 * t + c;
                    sum += evaluator.Light(program.Row,
                        Point(stored[v], cells[2 * v], cells[2 * v + 1], offsets[t], eye), 0);
                }

                var value = evaluator.RowOfInterpolated(program.Row, sum / 3.0, Point(0, 0, 0, offsets[t], eye), 0);
                rows.Add((mesh + "|" + texture + "/r" + value.ToString("00", CultureInfo.InvariantCulture), value));
            }
        }

        return rows;
    }

    /// <summary>The passed cell of the document's first lit vertex.</summary>
    private static (int Column, int Row) FirstCell(ModelDocument document)
    {
        var cells = Ints(TerrainByMesh(document).First().Primitive, ShadowkeyZonePaletteLight.CellStream);
        return (cells[0], cells[1]);
    }

    /// <summary>A vertex point with its stored light, passed cell and k, at zero view depth.</summary>
    private static ScenePaletteLightPoint Point(int stored, int column, int row, int k, Vector3 eye)
    {
        return new ScenePaletteLightPoint(Vector3.Zero, 0, eye, (input, component) => input.Name switch
        {
            ShadowkeyZonePaletteLight.LightStream => stored,
            ShadowkeyZonePaletteLight.CellStream => component == 0 ? column : row,
            ShadowkeyZonePaletteLight.OffsetStream => k,
            _ => throw new InvalidOperationException("No input " + input.Name)
        });
    }

    /// <summary>The terrain meshes' primitives with their mesh's node part (terrain, roofs, sky lids), in document order.</summary>
    private static IEnumerable<(string Mesh, ScenePrimitive Primitive)> TerrainByMesh(ModelDocument document)
    {
        foreach (var mesh in document.Meshes)
        {
            var at = mesh.Name.IndexOf(" terrain", StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            foreach (var primitive in mesh.Primitives)
            {
                yield return (mesh.Name[at..], primitive);
            }
        }
    }

    /// <summary>The terrain's primitives.</summary>
    private static IEnumerable<ScenePrimitive> Terrain(ModelDocument document)
    {
        return TerrainByMesh(document).Select(static pair => pair.Primitive);
    }

    /// <summary>The values of a primitive's Int32 stream, in order.</summary>
    private static List<int> Ints(ScenePrimitive primitive, string name)
    {
        var stream = primitive.Attributes.Single(s => s.Name == name);
        var values = new List<int>(stream.Count * stream.Components);
        for (var tuple = 0; tuple < stream.Count; tuple++)
        {
            var bytes = stream.GetTupleBytes(tuple);
            for (var component = 0; component < stream.Components; component++)
            {
                values.Add(BinaryPrimitives.ReadInt32LittleEndian(bytes[(component * 4)..]));
            }
        }

        return values;
    }

    /// <summary>The keys of the catalog's zones that show a scene.</summary>
    private static async Task<List<string>> Zones(ShadowkeyWorldSource source)
    {
        var catalog = await source.LoadCatalogResultAsync();
        return catalog.Zones.Values.Where(static z => z.HasScene).Select(static z => z.Key)
            .Order(StringComparer.Ordinal).ToList();
    }

    private static ShadowkeyWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return ShadowkeyWorldSource.Open(root);
    }
}
