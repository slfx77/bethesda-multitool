using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using GltfAlphaMode = SharpGLTF.Schema2.AlphaMode;
using GltfModelRoot = SharpGLTF.Schema2.ModelRoot;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Which pinned actor reaches which production EGT site, counted per game (plan slice A11, package 1; opt-in with
///     <c>RUN_BUCKET_B=1</c>). The EGT pixel baseline of <c>TestOutput/egt-baseline-procedure-20261010</c> judges the strict
///     EGT reader only where an actor's render actually passes through an EGT site, so this class pins that reach: a
///     change that stops an actor reaching a site (a new Map0 preference, a moved texture key, a site that stops reading)
///     fails here instead of leaving the pixel comparison silently blind to it.
///     <para>
///         Every EGT read the products reach happens inside <see cref="NpcCompositionPlanner.CreatePlan" />, which
///         <c>render npc</c> (CPU and GPU), <c>export npc</c> and the Actors tab share, and each site caches its read in
///         <see cref="NpcCompositionCaches.EgtFiles" /> under the requested path, so the cache keys say which EGT files
///         were requested and the plan's effective texture paths say which site output each slot draws:
///     </para>
///     <list type="bullet">
///         <item>
///             Head: <c>NpcCompositionPlanner.BuildHeadPlan</c>'s generated-head loader and
///             <see cref="NpcHeadTextureComposer.Resolve" />, in every game and both recipes. A stock Oblivion actor whose
///             FaceGenMap0 ships (<c>textures\faces\oblivion.esm\&lt;id&gt;_0.dds</c>, 1,977 of the 2,482 NPC_ records)
///             takes that authored delta instead and never requests its head EGT; so does a Fallout 3 or New Vegas
///             actor whose facemod ships (<c>textures\characters\facemods\&lt;plugin&gt;\&lt;id&gt;_0.dds</c>).
///             One Fallout 3 and one New Vegas actor whose record names a facemod that no archive ships generate
///             their face from the head EGT with the engine recipe and record the missing file and the FaceGenMap1
///             they baked.
///         </item>
///         <item>Ear (Oblivion only): the planner's ear branch and <see cref="NpcEarTextureComposer.Resolve" />.</item>
///         <item>
///             Fallout body (every game but Oblivion, full body only): <c>NpcCompositionPlanner.ApplyBodyEgtMorphs</c>
///             and <see cref="NpcMeshHelpers.ApplyBodyEgtMorph" />: the upper body and the left hand, which both hands
///             draw; the right hand is composed and injected but no plan field refers to it.
///         </item>
///         <item>
///             Oblivion body (full body only): <c>OblivionNpcBodyTextureComposer.Compose</c>, the sex-specific upper-body
///             EGT plus <c>body.egt</c> for the lower body, hands, feet and tail atlases.
///         </item>
///     </list>
///     <para>
///         The export route reads no EGT of its own: the plan-based <c>NpcExportHeadAssembler.AddHeadContent</c> consumes
///         the head and ear outputs (checked here for every actor, together with the CPU head model), and the only
///         EGT reads inside the export assemblers, the settings overload of <c>AddHeadContent</c> (head and ear) and
///         <c>NpcExportBodyAssembler.ApplyBodyEgtMorphs</c>, have no caller in the products, the tests or the tools, so no
///         actor can reach them.
///     </para>
///     <para>
///         Controls, so a reach cannot be claimed vacuously: each site's output texture must DIFFER from the same slot
///         of the same plan built with EGT off (<see cref="NpcCompositionOptions.ApplyEgt" /> false, the option
///         <c>--no-egt</c> sets), which reads no EGT at all (its cache stays empty); and building the head model and the
///         export scene must request no further EGT path. The Fallout 3 and New Vegas export scene is also written as
///         a GLB, whose teeth must carry the engine's alpha test.
///     </para>
///     <para>
///         Expected paths were MEASURED on 2026-10-10 with read-only Python over the installed masters and archives
///         (<c>TestOutput/egt-baseline-procedure-20261010/measure</c>): RACE head, ear and body parts, every derived EGT
///         path and the archive holding it, the base textures, and which NPC_ records ship a FaceGenMap0. Nothing here was
///         read back out of the code under test. The two Fallout actors without a facemod were MEASURED on 2026-12-08
///         the same way: no BSA beside the master (and no loose <c>textures\characters\facemods</c> folder) holds
///         their facemod, their FGTS carries 50 nonzero values, and of the male detail textures beside
///         <c>textures\characters\male\headhuman.dds</c> only Fallout 3 ships <c>headhumanm10.dds</c>.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class EgtSiteReachRetailTests
{
    private const string MaleDirectory = @"meshes\characters\_male\";
    private const string BodyEgt = MaleDirectory + "body.egt";

    /// <summary>The Fallout 3 and New Vegas head EGT of the adult human races (RACE INDX 0 MODL HeadHuman).</summary>
    private const string FalloutHumanHeadEgt = @"meshes\Characters\Head\HeadHuman.egt";

    /// <summary>
    ///     New Vegas: the four actors of the EGM production switch, the A1 capture and the A5 parity gate, then
    ///     188MercA. The four ship a facemod (<c>textures\characters\facemods\falloutnv.esm\&lt;id&gt;_0.dds</c> in
    ///     <c>Fallout - Textures.bsa</c>), so their heads take it and request no head EGT. 188MercA (male Caucasian, no
    ///     Use Traits template) names <c>000E6652_0.dds</c>, which no archive ships, so his face is generated; New
    ///     Vegas ships no male detail texture, so it takes the default FaceGenMap1 tile.
    /// </summary>
    private static readonly ReachActor[] NewVegasActors =
    [
        new(0x00092BD2u, "CraigBoone", null, null, FalloutBodyEgts("body.egt", "male")),
        new(0x00104E84u, "GSSunnySmiles", null, null, FalloutBodyEgts("body.egt", "female")),
        new(0x00104C7Fu, "GSEasyPete", null, null, FalloutBodyEgts("upperbodyhumanold.egt", "old")),
        new(0x000E60EFu, "RaulTejada", null, null, FalloutBodyEgts("upperbodyhumanghoul.egt", "ghoul")),
        new(0x000E6652u, "188MercA", FalloutHumanHeadEgt, null, FalloutBodyEgts("body.egt", "male"),
            @"textures\characters\facemods\falloutnv.esm\000E6652_0.dds")
    ];

    /// <summary>
    ///     Fallout 3: the actor of A2 and A5, and CG04Butch. LucasSimms's facemod ships
    ///     (<c>textures\characters\facemods\fallout3.esm\00000a60_0.dds</c>), so his head takes it. CG04Butch (male
    ///     Caucasian, no Use Traits template) names <c>000230DC_0.dds</c>, which no archive ships, so his face is
    ///     generated and bakes the shipped male detail texture <c>headhumanm10.dds</c> as its FaceGenMap1.
    /// </summary>
    private static readonly ReachActor[] Fallout3Actors =
    [
        new(0x00000A60u, "LucasSimms", null, null, FalloutBodyEgts("body.egt", "male")),
        new(0x000230DCu, "CG04Butch", FalloutHumanHeadEgt, null, FalloutBodyEgts("body.egt", "male"),
            @"textures\characters\facemods\fallout3.esm\000230DC_0.dds", "headhumanm10.dds")
    ];

    /// <summary>
    ///     Oblivion: Mazoga (female Orc; her Map0 ships, so her head takes it), M'raaj-Dar (male Khajiit, Map0 ships, the
    ///     only tail atlas) and Haskill (male Breton, no Map0 ships for him, so his head is generated from the EGT).
    /// </summary>
    private static readonly ReachActor[] OblivionActors =
    [
        new(0x00085969u, "MazogatheOrc", null, @"meshes\Characters\Orc\EarsOrc.egt", OblivionBodyEgts(true)),
        new(0x00023E35u, "MraajDar", null, @"meshes\Characters\Khajiit\EarsKhajiit.egt", OblivionBodyEgts(false)),
        new(0x000133C0u, "SEHaskill", @"meshes\Characters\Imperial\HeadHuman.egt",
            @"meshes\Characters\Imperial\EarsHuman.egt", OblivionBodyEgts(false))
    ];

    /// <summary>
    ///     New Vegas: the four actors with a shipped facemod draw it in both recipes instead of reaching the head site;
    ///     188MercA, whose facemod is missing, reaches the head site in both; all five reach the Fallout body site in
    ///     the full-body recipe.
    /// </summary>
    [Fact]
    public async Task FalloutNewVegas_FiveActors_ReachTheFalloutBodySite_AndMercATheHeadSite()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));

        var reach = await ObserveGameAsync(master, BethesdaGame.FalloutNewVegas, NewVegasActors,
            TestContext.Current.CancellationToken);

        Assert.Equal(new SiteCounts(Head: 2, ShippedMap0Head: 8, Ear: 0, FalloutBody: 5, OblivionBody: 0), reach);
    }

    /// <summary>
    ///     Fallout 3: LucasSimms draws his shipped facemod in both recipes; CG04Butch, whose facemod is missing,
    ///     reaches the head site in both; both reach the Fallout body site in the full body.
    /// </summary>
    [Fact]
    public async Task Fallout3_TwoActors_ReachTheFalloutBodySite_AndButchTheHeadSite()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        var reach = await ObserveGameAsync(master, BethesdaGame.Fallout3, Fallout3Actors,
            TestContext.Current.CancellationToken);

        Assert.Equal(new SiteCounts(Head: 2, ShippedMap0Head: 2, Ear: 0, FalloutBody: 2, OblivionBody: 0), reach);
    }

    /// <summary>
    ///     Oblivion: all three actors reach the ear site in both recipes and the Oblivion body site in the full body; only
    ///     Haskill, who ships no FaceGenMap0, reaches the head site, while Mazoga and M'raaj-Dar draw their shipped Map0.
    /// </summary>
    [Fact]
    public async Task Oblivion_ThreeActors_ReachTheEarAndOblivionBodySites_AndHaskillTheHeadSite()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Oblivion.esm"));

        var reach = await ObserveGameAsync(master, BethesdaGame.Oblivion, OblivionActors,
            TestContext.Current.CancellationToken);

        Assert.Equal(new SiteCounts(Head: 2, ShippedMap0Head: 4, Ear: 6, FalloutBody: 0, OblivionBody: 3), reach);
    }

    /// <summary>Builds every pinned actor of one game in both recipes and returns how often each site was reached.</summary>
    private static async Task<SiteCounts> ObserveGameAsync(string master, BethesdaGame game, ReachActor[] actors,
        CancellationToken cancellationToken)
    {
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0 || archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage($"The meshes and textures archives beside {Path.GetFileName(master)}"));

        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var records = loaded.RawResult.EsmRecords ??
                      throw new InvalidOperationException("Retail record descriptors are missing.");
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var index = NpcAppearanceIndexBuilder.Build(new MmfMemoryAccessor(accessor), loaded.RawResult.FileSize,
            records.MainRecords, records.BigEndianRecords > 0, records.Game, cancellationToken: cancellationToken);
        var factory = new NpcAppearanceFactory(index);

        using var meshes = MeshArchiveSet.Open(archives.MeshesBsaPaths[0],
            archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null);
        using var withEgt = new NifTextureResolver(archives.TexturesBsaPaths);
        using var withoutEgt = new NifTextureResolver(archives.TexturesBsaPaths);
        using var headMeshes = NpcRenderModelCache.CreateHeadMeshCache();
        var context = new GameContext(meshes, withEgt, withoutEgt, new NpcRenderModelCache(headMeshes));

        var total = new SiteCounts(0, 0, 0, 0, 0);
        foreach (var actor in actors)
        {
            var npc = factory.Build(actor.FormId, Assert.Contains(actor.FormId, index.Npcs),
                Path.GetFileName(master));
            Assert.Equal(actor.EditorId, npc.EditorId);
            Assert.Equal(game, npc.Game);
            Assert.NotNull(npc.FaceGenTextureCoeffs);
            foreach (var headOnly in new[] { true, false })
            {
                cancellationToken.ThrowIfCancellationRequested();
                total += ObserveRecipe(npc, actor, headOnly, context);
            }
        }

        return total;
    }

    /// <summary>One actor in one recipe: the plan with EGT on against the same plan with EGT off, site by site.</summary>
    private static SiteCounts ObserveRecipe(NpcAppearance npc, ReachActor actor, bool headOnly, GameContext context)
    {
        var label = $"{actor.EditorId} 0x{actor.FormId:X8} {(headOnly ? "head only" : "full body")}";
        var withCaches = new NpcCompositionCaches();
        var withPlan = NpcCompositionPlanner.CreatePlan(npc, context.Meshes, context.WithEgt, withCaches,
            new NpcCompositionOptions { HeadOnly = headOnly, IncludeWeapon = false });
        var egtOn = SlotSamples.Capture(withPlan, context.WithEgt, npc);
        var withoutCaches = new NpcCompositionCaches();
        var withoutPlan = NpcCompositionPlanner.CreatePlan(npc, context.Meshes, context.WithoutEgt, withoutCaches,
            new NpcCompositionOptions { HeadOnly = headOnly, IncludeWeapon = false, ApplyEgt = false });
        var egtOff = SlotSamples.Capture(withoutPlan, context.WithoutEgt, npc);

        Assert.Empty(withoutCaches.EgtFiles);
        var requested = withCaches.EgtFiles.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expected = actor.ExpectedRequests(headOnly);
        Assert.True(expected.SetEquals(requested),
            $"{label}: requested EGT paths [{string.Join(", ", requested.Order(StringComparer.Ordinal))}], " +
            $"expected [{string.Join(", ", expected.Order(StringComparer.Ordinal))}].");

        var reach = AssertHeadSite(npc, actor, withPlan, context.WithEgt, egtOn, egtOff, label)
                    + AssertEarSite(npc, actor, withPlan, egtOn, egtOff, label)
                    + AssertBodySite(npc, headOnly, withPlan, withoutPlan, egtOn, egtOff, label);
        if (headOnly)
        {
            AssertConsumersDrawTheHeadOutputs(withPlan, context, withCaches, requested, label);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{label}: requested [{string.Join(", ", requested.Order(StringComparer.OrdinalIgnoreCase))}]; " +
            $"head {withPlan.Head.EffectiveHeadTextureSource}; reached {reach}");
        return reach;
    }

    /// <summary>
    ///     The head site: a generated head draws the face key and differs from the EGT-off head; an actor whose Map0
    ///     or facemod ships draws that authored delta instead and requested no head EGT (already checked by the
    ///     request set). A generated Fallout 3 or New Vegas face whose facemod is missing says so in its source and
    ///     its recorded recipe.
    /// </summary>
    private static SiteCounts AssertHeadSite(NpcAppearance npc, ReachActor actor, NpcCompositionPlan plan,
        NifTextureResolver resolver, SlotSamples egtOn, SlotSamples egtOff, string label)
    {
        if (actor.HeadEgt is null)
        {
            Assert.Equal(NpcHeadTextureSource.AuthoredMap0, plan.Head.EffectiveHeadTextureSource);
            return new SiteCounts(0, 1, 0, 0, 0);
        }

        var expectedSource = actor.MissingFaceMod is null
            ? NpcHeadTextureSource.GeneratedEgt
            : NpcHeadTextureSource.GeneratedEgtFaceModMissing;
        Assert.Equal(expectedSource, plan.Head.EffectiveHeadTextureSource);
        var faceKey = NpcTextureHelpers.BuildNpcFaceEgtTextureKey(npc);
        Assert.Equal(faceKey, plan.Head.EffectiveHeadTexturePath);
        AssertDiffer(egtOn.Head, egtOff.Head, $"{label}: head texture, EGT on against EGT off");
        if (npc.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            AssertFalloutHeadRecipe(actor, resolver.GeneratedInput(faceKey)?.Recipe);
        }

        return new SiteCounts(1, 0, 0, 0, 0);
    }

    /// <summary>
    ///     The recipe a generated Fallout 3 or New Vegas face records: the facemod the record names but no archive
    ///     ships, then the FaceGenMap1 it baked, the shipped age detail texture or else the manager's default tile.
    /// </summary>
    private static void AssertFalloutHeadRecipe(ReachActor actor, string? recipe)
    {
        Assert.NotNull(recipe);
        Assert.StartsWith("FaceGen EGT (", recipe, StringComparison.Ordinal);
        if (actor.MissingFaceMod is { } faceMod)
        {
            Assert.Contains($"; facemod {faceMod} not found", recipe, StringComparison.OrdinalIgnoreCase);
        }

        if (actor.FalloutDetailTexture is { } detailTexture)
        {
            Assert.Contains(" + FaceGenMap1 ", recipe, StringComparison.Ordinal);
            Assert.EndsWith(@"\" + detailTexture, recipe, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.EndsWith(" + Fallout default FaceGenMap1 tile", recipe, StringComparison.Ordinal);
        }
    }

    /// <summary>The Oblivion ear site: the ear key carries the ear EGT, so it differs from the EGT-off ear.</summary>
    private static SiteCounts AssertEarSite(NpcAppearance npc, ReachActor actor, NpcCompositionPlan plan,
        SlotSamples egtOn, SlotSamples egtOff, string label)
    {
        if (actor.EarEgt is null)
        {
            Assert.NotEqual(BethesdaGame.Oblivion, npc.Game);
            return new SiteCounts(0, 0, 0, 0, 0);
        }

        Assert.Equal(NpcTextureHelpers.BuildNpcEarEgtTextureKey(npc), plan.Head.EffectiveEarTexturePath);
        AssertDiffer(egtOn.Ear, egtOff.Ear, $"{label}: ear texture, EGT on against EGT off");
        return new SiteCounts(0, 0, 1, 0, 0);
    }

    /// <summary>The body sites, full body only; in the head-only recipe every body slot keeps its base texture.</summary>
    private static SiteCounts AssertBodySite(NpcAppearance npc, bool headOnly, NpcCompositionPlan withPlan,
        NpcCompositionPlan withoutPlan, SlotSamples egtOn, SlotSamples egtOff, string label)
    {
        AssertBaseBodyTextures(npc, withoutPlan, $"{label}, EGT off");
        if (headOnly)
        {
            AssertBaseBodyTextures(npc, withPlan, $"{label}, EGT on");
            return new SiteCounts(0, 0, 0, 0, 0);
        }

        return npc.Game == BethesdaGame.Oblivion
            ? AssertOblivionBodySite(npc, withPlan, egtOn, egtOff, label)
            : AssertFalloutBodySite(npc, withPlan, egtOn, egtOff, label);
    }

    /// <summary>Upper body and left hand draw their EGT keys; the right-hand key is composed but drawn by nothing.</summary>
    private static SiteCounts AssertFalloutBodySite(NpcAppearance npc, NpcCompositionPlan plan, SlotSamples egtOn,
        SlotSamples egtOff, string label)
    {
        Assert.Equal(BodyKey(npc, "upperbody"), plan.EffectiveBodyTexturePath);
        Assert.Equal(BodyKey(npc, "lefthand"), plan.EffectiveHandTexturePath);
        var rightKey = BodyKey(npc, "righthand");
        Assert.DoesNotContain(rightKey, PlanTexturePaths(plan));
        AssertDiffer(egtOn.UpperBody, egtOff.UpperBody, $"{label}: upper body, EGT on against EGT off");
        AssertDiffer(egtOn.Hands, egtOff.Hands, $"{label}: left hand, EGT on against EGT off");
        AssertDiffer(Assert.IsType<TextureSample>(egtOn.RightHand), egtOff.Hands,
            $"{label}: right hand (composed, unused), EGT on against the base hand texture");
        return new SiteCounts(0, 0, 0, 1, 0);
    }

    /// <summary>Every atlas with a base texture draws its EGT key and differs from the EGT-off atlas.</summary>
    private static SiteCounts AssertOblivionBodySite(NpcAppearance npc, NpcCompositionPlan plan, SlotSamples egtOn,
        SlotSamples egtOff, string label)
    {
        Assert.Equal(BodyKey(npc, "upperbody"), plan.EffectiveBodyTexturePath);
        Assert.Equal(BodyKey(npc, "lowerbody"), plan.EffectiveLowerBodyTexturePath);
        Assert.Equal(BodyKey(npc, "hands"), plan.EffectiveHandTexturePath);
        Assert.Equal(BodyKey(npc, "feet"), plan.EffectiveFootTexturePath);
        Assert.Equal(npc.TailTexturePath is null ? null : BodyKey(npc, "tail"), plan.EffectiveTailTexturePath);
        AssertDiffer(egtOn.UpperBody, egtOff.UpperBody, $"{label}: upper body atlas, EGT on against EGT off");
        AssertDiffer(egtOn.LowerBody, egtOff.LowerBody, $"{label}: lower body atlas, EGT on against EGT off");
        AssertDiffer(egtOn.Hands, egtOff.Hands, $"{label}: hands atlas, EGT on against EGT off");
        AssertDiffer(egtOn.Feet, egtOff.Feet, $"{label}: feet atlas, EGT on against EGT off");
        if (npc.TailTexturePath is not null)
        {
            AssertDiffer(egtOn.Tail, egtOff.Tail, $"{label}: tail atlas, EGT on against EGT off");
        }

        return new SiteCounts(0, 0, 0, 0, 1);
    }

    /// <summary>A plan whose body site was not reached keeps every body slot on the appearance's own textures.</summary>
    private static void AssertBaseBodyTextures(NpcAppearance npc, NpcCompositionPlan plan, string label)
    {
        Assert.True(string.Equals(npc.BodyTexturePath, plan.EffectiveBodyTexturePath, StringComparison.Ordinal) &&
                    string.Equals(npc.HandTexturePath, plan.EffectiveHandTexturePath, StringComparison.Ordinal),
            $"{label}: the body slots moved off their base textures although no body EGT site should run.");
    }

    /// <summary>
    ///     The two consumers of a head-only plan, the CPU head model and the export scene, draw the head (and, on
    ///     Oblivion, the ear) output of the plan and request no EGT of their own.
    /// </summary>
    private static void AssertConsumersDrawTheHeadOutputs(NpcCompositionPlan plan, GameContext context,
        NpcCompositionCaches caches, HashSet<string> requested, string label)
    {
        var model = Assert.IsType<NifRenderableModel>(NpcHeadBuilder.BuildFromPlan(plan, context.Meshes,
            context.WithEgt, caches, context.RenderModels));
        var scene = NpcCompositionExportAdapter.BuildNpc(plan, context.Meshes, context.WithEgt, caches);
        Assert.NotNull(scene);
        var modelTextures = model.Submeshes.Select(static submesh => submesh.DiffuseTexturePath).ToArray();
        var sceneTextures = scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath).ToArray();
        Assert.Contains(plan.Head.EffectiveHeadTexturePath, modelTextures);
        Assert.Contains(plan.Head.EffectiveHeadTexturePath, sceneTextures);
        if (plan.Appearance.Game == BethesdaGame.Oblivion)
        {
            Assert.Contains(plan.Head.EffectiveEarTexturePath, modelTextures);
            Assert.Contains(plan.Head.EffectiveEarTexturePath, sceneTextures);
        }

        if (plan.Appearance.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            AssertTeethExportAsTheEngineCutout(scene, context.WithEgt, label);
        }

        Assert.True(requested.SetEquals(caches.EgtFiles.Keys),
            $"{label}: building the head model or the export scene requested EGT paths the plan had not.");
    }

    /// <summary>
    ///     The Fallout 3 and New Vegas teeth in the exported GLB. The engine draws both sets alpha-tested GREATER 100
    ///     with blending off (FalloutFacePartAlphaPolicy). glTF keeps a texel whose alpha is at least the cutoff, so
    ///     alpha above 100 is a MASK with cutoff 101/255; BLEND, OPAQUE or a cutoff of 100/255 fails. Every RACE of
    ///     both masters names its teeth NIFs TeethLowerHuman and TeethUpperHuman (with a Child suffix for the child
    ///     races), and every teeth texture they name ships (measured), so the export names the parts after those
    ///     files and the cutoff is taken with the texture loaded.
    /// </summary>
    private static void AssertTeethExportAsTheEngineCutout(GlbScene scene, NifTextureResolver resolver, string label)
    {
        var teeth = scene.MeshParts
            .Where(static part => part.Name.StartsWith("TeethLower", StringComparison.OrdinalIgnoreCase) ||
                                  part.Name.StartsWith("TeethUpper", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.Contains(teeth, static part => part.Name.StartsWith("TeethLower", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(teeth, static part => part.Name.StartsWith("TeethUpper", StringComparison.OrdinalIgnoreCase));

        var model = GltfModelRoot.ParseGLB(GlbWriter.WriteToBytes(scene, resolver));
        foreach (var name in teeth.Select(static part => part.Name).Distinct(StringComparer.Ordinal))
        {
            var primitives = model.LogicalMeshes.Where(mesh => mesh.Name == name)
                .SelectMany(static mesh => mesh.Primitives)
                .ToArray();
            Assert.True(primitives.Length > 0, $"{label}: the GLB has no mesh named {name}.");
            foreach (var primitive in primitives)
            {
                Assert.Equal(GltfAlphaMode.MASK, primitive.Material.Alpha);
                Assert.Equal(101f / 255f, primitive.Material.AlphaCutoff);
            }
        }
    }

    /// <summary>Asserts the two samples differ; a sample that is missing on either side fails the reach claim.</summary>
    private static void AssertDiffer(TextureSample? egtOnSample, TextureSample? egtOffSample, string what)
    {
        var on = Assert.IsType<TextureSample>(egtOnSample);
        var off = Assert.IsType<TextureSample>(egtOffSample);
        RgbaImageAssert.Differ(on.Width, on.Height, on.Pixels, off.Width, off.Height, off.Pixels, what);
    }

    private static string BodyKey(NpcAppearance npc, string part)
    {
        return NpcTextureHelpers.BuildNpcBodyEgtTextureKey(npc.NpcFormId, part, npc.RenderVariantLabel);
    }

    private static string?[] PlanTexturePaths(NpcCompositionPlan plan)
    {
        return
        [
            plan.Head.EffectiveHeadTexturePath, plan.Head.EffectiveEarTexturePath, plan.EffectiveBodyTexturePath,
            plan.EffectiveHandTexturePath, plan.EffectiveLowerBodyTexturePath, plan.EffectiveFootTexturePath,
            plan.EffectiveTailTexturePath, .. plan.BodyParts.Select(static part => part.TextureOverride)
        ];
    }

    private static string[] FalloutBodyEgts(string upperBody, string handVariant)
    {
        return
        [
            MaleDirectory + upperBody, MaleDirectory + "lefthand" + handVariant + ".egt",
            MaleDirectory + "righthand" + handVariant + ".egt"
        ];
    }

    private static string[] OblivionBodyEgts(bool female)
    {
        return [MaleDirectory + (female ? "upperbodyhumanfemale.egt" : "upperbodyhumanmale.egt"), BodyEgt];
    }

    /// <summary>One pinned actor: its identity and the EGT paths each site must request (measured, not derived).</summary>
    /// <param name="FormId">The NPC_ FormID in the installed master.</param>
    /// <param name="EditorId">The NPC_ EditorID the FormID must resolve to.</param>
    /// <param name="HeadEgt">The head EGT the head site requests; null when a shipped Map0 pre-empts it.</param>
    /// <param name="EarEgt">The ear EGT (Oblivion); null when the game has no ear site.</param>
    /// <param name="BodyEgts">The body EGTs the full-body recipe requests.</param>
    /// <param name="MissingFaceMod">
    ///     The Fallout 3 or New Vegas facemod the record names but no archive ships; null when there is none.
    /// </param>
    /// <param name="FalloutDetailTexture">
    ///     The file name of the age detail texture a generated Fallout face bakes as its FaceGenMap1; null for the
    ///     default tile.
    /// </param>
    private sealed record ReachActor(
        uint FormId,
        string EditorId,
        string? HeadEgt,
        string? EarEgt,
        string[] BodyEgts,
        string? MissingFaceMod = null,
        string? FalloutDetailTexture = null)
    {
        public HashSet<string> ExpectedRequests(bool headOnly)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (HeadEgt is not null)
            {
                paths.Add(HeadEgt);
            }

            if (EarEgt is not null)
            {
                paths.Add(EarEgt);
            }

            if (!headOnly)
            {
                paths.UnionWith(BodyEgts);
            }

            return paths;
        }
    }

    /// <summary>How many (actor, recipe) pairs reached each site; a Map0 head is counted apart from the head site.</summary>
    private sealed record SiteCounts(int Head, int ShippedMap0Head, int Ear, int FalloutBody, int OblivionBody)
    {
        public static SiteCounts operator +(SiteCounts left, SiteCounts right)
        {
            return new SiteCounts(left.Head + right.Head, left.ShippedMap0Head + right.ShippedMap0Head,
                left.Ear + right.Ear, left.FalloutBody + right.FalloutBody, left.OblivionBody + right.OblivionBody);
        }
    }

    /// <summary>The per-game inputs one recipe needs: the mesh set, a texture resolver per EGT setting, the head cache.</summary>
    private sealed record GameContext(
        MeshArchiveSet Meshes,
        NifTextureResolver WithEgt,
        NifTextureResolver WithoutEgt,
        NpcRenderModelCache RenderModels);

    /// <summary>A copied RGBA sample, taken before another plan can replace the injected texture under the same key.</summary>
    private sealed record TextureSample(int Width, int Height, byte[] Pixels)
    {
        public static TextureSample? From(NifTextureResolver resolver, string? path)
        {
            if (path is null)
            {
                return null;
            }

            var texture = resolver.GetTexture(path);
            return texture is null ? null : new TextureSample(texture.Width, texture.Height, texture.Pixels.ToArray());
        }
    }

    /// <summary>The texture each slot of a plan draws, sampled right after the plan was built.</summary>
    private sealed record SlotSamples(
        TextureSample? Head,
        TextureSample? Ear,
        TextureSample? UpperBody,
        TextureSample? LowerBody,
        TextureSample? Hands,
        TextureSample? Feet,
        TextureSample? Tail,
        TextureSample? RightHand)
    {
        public static SlotSamples Capture(NpcCompositionPlan plan, NifTextureResolver resolver, NpcAppearance npc)
        {
            return new SlotSamples(
                TextureSample.From(resolver, plan.Head.EffectiveHeadTexturePath),
                TextureSample.From(resolver, plan.Head.EffectiveEarTexturePath),
                TextureSample.From(resolver, plan.EffectiveBodyTexturePath),
                TextureSample.From(resolver, plan.EffectiveLowerBodyTexturePath),
                TextureSample.From(resolver, plan.EffectiveHandTexturePath),
                TextureSample.From(resolver, plan.EffectiveFootTexturePath),
                TextureSample.From(resolver, plan.EffectiveTailTexturePath),
                TextureSample.From(resolver, BodyKey(npc, "righthand")));
        }
    }
}
