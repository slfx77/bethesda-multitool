using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The placed objects end to end through the Oblivion PSP world source, over the synthetic zones of
///     <see cref="OblivionPspPlacedObjectsTestData" />: the strict entry readers, the RWS top level, the clump reader, the
///     placement rules and the model document the scene draws, with its layer sets and native rows. The rules are the
///     placed-objects verifier's (<c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt</c>, section 5).
/// </summary>
/// <remarks>
///     Expected colors are the GE bytes the rules give, sRGB-decoded (Python, 2026-10-19): the lit lamp's
///     10 + 140 = 150 becomes 0.304987; the rivals 10 alone (normal left in model space) 0.003035 and 140 (lit by a world
///     light rule, unlit) 0.262251.
/// </remarks>
public sealed class OblivionPspPlacedObjectsSourceTests
{
    private static readonly int[] PropsRoots = [0, 1, 3, 5, 7, 9, 11, 13];

    private static readonly int[] DomeChildren = [14];

    private static readonly int[] HiddenNodes = [3, 4, 9, 10];

    private static readonly int[] TorchChildren = [8];

    private static readonly int[] GhostEditorMembers = [6];

    private static readonly string[] FxGroups = ["FX_Test"];

    private static readonly string[] PropsImages = ["rock", "moss", "crate"];

    private static readonly string[] PlacedNames = ["chest", "stash", "door", "torch", "dark", "both"];

    private static readonly bool[] PlacedHidden = [false, true, false, false, true, false];

    private static readonly OblivionPspPlacedModelKind[] PlacedKinds =
    [
        OblivionPspPlacedModelKind.Clump, OblivionPspPlacedModelKind.Clump, OblivionPspPlacedModelKind.Clump,
        OblivionPspPlacedModelKind.Rws, OblivionPspPlacedModelKind.Rws, OblivionPspPlacedModelKind.Clump
    ];

    /// <summary>
    ///     The model: the world (node 0) and one root per drawn placement, each at E with its atomics as children at Lc. The
    ///     chest's vertex 0 lands at (3, 0, 0), where each rival the verifier rejected lands elsewhere: the root's stored
    ///     matrix kept (3, 5, 0), E transposed (3, 0, 2), the order swapped (4, 0, 1). The door's command 4 hides nothing
    ///     (its reader ignores it); the stash (command 4) and "dark" (CSceneObject command 0 = 0) are only in the default-off
    ///     editor set; the torch draws its FIRST RWS's clump with no node for the emitter; "both" draws its CLUMP, not its
    ///     earlier RWS; the trigger box draws nothing; the sky dome is the last root, a camera-centered sky subtree at the
    ///     identity (its entity's matrix discarded) whose one child is fx's additive atomic (no node for the emitter). The
    ///     torch's and the dome's glows (table entry 2) draw Additive (psp-zone-export); the crate stays Opaque.
    /// </summary>
    [Fact]
    public async Task Props_PlacesEachDrawnPlacementAtLcTimesE()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/props", token);

        Assert.NotNull(model);
        Assert.Equal(PropsRoots, model.Scenes[model.DefaultSceneIndex].RootNodeIndices);
        Assert.Equal(15, model.Nodes.Count);
        Assert.Equal(8, model.Meshes.Count);
        Assert.Equal("CContainerBehaviour 'chest' 2", model.Nodes[1].Name);
        var dome = model.Nodes[13];
        Assert.Equal("CSkyDome 9", dome.Name);
        Assert.NotNull(dome.Presentation);
        Assert.True(dome.Presentation.IsSky);
        Assert.Equal(Matrix4x4.Identity, dome.LocalTransform);
        Assert.Equal(DomeChildren, dome.Children);
        Assert.Equal("CSkyDome 9 atomic 0", model.Nodes[14].Name);
        Assert.Null(model.Nodes[14].Presentation);
        Assert.Equal(SceneAlphaMode.Additive, MaterialOf(model, 14).AlphaMode);
        Assert.Equal(ChestPlacement, model.Nodes[1].LocalTransform);
        Assert.Equal(Matrix4x4.CreateTranslation(CrateAtomicTranslation), model.Nodes[2].LocalTransform);

