using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The sky dome end to end through the Oblivion PSP world source, over the zone Sky of
///     <see cref="OblivionPspPlacedObjectsTestData" />: the sky path's rules (placed-objects verifier VERDICT.txt claim 18,
///     <c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify</c>) as the model document carries them.
/// </summary>
/// <remarks>
///     The sky clump stores its atomics as 0 deferred alpha, 1 in place, 2 deferred additive, 3 an emitter. The dome the
///     game draws is the clump's clone, whose list is in stream order (TestOutput/psp-sky-dome-20261026/RE-walk-order.md),
///     so RpClumpRender walks 0, 1, 2, drawing the in-place atomic 1 as it comes and pushing 0 then 2; the flush that
///     follows at once draws the pushed atomics last in, first out (2, then 0). So the dome draws 1, 2, 0; the walk of a
///     clump read straight from the stream (reverse stream order) would draw 1, 0, 2, and a draw in stream order 0, 1, 2.
/// </remarks>
public sealed class OblivionPspSkyDomeTests
{
    private static readonly int[] SkyRoots = [0, 1];

    private static readonly int[] DomeChildren = [2, 3, 4];

    private static readonly string[] DrawOrder = ["CSkyDome 2 atomic 1", "CSkyDome 2 atomic 2", "CSkyDome 2 atomic 0"];

    /// <summary>
    ///     The dome is the scene's last root: a camera-centered sky subtree at the identity, whatever its entity's matrix (a
    ///     quarter turn) and its clump root's stored translation (0, 7, 0); its children are the three mesh atomics in the sky
    ///     path's draw order (see the type remarks), each at Lc, and the emitter has no node.
    /// </summary>
    [Fact]
    public async Task Sky_DrawsTheDomeCameraCenteredInTheSkyPathsOrder()
    {
        using var install = CreateSkyInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/sky", token);

        Assert.NotNull(model);
        Assert.Equal(SkyRoots, model.Scenes[model.DefaultSceneIndex].RootNodeIndices);
        Assert.Equal(5, model.Nodes.Count);
        var dome = model.Nodes[1];
        Assert.NotNull(dome.Presentation);
        Assert.True(dome.Presentation.IsSky);
        Assert.Equal(Matrix4x4.Identity, dome.LocalTransform);
        Assert.Equal(DomeChildren, dome.Children);
        Assert.Equal(DrawOrder, dome.Children.Select(child => model.Nodes[child].Name));
        Assert.All(dome.Children, child => Assert.Null(model.Nodes[child].Presentation));
        Assert.Equal(Matrix4x4.CreateTranslation(new Vector3(0, 1, 2)), model.Nodes[2].LocalTransform);
        Assert.Equal(Matrix4x4.CreateTranslation(SkyFrame1Translation), model.Nodes[3].LocalTransform);
        Assert.Equal(Matrix4x4.CreateTranslation(SkyFrame1Translation), model.Nodes[4].LocalTransform);

        var moss = MaterialOf(model, 2);
        Assert.Equal(("moss", SceneAlphaMode.Opaque, true), (moss.Name, moss.AlphaMode, moss.DoubleSided));
        // Atomic 2 is deferred additive (table entry 2): Additive since psp-zone-export; atomic 0, deferred alpha, stays
        // Blend, so the near miss "every dome atomic Additive" fails on the rock.
        var crate = MaterialOf(model, 3);
        Assert.Equal(("crate", SceneAlphaMode.Additive, false), (crate.Name, crate.AlphaMode, crate.DoubleSided));
        var rock = MaterialOf(model, 4);
        Assert.Equal(("rock", SceneAlphaMode.Blend, true), (rock.Name, rock.AlphaMode, rock.DoubleSided));
        Assert.All(new[] { moss, rock, crate }, static material => Assert.NotNull(material.Texture));
    }

