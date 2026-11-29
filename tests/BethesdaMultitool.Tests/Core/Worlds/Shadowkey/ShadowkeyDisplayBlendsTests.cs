using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The world view's declaration of a Shadowkey zone's effect materials for Shared's display-encoded blend
///     (<see cref="ShadowkeyDisplayBlends" />), the clear every composed zone draws, and the screen background and
///     Inspection rows of a zone with effects. Synthetic documents carry the zone identity "shadowkey/zone/test" unless a
///     test says otherwise; composed documents are composed as <c>render classic-world</c> composes them
///     (<see cref="ComposeAsync" />) over the effects install of <see cref="ShadowkeyWorldEffectsTests" />. Each test names
///     the wrong implementation it catches.
/// </summary>
public sealed class ShadowkeyDisplayBlendsTests
{
    /// <summary>The source identity of a synthetic zone composition.</summary>
    private const string ZoneIdentity = "shadowkey/zone/test";

    /// <summary>The effects install's one zone.</summary>
    private const string AlphaEntry = "shadowkey/zone/alpha";

    /// <summary>A synthetic effect material's name (the name rule's form).</summary>
    private const string EffectA = "shadowkey.effect/global.spr#181/blend/2";

    /// <summary>A second synthetic effect material's name.</summary>
    private const string EffectB = "shadowkey.effect/global.spr#182/blend/2";

    /// <summary>The mode-0 call of ShadowkeyWorldBillboardSceneTests.AnOpaqueEffect_IsMasked_AndBringsNoMixSentence.</summary>
    private const string OpaqueCall = "Level.CreateEffect(3, 5, 0, 128, 640, 64, 128, 0, 256, 40);";

    /// <summary>The Inspection row of the effects install with the drawn call and the opaque call.</summary>
    private const string OneOfTwoOpaque =
        "1 of the 2 drawn effects are opaque (mode 0, or a mode-1 level the game draws unmixed): their material is " +
        "opaque or masked, not a Blend material, so it is not declared for the display-encoded mix and is drawn as it is";

    /// <summary>No layer set turned off.</summary>
    internal static readonly string[] NoHiddenSets = [];

    /// <summary>The effects' layer set turned off ("Effects at load" unticked).</summary>
    internal static readonly string[] EffectsHidden = [ShadowkeyBillboardDocuments.LayerSetId];

    private static readonly int[] RootZero = [0];
    private static readonly int[] RootOne = [1];
    private static readonly int[] ChildOne = [1];
    private static readonly int[] RootsZeroOne = [0, 1];
    private static readonly int[] RootsZeroToFour = [0, 1, 2, 3, 4];
    private static readonly int[] OnlyZero = [0];
    private static readonly int[] OnlyOne = [1];
    private static readonly int[] OnlyFour = [4];
    private static readonly int[] ZeroToThree = [0, 1, 2, 3];
    private static readonly bool[] PointSampling = [false, true];
    private static readonly bool[] TransparentPixels = [false, true];

    private static readonly ShadowkeyBillboardBlend[] DrawnBlends =
    [
        ShadowkeyBillboardBlend.Quarter, ShadowkeyBillboardBlend.Half, ShadowkeyBillboardBlend.ThreeQuarters,
        ShadowkeyBillboardBlend.Opaque
    ];

    /// <summary>A unit quad facing document -Y, with unit normals (the pose's legacy admission requires them).</summary>
    private static readonly SceneVertex[] Quad =
    [
        new(new Vector3(-1f, 0f, 2f), -Vector3.UnitY, Vector4.One, new Vector2(0f, 0f)),
        new(new Vector3(1f, 0f, 2f), -Vector3.UnitY, Vector4.One, new Vector2(1f, 0f)),
        new(new Vector3(1f, 0f, 0f), -Vector3.UnitY, Vector4.One, new Vector2(1f, 1f)),
        new(new Vector3(-1f, 0f, 0f), -Vector3.UnitY, Vector4.One, new Vector2(0f, 1f))
    ];