        var vertex = MeshOf(model, 2).Primitives[0].Vertices[0].Position;
        var lc = model.Nodes[2].LocalTransform;
        var e = model.Nodes[1].LocalTransform;
        var root = Matrix4x4.CreateTranslation(CrateRootTranslation);
        Assert.Equal(Vector3.Zero, vertex);
        Assert.Equal(new Vector3(3, 0, 0), Vector3.Transform(vertex, lc * e));
        Assert.Equal(new Vector3(3, 5, 0), Vector3.Transform(vertex, lc * root * e));
        Assert.Equal(new Vector3(3, 0, 2), Vector3.Transform(vertex, lc * Transposed(e)));
        Assert.Equal(new Vector3(4, 0, 1), Vector3.Transform(vertex, e * lc));

        var editor = Assert.Single(model.LayerSets,
            static set => set.Id == OblivionPspWorldModelBuilder.EditorLayerSet);
        Assert.False(editor.DefaultOn);
        Assert.Equal(HiddenNodes, editor.Members);
        Assert.All(model.LayerSets.Where(static set => set.Id != OblivionPspWorldModelBuilder.EditorLayerSet),
            static set => Assert.Empty(set.Members));
        Assert.Equal("CDoor 'door' 4", model.Nodes[5].Name);

        Assert.Equal(TorchChildren, model.Nodes[7].Children);
        var glow = MaterialOf(model, 8);
        Assert.Equal("glow", glow.Name);
        Assert.Equal(SceneAlphaMode.Additive, glow.AlphaMode);
        Assert.True(glow.DoubleSided);
        Assert.Null(glow.Texture);
        Assert.Equal("CSceneObject 'both' 7 atomic 0", model.Nodes[12].Name);

