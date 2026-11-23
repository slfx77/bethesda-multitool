using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Stormhold and Dawnstar map export (travels-export) on the retail
///     JARs: the 37 maps listed and inspected, every map converted, and the served cells against each model's digest.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> The wall heights (Stormhold 140, measured on the "(a)" v1.0.10 JAR's
///         newwallsnok.png, while this class reads the other v1.0.10 JAR; Dawnstar 138, its dungeons and its town) and
///         the gate's Y range 0 to 138 (gate.png's 138 drawn rows) are Measured on 2026-11-15
///         (TRAVELS-3D/measure/strip_rows-result.txt, through the D3 design's section 2.3); they are not the
///         exporter's output. The gate's south edge, Z 5040, is the D3 design's section 6.2 retail statement (Inferred;
///         that file holds picture rows only). Retail generates every map (D3's retail checks).
///     </para>
///     <para>
///         <b>Consistency checks only.</b> The digest check and the counts show that the export holds together on
///         retail, not that the model is the game's.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsDungeonSceneRetailTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-travels-retail-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     Each retail JAR lists 37 maps; <c>scene info -e travels/dungeon/2</c> completes with the dimension of the
    ///     worked example and the census of the line and 1,225 cells.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailMaps_AreListedAndInspected(bool dawnstar)
    {
        var root = Root(dawnstar);
        await using (var maps = TravelsDungeonSourceTests.Open(root))
        {
            Assert.Equal(37, (await TravelsDungeonSourceTests.EntriesAsync(maps)).Count);
        }

        var info = await BethesdaSceneWorkflow.InfoAsync(root, "travels/dungeon/2", null, null,
            TravelsDungeonSceneModelReaderTests.AmpleMemory(), Token);
        Assert.True(info.Status == ModelInfoStatus.Completed, $"{info.Status}: {info.Reason}");
        Assert.Equal(SceneDimension.ThreeDWithTwoD, BethesdaSceneWorkflow.DescribeDimension(info));
        Assert.NotNull(info.Coverage);
        Assert.Equal(1226, info.Coverage.TotalCount);
    }

    /// <summary>
    ///     <c>scene convert --all</c> converts all 37 maps. Every map's ceiling stands at its wall height (Stormhold 140,
    ///     on the "(a)" JAR, Dawnstar 138: Measured on 2026-11-15, TRAVELS-3D/measure/strip_rows-result.txt, through D3
    ///     2.3; not the exporter's output); Dawnstar's map 2 has a gate with every corner at Y within 0 to 138 (the same
    ///     measurement) and at Z 5040, its south edge (D3 6.2's retail statement, Inferred). Every map has four
    ///     diagnostics, the cards diagnostic fourth (the JAR's object tables read, so every map gets a card set,
    ///     Stormhold's camp one without a card that names its six people; Inferred from the opt-in object tests), and
    ///     every Dawnstar map a fifth, the flattened wall's (by the table the town's brick and the dungeons' ice draw
    ///     their side wall flattened; Stormhold's maps draw the game's strip), each within Shared's convert-summary
    ///     bound.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailMaps_ConvertAll(bool dawnstar)
    {
        var root = Root(dawnstar);
        var output = Path.Combine(_directory, dawnstar ? "dawnstar" : "stormhold");
        var wallHeight = dawnstar ? 138f : 140f;

        var result = await BethesdaSceneWorkflow.ConvertAsync(root, null, true, output,
            new ModelConvertOptions("glb"), null, memory: TravelsDungeonSceneModelReaderTests.AmpleMemory(),
            cancellationToken: Token);

        Assert.Equal(37, result.Items.Count);
        Assert.All(result.Items, static item => Assert.Equal(ModelItemOutcome.Converted, item.Outcome));
        var folder = Path.Combine(output, Path.GetFileNameWithoutExtension(root), "travels", "dungeon");
        for (var id = 1; id <= 37; id++)
        {
            var path = Path.Combine(folder, id.ToString(CultureInfo.InvariantCulture) + ".glb");
            var map = await TravelsDungeonSceneGlbTests.MapNodeAsync(path);
            var ceiling = Assert.Single(map.VisualChildren,
                static node => node.Name?.EndsWith(" ceiling (derived tile)", StringComparison.Ordinal) == true);
            Assert.All(TravelsDungeonSceneGlbTests.Positions(ceiling),
                position => Assert.Equal(wallHeight, position.Y));
            if (dawnstar && id == 2)
            {
                var walls = Assert.Single(map.VisualChildren,
                    static node => node.Name?.EndsWith(" walls", StringComparison.Ordinal) == true);
                var gate = Assert.Single(walls.Mesh!.Primitives, static primitive =>
                    primitive.Material?.Name?.StartsWith("gate (", StringComparison.Ordinal) == true);
                Assert.All(gate.GetVertexAccessor("POSITION").AsVector3Array(), static position =>
                {
                    Assert.Equal(5040f, position.Z);
                    Assert.InRange(position.Y, 0f, 138f);
                });
            }
        }

        await using var maps = TravelsDungeonSourceTests.Open(root);
        for (var id = 1; id <= 37; id++)
        {
            var document = await maps.BuildModelAsync(TravelsDungeonSourceTests.MapId(id), Token);
            // Both games draw a flattened side wall (Stormhold since November 18, 2026), so each map states it.
            Assert.Equal(5, document.Diagnostics.Count);
            Assert.Equal(TravelsSceneCards.Diagnostic, document.Diagnostics[3].Code);
            Assert.Equal(TravelsSceneDocuments.FlattenedWallDiagnostic, document.Diagnostics[4].Code);

            Assert.All(document.Diagnostics, diagnostic =>
            {
                Assert.True(diagnostic.Message.RetainedCharacterCount <= 2048,
                    $"map {id} {diagnostic.Code}: {diagnostic.Message.RetainedCharacterCount} characters");
                Assert.True(diagnostic.Message.TextNodeCount <= 64,
                    $"map {id} {diagnostic.Code}: {diagnostic.Message.TextNodeCount} text nodes");
            });
        }
    }

    /// <summary>For every retail map the served cells' SHA-256 is the document's source digest (consistency).</summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailCells_MatchTheModelDigest(bool dawnstar)
    {
        await using var maps = TravelsDungeonSourceTests.Open(Root(dawnstar));
        for (var id = 1; id <= 37; id++)
        {
            var path = TravelsDungeonSourceTests.MapId(id);
            var bytes = await TravelsDungeonSourceTests.BytesAsync(maps, path);
            Assert.True(TravelsDungeonSceneFormat.TryParse(bytes, out var cells), path);
            var document = await maps.BuildModelAsync(path, Token);
            Assert.NotNull(document.SourceProvenance);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(cells.Cells)), document.SourceProvenance.Sha256);
        }
    }

    /// <summary>The staged retail JAR of a game, or a skip naming it.</summary>
    private static string Root(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        if (dawnstar)
        {
            var dawnstarJar = RealAssetPaths.Travels.DawnstarJar();
            Assert.SkipWhen(dawnstarJar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar JAR"));
            return dawnstarJar!;
        }

        var stormholdJar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(stormholdJar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold JAR"));
        return stormholdJar!;
    }
}