    /// <summary>
    ///     A reached Blend material that is not an effect's ("glass") selects nothing and reports nothing. Catches a
    ///     selection of every Blend material.
    /// </summary>
    [Fact]
    public void NoEffectMaterial_SelectsNothing()
    {
        var selection = ShadowkeyDisplayBlends.Select(GlassDocument(), 0);

        Assert.Empty(selection.Materials);
        Assert.Empty(selection.NotDeclared);
    }

    /// <summary>
    ///     Effect materials 0 and 1, only 1 on a mesh of a node the scene reaches (material 0 sits on a node no scene
    ///     names): [1]. Catches selecting every effect material, which Shared then refuses ("Every display-blend material
    ///     must occur in the selected scene").
    /// </summary>
    [Fact]
    public void AnEffectMaterialNoNodeReaches_IsLeftOut()
    {
        var selection = ShadowkeyDisplayBlends.Select(UnreachedDocument(), 0);

        Assert.Equal(OnlyOne, selection.Materials);
        Assert.Empty(selection.NotDeclared);
    }

    /// <summary>
    ///     Five reached effect materials: Mask, Opaque, Blend with transmission 0.5, Blend with a view-depth offset and a
    ///     plain Blend: only the plain one is declared, the four others are reported. Catches a filter on the alpha mode
    ///     alone (it would declare 2 and 3, which Shared refuses with NotSupportedException), or no filter.
    /// </summary>
    [Fact]
    public void AnEffectMaterialThatIsNotStockBlend_IsLeftOutAndReported()
    {
        var selection = ShadowkeyDisplayBlends.Select(NotStockDocument(), 0);

        Assert.Equal(OnlyFour, selection.Materials);
        Assert.Equal(ZeroToThree, selection.NotDeclared);
    }

    /// <summary>
    ///     Two nodes and meshes on one effect material give the ordinal once. Catches a list without distinct ordinals
    ///     (Shared throws ArgumentException on a repeated ordinal).
    /// </summary>
    [Fact]
    public void TwoBillboardsSharingOneMaterial_GiveOneOrdinal()
    {
        Assert.Equal(OnlyZero, ShadowkeyDisplayBlends.Select(SharedDocument(), 0).Materials);
    }

    /// <summary>
    ///     Scene 0 reaches material 0 and scene 1 material 1: each scene selects its own. Catches a walk over every node of
    ///     the document.
    /// </summary>
    [Fact]
    public void AnotherScenesMaterials_AreNotCounted()
    {
        var document = TwoScenesDocument();

        Assert.Equal(OnlyZero, ShadowkeyDisplayBlends.Select(document, 0).Materials);
        Assert.Equal(OnlyOne, ShadowkeyDisplayBlends.Select(document, 1).Materials);
    }

    /// <summary>
    ///     A root without a mesh (a composed placement's root) whose child holds the effect: [0]. Catches a selection that
    ///     counts only the roots' meshes.
    /// </summary>
    [Fact]
    public void AnEffectUnderAPlacementRoot_IsReached()
    {
        Assert.Equal(OnlyZero, ShadowkeyDisplayBlends.Select(PlacementRootDocument(), 0).Materials);
    }

    /// <summary>A scene index of -1 or the scene count throws. Catches an unchecked index.</summary>
    [Fact]
    public void TheSceneIndex_IsChecked()
    {
        var document = TwoScenesDocument();

        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyDisplayBlends.Select(document, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShadowkeyDisplayBlends.Select(document, document.Scenes.Count));
    }