        Assert.Equal(PropsImages, model.Images.Select(static image => image.Name));
        var crate = MaterialOf(model, 2);
        Assert.Equal("CRATE", crate.Name);
        Assert.Equal(SceneAlphaMode.Opaque, crate.AlphaMode);
        Assert.True(crate.DoubleSided && crate.Unlit);
        Assert.Equal(2, Assert.NotNull(crate.Texture).ImageIndex);
        Assert.Equal(4, model.Materials.Count);
        Assert.Equal(Vector4.One, MeshOf(model, 2).Primitives[0].Vertices[0].Color);
    }

    /// <summary>
    ///     The diagnostics name what is not drawn as the game draws it: the PI-only texture <c>glow</c> (the RWS's 0x23
    ///     dictionary is never bound), and, as information, the three additive atomics drawn with Shared's additive blend
    ///     (the torch's, dark's and the sky dome's), the two hidden placements, the three emitters and the one sky dome.
    ///     Near miss: the pre-switch text (a warning, "drawn as alpha blend") shares the opening words, so the severity and
    ///     the phrase only the new text holds discriminate (review R-16); no June 2006 subtractive warning here.
    /// </summary>
    [Fact]
    public async Task Props_DiagnosesWhatIsApproximatedOrNotDrawn()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/props", token);

        Assert.NotNull(model);
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        var messages = model.Diagnostics.ToDictionary(static diagnostic => diagnostic.Code,
            diagnostic => diagnostic.Message.Resolve(strings), StringComparer.Ordinal);
        Assert.Equal(5, messages.Count);
        Assert.Contains("texture 'glow' is not in this zone's own dictionaries",
            messages[OblivionPspPlacedObjectModel.TextureUnresolvedCode], StringComparison.Ordinal);
        Assert.StartsWith("3 placed atomic(s) blend additively", messages[OblivionPspPlacedObjectModel.AdditiveCode],
            StringComparison.Ordinal);
        Assert.Contains("drawn with Shared's additive blend", messages[OblivionPspPlacedObjectModel.AdditiveCode],
            StringComparison.Ordinal);
        Assert.DoesNotContain("drawn as alpha blend", messages[OblivionPspPlacedObjectModel.AdditiveCode],
            StringComparison.Ordinal);
        Assert.Equal(SceneDiagnosticSeverity.Information, model.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.AdditiveCode).Severity);
        Assert.False(messages.ContainsKey(OblivionPspPlacedObjectModel.SubtractiveCode));
        Assert.StartsWith("2 placement(s) are hidden at load", messages[OblivionPspPlacedObjectModel.HiddenCode],
            StringComparison.Ordinal);
        Assert.StartsWith("3 particle-emitter atomic(s)", messages[OblivionPspPlacedObjectModel.EmittersCode],
            StringComparison.Ordinal);
        Assert.StartsWith("1 sky dome(s) with 1 drawn atomic(s)", messages[OblivionPspPlacedObjectModel.SkyCode],
            StringComparison.Ordinal);
        Assert.Equal(SceneDiagnosticSeverity.Information, model.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.HiddenCode).Severity);
        Assert.Equal(SceneDiagnosticSeverity.Information, model.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.SkyCode).Severity);
    }

    /// <summary>
    ///     The geometry's placements follow the rules one by one: names, hidden flags, model kinds (the torch's model is the
    ///     FIRST RWS, fx, not fx2), the torch's atomics (deferred additive table 2, then the emitter), the RWS's top level
    ///     (its group, its PI dictionary counted and never bound) and the crate bound by the raster's own name.
    /// </summary>
    [Fact]
    public async Task Props_GeometryFollowsThePlacementRules()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/props", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);

        Assert.NotNull(geometry);
        var placements = geometry.Objects.Placements;
        Assert.Equal(PlacedNames, placements.Select(static placement => placement.Entity.Name));
        Assert.Equal(PlacedHidden, placements.Select(static placement => placement.IsHidden));
        Assert.Equal(PlacedKinds, placements.Select(static placement => placement.Model.Kind));
        Assert.All(placements, static placement => Assert.Null(placement.Problem));
        var torch = placements[3];
        Assert.Equal(FxGuid, torch.Model.Resource.Guid);
        Assert.Equal(new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.None,
            OblivionPspDeferralReason.BlendWord, OblivionPspAtomicDrawClass.AdditiveTable), torch.Atomics[0].DrawClass);
        Assert.Equal(OblivionPspAtomicDrawKind.Emitter, torch.Atomics[1].DrawClass.Kind);
        var stream = Assert.IsType<OblivionPspRwsStream>(torch.Stream);
        Assert.Equal(FxGroups, stream.Groups);
        Assert.Equal(1, stream.PiTextureDictionaries);
        var glow = Assert.Single(torch.Atomics[0].Materials).Texture;
        Assert.NotNull(glow);
        Assert.Null(glow.Texture);
        var crate = Assert.Single(placements[0].Atomics.Single().Materials);
        Assert.Equal("CRATE", crate.Material.Texture!.Name);
        Assert.Equal("crate", crate.Texture!.Texture!.Name);
        Assert.Equal(new (int, string, OblivionPspPlacementRole, OblivionPspPlacedModelKind)[]
            {
                (8, "AreaTriggerBox", OblivionPspPlacementRole.DataOnly, OblivionPspPlacedModelKind.Clump)
            },
            geometry.Objects.Holders.Select(static holder =>
                (holder.EntityOrdinal, holder.ClassName, holder.Role, holder.Kind)));
        var dome = Assert.Single(geometry.Objects.SkyDomes);
        Assert.Equal((9, "CSkyDome", OblivionPspPlacedModelKind.Rws),
            (dome.Entity.Ordinal, dome.Entity.ClassName, dome.Model.Kind));
        Assert.Equal(Matrix4x4.Identity, dome.Placement);
        Assert.False(dome.IsHidden);
        Assert.Equal(2, dome.Atomics.Count);
        Assert.Equal(OblivionPspAtomicDrawClass.AdditiveTable, dome.Atomics[0].DrawClass.BlendTable);
        Assert.Equal(OblivionPspAtomicDrawKind.Emitter, dome.Atomics[1].DrawClass.Kind);
        Assert.All(dome.Atomics, static atomic => Assert.False(atomic.Lighting.IsLit));
    }

    /// <summary>
    ///     The native rows count the placements (the hidden ones' atomics included, as the counts note says) and say what is
    ///     approximated or not carried; the torch's placement row keeps its RWS group and PI dictionary counts. The deferred
    ///     additive atomics are Additive, drawn by the game with depth writes off, so they are not in the
    ///     depth/in-place-blend row (the rival "every Blend or Additive atomic" would count them); the additive equation and
    ///     domain rows count the two placed ones and the pre-switch row blend/additive is gone; no table-0 atomic exists here.
    /// </summary>
    [Fact]
    public async Task Props_NativeRowsCountThePlacements()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/props", token);

        Assert.NotNull(model);
        var summary = Row(model, OblivionPspPlacedObjectNativeState.ObjectsKind);
        var counts = summary["counts"]!;
        Assert.Equal((6, 2, 0, 4, 2), ((int)counts["placements"]!, (int)counts["hidden"]!, (int)counts["notDrawn"]!,
            (int)counts["clump"]!, (int)counts["rws"]!));
        Assert.Equal((8, 6, 2, 2, 4, 0), ((int)counts["atomics"]!, (int)counts["meshAtomics"]!,
            (int)counts["deferred"]!, (int)counts["additive"]!, (int)counts["inPlace"]!, (int)counts["lit"]!));
        Assert.Equal(0, (int)counts["unrendered"]!);
        Assert.NotNull(summary["countsNote"]);
        Assert.Equal("ReverseEngineered", (string)summary["transform"]!["provenance"]!);
        Assert.Equal(2, Field(summary["approximated"]!, "blend/additive-equation"));
        Assert.Equal(2, Field(summary["approximated"]!, "blend/additive-domain"));
        Assert.DoesNotContain(summary["approximated"]!.AsArray(),
            static node => (string?)node!["field"] == "blend/additive");
        Assert.DoesNotContain(summary["approximated"]!.AsArray(),
            static node => (string?)node!["field"] == "blend/subtractive");
        Assert.DoesNotContain(summary["approximated"]!.AsArray(),
            static node => (string?)node!["field"] == "depth/in-place-blend");
        Assert.DoesNotContain(summary["approximated"]!.AsArray(),
            static node => (string?)node!["field"] == "blend/table0-inherited");
        Assert.Equal(2, Field(summary["uncarried"]!, "emitters"));
        Assert.Equal(2, Field(summary["uncarried"]!, "pi-dictionaries"));
        Assert.Single(summary["holders"]!.AsArray());
        var dome = Assert.Single(summary["skyDomes"]!.AsArray())!;
        Assert.Equal((9, 2, 1, 1, 1), ((int)dome[0]!, (int)dome[3]!, (int)dome[4]!, (int)dome[5]!, (int)dome[6]!));
        Assert.Equal("ReverseEngineered", (string)summary["sky"]!["provenance"]!);

        var placements = Row(model, OblivionPspPlacedObjectNativeState.PlacementsKind);
        Assert.Equal(6, (int)placements["total"]!);
        var torch = placements["rows"]![3]!;
        Assert.Equal("torch", (string)torch[2]!);
        Assert.Equal("FX_Test", (string)torch[14]![0]!);
        Assert.Equal((1, 1), ((int)torch[15]!, (int)torch[16]!));
        var atomics = Row(model, OblivionPspPlacedObjectNativeState.AtomicsKind);
        Assert.Equal(8, (int)atomics["total"]!);
    }

    /// <summary>
    ///     A lit geometry (0x20) gathers the zone's atomics-only lights (flags &amp; 1): the ambient's EMC (20 x 140 / 255,
    ///     truncated to 10) plus the directional light's DMC 140 at N . L = 1, its +Y normal turned to world -Z by the
    ///     placement, 150 in all. The unlit crate in the same zone stays the material color; no light reaches the world,
    ///     every light being atomics-only.
    /// </summary>
    [Fact]
    public async Task Lamp_LightsTheLitGeometryWithTheAtomicLights()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/lamp", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        Assert.All(geometry.SectorLighting, static sector => Assert.False(sector.IsLit));
        var lamp = geometry.Objects.Placements[0].Atomics.Single();
        Assert.True(lamp.Lighting.IsLit);
        Assert.Equal(new Vector3(LampAmbient / 255f), lamp.Lighting.Ambient);
        Assert.Equal(OblivionPspLight.Directional, Assert.Single(lamp.Lighting.HardwareLights).RenderWareType);
        Assert.False(geometry.Objects.Placements[1].Atomics.Single().Lighting.IsLit);

        var lit = MeshOf(model, 2).Primitives[0].Vertices;
        Assert.All(lit, static vertex =>
        {
            Assert.Equal(0.304987f, vertex.Color.X, 5);
            Assert.Equal(0.304987f, vertex.Color.Y, 5);
            Assert.Equal(0.304987f, vertex.Color.Z, 5);
            Assert.Equal(1f, vertex.Color.W);
        });
        Assert.Equal(Vector4.One, MeshOf(model, 4).Primitives[0].Vertices[0].Color);
        Assert.Equal(1, (int)Row(model, OblivionPspPlacedObjectNativeState.ObjectsKind)["counts"]!["lit"]!);
    }

    /// <summary>
    ///     The world render draws only atomics with rpATOMICRENDER (0x04; 0x1E43DC): the ghost's atomic stores flags 0x01, so
    ///     it is only in the default-off editor set while its placement, which nothing hides, is not; the native rows count
    ///     it and keep its stored flags, and an information diagnostic says so. The rival "stored flags are ignored" leaves
    ///     the editor set empty.
    /// </summary>
    [Fact]
    public async Task Lamp_KeepsAnUnrenderedAtomicInTheEditorSet()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/lamp", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var ghost = geometry.Objects.Placements[2];
        Assert.Equal("ghost", ghost.Entity.Name);
        Assert.False(ghost.IsHidden);
        var atomic = Assert.Single(ghost.Atomics);
        Assert.Equal(UnrenderedAtomicFlags, atomic.Atomic.Flags);
        Assert.False(atomic.IsRendered);
        Assert.True(geometry.Objects.Placements[0].Atomics.Single().IsRendered);
        Assert.Equal("CStaticObject 'ghost' 6 atomic 0", model.Nodes[6].Name);
        var editor = Assert.Single(model.LayerSets,
            static set => set.Id == OblivionPspWorldModelBuilder.EditorLayerSet);
        Assert.Equal(GhostEditorMembers, editor.Members);
        var summary = Row(model, OblivionPspPlacedObjectNativeState.ObjectsKind);
        Assert.Equal(1, (int)summary["counts"]!["unrendered"]!);
        var atomics = Row(model, OblivionPspPlacedObjectNativeState.AtomicsKind);
        Assert.Equal("0x00000001", (string)atomics["rows"]![2]![4]!);
        Assert.Equal("0x00000005", (string)atomics["rows"]![0]![4]!);
        Assert.Equal(SceneDiagnosticSeverity.Information, model.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.UnrenderedCode).Severity);
    }

    /// <summary>
    ///     An atomic drawn in place (here by the default callback: no 0xA06) is drawn by the game during the world pass with
    ///     depth writes on; the glass's material alpha 0x80 lowers it to Blend, which writes no depth in Shared, and the
    ///     approximated row depth/in-place-blend counts it (Props, whose Blend atomics are all deferred, has none).
    /// </summary>
    [Fact]
    public async Task Lamp_StatesTheInPlaceBlendDepthApproximation()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/lamp", token);

        Assert.NotNull(model);
        Assert.Equal("CStaticObject 'glass' 7 atomic 0", model.Nodes[8].Name);
        Assert.Equal(SceneAlphaMode.Blend, MaterialOf(model, 8).AlphaMode);
        var summary = Row(model, OblivionPspPlacedObjectNativeState.ObjectsKind);
        Assert.Equal(1, Field(summary["approximated"]!, "depth/in-place-blend"));
        Assert.Equal(1, (int)summary["counts"]!["defaultCallback"]!);
        Assert.Equal(0, (int)summary["counts"]!["deferred"]!);
    }

    /// <summary>
    ///     The Inspection panel counts the placed objects from the entities alone: Props' six placements of drawn classes
    ///     (two hidden at load), one camera-centered sky dome, and one other model holder (the trigger box).
    /// </summary>
    [Fact]
    public async Task Inspection_CountsThePlacedObjects()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var text = OblivionPspWorldInspection.PlacedObjects(source.CatalogResult!.Zones["props"]);

        Assert.Equal("6 placement(s) of drawn classes, 2 of them hidden at load (in the default-off scene.editor " +
                     "layer set); 1 sky dome(s), drawn camera-centered by the sky path; " +
                     "1 other entity(ies) attach a model not drawn here (data-only classes)",
            text);
    }

    private static SceneMesh MeshOf(ModelDocument model, int node)
    {
        return model.Meshes[Assert.NotNull(model.Nodes[node].MeshIndex)];
    }

    private static SceneMaterial MaterialOf(ModelDocument model, int node)
    {
        return model.Materials[Assert.NotNull(MeshOf(model, node).Primitives[0].MaterialIndex)];
    }

    private static Matrix4x4 Transposed(Matrix4x4 m)
    {
        var t = Matrix4x4.Transpose(m);
        return new Matrix4x4(t.M11, t.M12, t.M13, 0, t.M21, t.M22, t.M23, 0, t.M31, t.M32, t.M33, 0, m.M41, m.M42, m.M43,
            1);
    }

    private static int Field(JsonNode list, string field)
    {
        var item = Assert.Single(list.AsArray(), node => (string?)node!["field"] == field);
        return (int)item!["value"]!;
    }

    private static JsonNode Row(ModelDocument model, string kind)
    {
        var row = Assert.Single(model.NativeStates, state => state.Kind == kind);
        var payload = JsonNode.Parse(row.PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }
}