    /// <summary>
    ///     The geometry reads the dome as the sky path draws it: E the identity (the entity's quarter turn discarded), never
    ///     hidden, every atomic unlit, the draw classes of the clump's plugins.
    /// </summary>
    [Fact]
    public async Task Sky_GeometryReadsTheDomeWithTheIdentityRoot()
    {
        using var install = CreateSkyInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/sky", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);

        Assert.NotNull(geometry);
        Assert.Empty(geometry.Objects.Placements);
        Assert.Empty(geometry.Objects.Holders);
        var dome = Assert.Single(geometry.Objects.SkyDomes);
        Assert.Equal(SkyGuid, dome.Model.Resource.Guid);
        Assert.Equal(Matrix4x4.Identity, dome.Placement);
        Assert.False(dome.IsHidden);
        Assert.Null(dome.Problem);
        Assert.Equal(4, dome.Atomics.Count);
        Assert.Equal(new[]
            {
                OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicDrawKind.InPlace, OblivionPspAtomicDrawKind.Deferred,
                OblivionPspAtomicDrawKind.Emitter
            },
            dome.Atomics.Select(static atomic => atomic.DrawClass.Kind));
        Assert.All(dome.Atomics, static atomic => Assert.False(atomic.Lighting.IsLit));
    }

    /// <summary>
    ///     The diagnostics and the native rows name the sky path: one dome with three drawn atomics (information), its
    ///     additive atomic among the additive count, its emitter among the emitters; the summary's sky rule read from the
    ///     code and the dome's row (entity 2, four atomics, three with a mesh, two deferred, one additive).
    /// </summary>
    [Fact]
    public async Task Sky_DiagnosticsAndNativeRowsNameTheSkyPath()
    {
        using var install = CreateSkyInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/sky", token);

        Assert.NotNull(model);
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        var messages = model.Diagnostics.ToDictionary(static diagnostic => diagnostic.Code,
            diagnostic => diagnostic.Message.Resolve(strings), StringComparer.Ordinal);
        Assert.StartsWith("1 sky dome(s) with 3 drawn atomic(s)", messages[OblivionPspPlacedObjectModel.SkyCode],
            StringComparison.Ordinal);
        Assert.StartsWith("1 placed atomic(s) blend additively", messages[OblivionPspPlacedObjectModel.AdditiveCode],
            StringComparison.Ordinal);
        Assert.Contains("drawn with Shared's additive blend", messages[OblivionPspPlacedObjectModel.AdditiveCode],
            StringComparison.Ordinal);
        Assert.Equal(SceneDiagnosticSeverity.Information, model.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.AdditiveCode).Severity);
        Assert.StartsWith("1 particle-emitter atomic(s)", messages[OblivionPspPlacedObjectModel.EmittersCode],
            StringComparison.Ordinal);

        var summary = Row(model, OblivionPspPlacedObjectNativeState.ObjectsKind);
        Assert.Equal("ReverseEngineered", (string)summary["sky"]!["provenance"]!);
        var dome = Assert.Single(summary["skyDomes"]!.AsArray())!;
        Assert.Equal((2, "Rws", 4, 3, 2, 1), ((int)dome[0]!, (string)dome[1]!, (int)dome[3]!, (int)dome[4]!,
            (int)dome[5]!, (int)dome[6]!));
        Assert.Equal(0, (int)summary["counts"]!["placements"]!);
    }

    /// <summary>A zone without a <c>CSkyDome</c> (Lamp) draws no sky subtree.</summary>
    [Fact]
    public async Task Lamp_HasNoSkySubtree()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/lamp", token);

        Assert.NotNull(model);
        Assert.DoesNotContain(model.Nodes, static node => node.Presentation?.IsSky == true);
    }

    /// <summary>
    ///     The draw order on its own, against the two rivals the type remarks name: the in-place atomics in the clone's walk
    ///     (stream order), then the deferred ones last in, first out.
    /// </summary>
    [Fact]
    public async Task SkyDrawOrder_InPlaceInTheWalkThenDeferredLastInFirstOut()
    {
        using var install = CreateSkyInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/sky", out var entry));
        var geometry = await source.LoadGeometryAsync(entry, token);
        Assert.NotNull(geometry);
        var dome = Assert.Single(geometry.Objects.SkyDomes);

        var order = OblivionPspPlacedObjectModel.SkyDrawOrder(
            dome.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh));

        Assert.Equal(new[] { 1, 2, 0 }, order.Select(static atomic => atomic.Index));
    }

    private static SceneMaterial MaterialOf(ModelDocument model, int node)
    {
        var mesh = model.Meshes[Assert.NotNull(model.Nodes[node].MeshIndex)];
        return model.Materials[Assert.NotNull(mesh.Primitives[0].MaterialIndex)];
    }

    private static JsonNode Row(ModelDocument model, string kind)
    {
        var row = Assert.Single(model.NativeStates, state => state.Kind == kind);
        var payload = JsonNode.Parse(row.PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }
}