    /// <summary>
    ///     The same reached effect material under the identity "redguard/map/x" and under no identity selects nothing and
    ///     keeps the view's own clear (null). Control: the zone identity selects [0]. Catches a selection keyed on the
    ///     material names alone, which would disagree with the clear about which documents are zones.
    /// </summary>
    [Fact]
    public void ANonZoneDocument_SelectsNothing_AndKeepsItsClear()
    {
        var redguard = ReachedDocument("redguard/map/x");
        var anonymous = ReachedDocument(null);

        Assert.Empty(ShadowkeyDisplayBlends.Select(redguard, 0).Materials);
        Assert.Empty(ShadowkeyDisplayBlends.Select(redguard, 0).NotDeclared);
        Assert.Empty(ShadowkeyDisplayBlends.Select(anonymous, 0).Materials);
        Assert.False(ShadowkeyDisplayBlends.FrameClear(redguard).HasValue);
        Assert.False(ShadowkeyDisplayBlends.FrameClear(anonymous).HasValue);
        Assert.False(ShadowkeyDisplayBlends.IsZoneComposition(redguard));
        Assert.Equal(OnlyZero, ShadowkeyDisplayBlends.Select(ReachedDocument(ZoneIdentity), 0).Materials);
    }

    /// <summary>
    ///     A zone composition clears to linear black with no material, with an effect material no node reaches and with a
    ///     reached one. Catches a clear keyed on the materials (revision 1's option 1, whose failure case cleared 0.04 gray).
    /// </summary>
    [Fact]
    public void EveryZoneComposition_ClearsToBlack()
    {
        Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(NoMaterialDocument()));
        Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(UnreachedDocument()));
        Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(ReachedDocument(ZoneIdentity)));
    }

    /// <summary>
    ///     For every synthetic document above (each of its scenes) and for the composed effects install shown and with
    ///     "Effects at load" hidden, at both texture filterings: the effect materials that pass IsStockBlend over the
    ///     instances Shared's own <see cref="ScenePoseEvaluator" /> builds for the scene equal the selection. Catches any
    ///     walk that differs from the instance domain Shared's ValidatePose checks (a node reached twice is harmless; a
    ///     node the pose does not select is not).
    /// </summary>
    [Fact]
    public async Task Select_EqualsThePoseInstanceDomain()
    {
        var token = TestContext.Current.CancellationToken;
        ModelDocument[] documents =
        [
            GlassDocument(), UnreachedDocument(), NotStockDocument(), SharedDocument(), TwoScenesDocument(),
            PlacementRootDocument(), ReachedDocument(ZoneIdentity), NoMaterialDocument()
        ];
        foreach (var document in documents)
        {
            for (var scene = 0; scene < document.Scenes.Count; scene++)
            {
                Assert.Equal(PoseMaterials(document, scene, token), ShadowkeyDisplayBlends.Select(document, scene).Materials);
            }
        }

        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        foreach (var pointSampled in PointSampling)
        {
            var shown = await ComposeAsync(source, AlphaEntry, NoHiddenSets, pointSampled, token);
            var hidden = await ComposeAsync(source, AlphaEntry, EffectsHidden, pointSampled, token);
            Assert.Single(PoseMaterials(shown, shown.DefaultSceneIndex, token));
            Assert.Equal(PoseMaterials(shown, shown.DefaultSceneIndex, token),
                ShadowkeyDisplayBlends.Select(shown, shown.DefaultSceneIndex).Materials);
            Assert.Equal(PoseMaterials(hidden, hidden.DefaultSceneIndex, token),
                ShadowkeyDisplayBlends.Select(hidden, hidden.DefaultSceneIndex).Materials);
        }
    }

    /// <summary>
    ///     The one place of the effect material (<see cref="ShadowkeyBillboardDocuments.Material" />) carries no source
    ///     material, so no palette light route covers an effect primitive, for every drawn blend with and without a
    ///     transparent pixel; IsStockBlend of that material equals IsDeclared of its blend, and a blend that draws nothing
    ///     is not declared. Catches a material a route would cover (Shared refuses a route over a declared material), and
    ///     IsDeclared out of step with Material.
    /// </summary>
    [Fact]
    public void EffectMaterials_CarryNoPaletteLightProgram()
    {
        foreach (var blend in DrawnBlends)
        {
            foreach (var transparent in TransparentPixels)
            {
                var material = ShadowkeyBillboardDocuments.Material(181, 1, blend, transparent);
                Assert.Null(material.Source);
                Assert.Equal(ShadowkeyDisplayBlends.IsDeclared(blend), ShadowkeyDisplayBlends.IsStockBlend(material));
            }
        }

        Assert.True(ShadowkeyDisplayBlends.IsDeclared(ShadowkeyBillboardBlend.Half));
        Assert.False(ShadowkeyDisplayBlends.IsDeclared(ShadowkeyBillboardBlend.Opaque));
        Assert.False(ShadowkeyDisplayBlends.IsDeclared(ShadowkeyBillboardBlend.NotDrawn));
    }

    /// <summary>
    ///     The effects install with the drawn call, composed as the capture composes it at both texture filterings: one
    ///     declared ordinal, named "shadowkey.effect/global.spr#3/blend/2", none left out, the clear black; with "Effects at
    ///     load" hidden nothing is declared and the clear stays black. Catches a declaration of a material no selected node
    ///     reaches (the hidden composition: Shared refuses the whole scene), and a clear that follows the effects.
    /// </summary>
    [Fact]
    public async Task TheComposedZone_DeclaresItsEffect_AndKeepsTheBlackWhenHidden()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);

        foreach (var pointSampled in PointSampling)
        {
            var shown = await ComposeAsync(source, AlphaEntry, NoHiddenSets, pointSampled, token);
            var selection = ShadowkeyDisplayBlends.Select(shown, shown.DefaultSceneIndex);
            var ordinal = Assert.Single(selection.Materials);
            Assert.Equal("shadowkey.effect/global.spr#3/blend/2", shown.Materials[ordinal].Name);
            Assert.Empty(selection.NotDeclared);
            Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(shown));

            var hidden = await ComposeAsync(source, AlphaEntry, EffectsHidden, pointSampled, token);
            Assert.Empty(ShadowkeyDisplayBlends.Select(hidden, hidden.DefaultSceneIndex).Materials);
            Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(hidden));
        }
    }

    /// <summary>
    ///     The drawn call beside the mode-0 call: the selection declares the blended effect's material and reports the
    ///     opaque one (named ".../blend/4", masked); the zone geometry's row "Effects not mixed" says so in words. With the
    ///     drawn call alone the row is absent. Catches the not-declared material kept for tests only (no Inspection row),
    ///     and a row in every zone.
    /// </summary>
    [Fact]
    public async Task AnOpaqueEffect_IsReportedInTheSelectionAndTheInspection()
    {
        var token = TestContext.Current.CancellationToken;
        using var both = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall, OpaqueCall);
        using var blended = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var bothSource = ShadowkeyWorldSource.Open(both.Root);
        await using var blendedSource = ShadowkeyWorldSource.Open(blended.Root);

        var composed = await ComposeAsync(bothSource, AlphaEntry, NoHiddenSets, false, token);
        var selection = ShadowkeyDisplayBlends.Select(composed, composed.DefaultSceneIndex);
        Assert.Equal("shadowkey.effect/global.spr#3/blend/2",
            composed.Materials[Assert.Single(selection.Materials)].Name);
        Assert.EndsWith("/blend/4", composed.Materials[Assert.Single(selection.NotDeclared)].Name,
            StringComparison.Ordinal);

        var rows = await GeometryRowsAsync(bothSource, token);
        Assert.Equal(OneOfTwoOpaque,
            Assert.Single(rows, static row => row.Key == ShadowkeyDisplayBlends.NotDeclaredRow).Value);
        var blendedRows = await GeometryRowsAsync(blendedSource, token);
        Assert.DoesNotContain(blendedRows, static row => row.Key == ShadowkeyDisplayBlends.NotDeclaredRow);
    }

    /// <summary>
    ///     A zone with a drawn effect declares no screen background (Shared refuses display blends over one) and its
    ///     Background row says the black is the view's ordinary clear; a zone whose only effect is not drawn (the unlisted
    ///     slot) and the unchanged install keep the one shared black clear and its summary, with no "Effects not mixed" row.
    ///     Catches a kept screen background, a decision on any effect rather than a drawn one, and the row "none: the
    ///     view's own clear color".
    /// </summary>
    [Fact]
    public async Task AZoneWithEffects_DeclaresNoScreenBackground()
    {
        var token = TestContext.Current.CancellationToken;
        using var effects = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        using var unlisted = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.UnlistedCall);
        using var plain = ShadowkeyWorldTestData.CreateInstall();
        await using var effectsSource = ShadowkeyWorldSource.Open(effects.Root);
        await using var unlistedSource = ShadowkeyWorldSource.Open(unlisted.Root);
        await using var plainSource = ShadowkeyWorldSource.Open(plain.Root);

        var effectsScene = await AlphaSceneAsync(effectsSource, token);
        Assert.Null(effectsScene.Document.ScreenBackground);
        Assert.Equal(ShadowkeyWorldSceneBuilder.FrameClearAsClearSummary,
            Row(await GeometryRowsAsync(effectsSource, token), "Background"));

        var unlistedScene = await AlphaSceneAsync(unlistedSource, token);
        Assert.Same(ShadowkeyWorldSceneBuilder.FrameClear, unlistedScene.Document.ScreenBackground);

        var plainScene = await AlphaSceneAsync(plainSource, token);
        Assert.Same(ShadowkeyWorldSceneBuilder.FrameClear, plainScene.Document.ScreenBackground);
        var plainRows = await GeometryRowsAsync(plainSource, token);
        Assert.Equal(ShadowkeyWorldSceneBuilder.FrameClearSummary, Row(plainRows, "Background"));
        Assert.DoesNotContain(plainRows, static row => row.Key == ShadowkeyDisplayBlends.NotDeclaredRow);
    }

    /// <summary>
    ///     Composes an entry's scene as <c>render classic-world</c> composes it (ClassicWorldNativeCapture.ComposeAsync,
    ///     restated): the plan with the presenter's excluded states and ceiling; each distinct model loaded once, its layer
    ///     sets lowered with <paramref name="hidden" /> turned off, point sampled when asked, its source forms lowered and
    ///     its palette light streams restored; one placement per planned placement whose model loaded, named by the shared
    ///     placement-name contract; the composer over the document's units, no basis and the entry id as source identity.
    /// </summary>
    /// <param name="source">An open source.</param>
    /// <param name="entryId">The entry.</param>
    /// <param name="hidden">The layer sets turned off.</param>
    /// <param name="pointSampled">Whether faithful point sampling is selected.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The composed document.</returns>
    internal static async Task<ModelDocument> ComposeAsync(ShadowkeyWorldSource source, string entryId,
        string[] hidden, bool pointSampled, CancellationToken token)
    {
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry), entryId);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        var plan = WorldSceneCompositionPlan.Create(document,
            WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn,
            WorldSceneCompositionPlan.DefaultMaximumPlacements, token);
        Assert.False(plan.IsRefused, plan.States.ToString());
        var content = document.Content;
        Assert.NotNull(content);
        HashSet<string>? hiddenSets = hidden.Length == 0 ? null : new HashSet<string>(hidden, StringComparer.Ordinal);
        var models = new ModelDocument?[plan.ModelKeys.Count];
        for (var model = 0; model < models.Length; model++)
        {
            if (await content.LoadModelAsync(plan.ModelKeys[model], token) is not { } loaded)
            {
                continue;
            }

            var lowering = WorldSceneLayerLowering.Lower(loaded, plan.ModelKeys[model], hiddenSets, token);
            var shown = pointSampled
                ? WorldSceneTextureFiltering.PointSample(lowering.Document, token)
                : lowering.Document;
            var lowered = WorldSceneSourceLowering.Lower(shown, plan.ModelKeys[model], token);
            models[model] = WorldScenePaletteLightStreams.Restore(lowered, token);
        }

        var placements = new List<ModelScenePlacement>(plan.PlacementCount);
        for (var placement = 0; placement < plan.PlacementCount; placement++)
        {
            if (models[plan.ModelIndices[placement]] is not { } model)
            {
                continue;
            }

            var instance = document.Instances[plan.InstanceIndices[placement]];
            placements.Add(new ModelScenePlacement(WorldScenePlacementName.Format(instance.Id, placement), model,
                instance.Transform));
        }

        Assert.NotEmpty(placements);
        var name = string.IsNullOrWhiteSpace(entry.Label) ? entry.Id : entry.Label;
        return ModelSceneComposer.Compose(name, placements, document.Units, null, entry.Id, token).Document;
    }

    /// <summary>
    ///     The effect materials that pass IsStockBlend over the instances Shared's pose builds for a scene (the domain its
    ///     ValidatePose reads: the material of each instance's mesh primitive), distinct and ascending. The evaluator
    ///     retains source geometry and materials, so a composed zone with palette light programs is admitted; the instance
    ///     domain does not depend on that choice.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="sceneIndex">The scene.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The ordinals.</returns>
    internal static int[] PoseMaterials(ModelDocument document, int sceneIndex, CancellationToken token)
    {
        var evaluator = ScenePoseEvaluator.CreateRetainingSourceGeometry(document, true, token);
        var workspace = evaluator.CreateWorkspace(sceneIndex, token);
        return workspace.Instances
            .Select(instance => document.Meshes[instance.MeshIndex].Primitives[instance.PrimitiveIndex].MaterialIndex)
            .OfType<int>()
            .Where(index => ShadowkeyBillboardDocuments.IsEffectMaterial(document.Materials[index]) &&
                            ShadowkeyDisplayBlends.IsStockBlend(document.Materials[index]))
            .Distinct()
            .Order()
            .ToArray();
    }

    private static async Task<ShadowkeyWorldSceneResult> AlphaSceneAsync(ShadowkeyWorldSource source,
        CancellationToken token)
    {
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(AlphaEntry, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        return scene;
    }

    /// <summary>The rows of alpha's zone geometry element.</summary>
    private static async Task<IReadOnlyList<KeyValuePair<string, string>>> GeometryRowsAsync(
        ShadowkeyWorldSource source, CancellationToken token)
    {
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(AlphaEntry, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var details = ShadowkeyWorldInspection.ScenePresentation(entry, scene)
            .DescribeElement!(ShadowkeyWorldLegend.GeometryElement);
        Assert.NotNull(details);
        return details.Properties;
    }

    private static string Row(IReadOnlyList<KeyValuePair<string, string>> rows, string key)
    {
        return Assert.Single(rows, row => row.Key == key).Value;
    }

    /// <summary>A reached Blend material that is not an effect's.</summary>
    private static ModelDocument GlassDocument()
    {
        return Document([Scene(RootZero)], [Node("glass", 0)], [Mesh("glass", 0)], [Blend("glass")]);
    }

    /// <summary>Effect materials 0 and 1; node 0 (the scene's root) uses 1, node 1 (no scene's root) uses 0.</summary>
    private static ModelDocument UnreachedDocument()
    {
        return Document([Scene(RootZero)], [Node("reached", 0), Node("unreached", 1)],
            [Mesh("reached", 1), Mesh("unreached", 0)], [Blend(EffectA), Blend(EffectB)]);
    }

    /// <summary>Five reached effect materials: Mask, Opaque, transmissive Blend, offset Blend, plain Blend.</summary>
    private static ModelDocument NotStockDocument()
    {
        SceneMaterial[] materials =
        [
            new("shadowkey.effect/global.spr#181/blend/4", Vector4.One, alphaMode: SceneAlphaMode.Mask),
            new("shadowkey.effect/global.spr#182/blend/4", Vector4.One),
            new("shadowkey.effect/global.spr#183/blend/2", new Vector4(1f, 1f, 1f, .5f), alphaMode: SceneAlphaMode.Blend)
            {
                TransmissionFactor = .5f
            },
            new("shadowkey.effect/global.spr#184/blend/2", new Vector4(1f, 1f, 1f, .5f), alphaMode: SceneAlphaMode.Blend)
            {
                RenderState = new SceneRenderState(viewDepthOffset: new SceneViewDepthOffset(1, 0, 0))
            },
            Blend("shadowkey.effect/global.spr#185/blend/2")
        ];
        return Document([Scene(RootsZeroToFour)],
            [Node("mask", 0), Node("opaque", 1), Node("transmission", 2), Node("offset", 3), Node("plain", 4)],
            [Mesh("mask", 0), Mesh("opaque", 1), Mesh("transmission", 2), Mesh("offset", 3), Mesh("plain", 4)],
            materials);
    }

    /// <summary>Two nodes and meshes on one effect material.</summary>
    private static ModelDocument SharedDocument()
    {
        return Document([Scene(RootsZeroOne)], [Node("first", 0), Node("second", 1)],
            [Mesh("first", 0), Mesh("second", 0)], [Blend(EffectA)]);
    }

    /// <summary>Scene 0 reaches node 0 (material 0), scene 1 node 1 (material 1).</summary>
    private static ModelDocument TwoScenesDocument()
    {
        return Document([Scene(RootZero), Scene(RootOne)], [Node("first", 0), Node("second", 1)],
            [Mesh("first", 0), Mesh("second", 1)], [Blend(EffectA), Blend(EffectB)]);
    }

    /// <summary>A root without a mesh whose one child holds the effect.</summary>
    private static ModelDocument PlacementRootDocument()
    {
        return Document([Scene(RootZero)], [Node("placement", null, ChildOne), Node("effect", 0)],
            [Mesh("effect", 0)], [Blend(EffectA)]);
    }

    /// <summary>One reached effect material under a given source identity.</summary>
    private static ModelDocument ReachedDocument(string? identity)
    {
        return Document([Scene(RootZero)], [Node("effect", 0)], [Mesh("effect", 0)], [Blend(EffectA)], identity);
    }

    /// <summary>A zone composition with no material at all.</summary>
    private static ModelDocument NoMaterialDocument()
    {
        return Document([Scene(RootZero)], [Node("plain", 0)], [Mesh("plain", null)], []);
    }

    private static ModelDocument Document(SceneDefinition[] scenes, SceneNode[] nodes, SceneMesh[] meshes,
        SceneMaterial[] materials, string? identity = ZoneIdentity)
    {
        return new ModelDocument("test", "test", scenes, nodes, meshes, materials, sourceIdentity: identity);
    }

    private static SceneDefinition Scene(int[] roots)
    {
        return new SceneDefinition("scene", roots);
    }

    private static SceneNode Node(string name, int? mesh, int[]? children = null)
    {
        return new SceneNode(name, Matrix4x4.Identity, children, meshIndex: mesh);
    }

    private static SceneMesh Mesh(string name, int? material)
    {
        return new SceneMesh(name,
            [new ScenePrimitive(name, Quad, ShadowkeyBillboardDocuments.QuadIndices, materialIndex: material)]);
    }

    private static SceneMaterial Blend(string name)
    {
        return new SceneMaterial(name, new Vector4(1f, 1f, 1f, .5f), alphaMode: SceneAlphaMode.Blend);
    }
}
