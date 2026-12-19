using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The authored idle on retail Oblivion, Fallout 3 and New Vegas actors. Measured (design census, 2026-11-16): the
///     New Vegas NPC idle is <c>_male\locomotion\mtidle.kf</c>, one sequence 'Idle' of 4.000 s; Oblivion ships
///     <c>_male\idle.kf</c>. Established by this test: Boone's follow count, the bear's idle path, the Fallout 3 pick,
///     and the time-zero agreement of the clip sampler with the static pose (its maximum is written to the output).
/// </summary>
/// <param name="output">Receives each actor's ten largest time-zero differences and Boone's maximum.</param>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ActorIdleAnimationRetailTests(ITestOutputHelper output)
{
    private const float TimeZeroTolerance = 1e-3f;

    /// <summary>How far the weapon's centre in SideWeapon's frame may sit from its model-space centre.</summary>
    private const float SheathFrameTolerance = 1e-2f;

    /// <summary>How far a fist weapon's centre may sit from the h2hholster.kf placement (the KF keys carry 1e-5 noise).</summary>
    private const float HolsterFrameTolerance = 1e-2f;

    /// <summary>The main session's test-output folder; the tables are also written there when it is set.</summary>
    private const string OutputDirectoryVariable = "BETHESDA_TEST_OUTPUT_DIR";

    private readonly List<string> _lines = [];

    [Fact]
    public async Task SunnySmilesKeepsAuthoredAnimationNamesAfterDeferredIdleRebuild()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var sample = SampleFileFixture.FindSamplePath(@"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\FalloutNV.esm");
        var (resolver, master, archives) = await LoadAsync(sample, "New Vegas Steam retail", token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master, archives, cancellationToken: token));
        string[]? firstMenu = null;
        for (var pass = 0; pass < 2; pass++)
        {
            var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(0x00104E84, false, false, false,
                cancellationToken: token, includeModelFamilyAnimations: true));
            if (pass == 1) Assert.Equal("Idle", service.AttachAuthoredIdleAnimation(scene, token).ClipName);
            var catalog = Assert.IsType<BethesdaMultitool.Core.Formats.Nif.Rendering.Animation.NifModelFamilyAnimationCatalog>(
                service.DiscoverModelFamilyAnimations(scene, token));
            Assert.Contains(catalog.Animations, asset => asset.VirtualPath.EndsWith(@"\locomotion\mtturnleft.kf",
                StringComparison.OrdinalIgnoreCase) && asset.SequenceNames.Contains("TurnLeft"));
            Assert.Contains(catalog.Animations, asset => asset.VirtualPath.EndsWith(@"\idleanims\pushups.kf",
                StringComparison.OrdinalIgnoreCase) && asset.SequenceNames.Contains("SpecialIdle_PushUpsGetUp"));
            var menu = catalog.Animations.SelectMany(asset => asset.SequenceNames).ToArray();
            Assert.True(menu.Length > 1000);
            if (firstMenu is not null) Assert.Equal(firstMenu, menu);
            firstMenu = menu;
            Assert.Equal(pass, scene.AnimationClips.Count);
        }
    }

    /// <summary>Boone plays mtidle, eyes and hair following, first frame the still, root held.</summary>
    [Fact]
    public async Task NewVegasBoonePlaysMtidleFromHisStaticPose()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var (resolver, master, archives) =
            await LoadAsync(RealAssetPaths.Masters.FalloutNv(), "Installed FalloutNV.esm", token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master, archives, cancellationToken: token));
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(0x00092BD2, false, false, false,
            cancellationToken: token));
        var storedWorlds = scene.Nodes.Select(static node => node.WorldTransform).ToArray();

        var report = service.AttachAuthoredIdleAnimation(scene, token);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal(@"meshes\characters\_male\locomotion\mtidle.kf", report.SourcePath, ignoreCase: true);
        Assert.Equal("Idle", report.ClipName);
        Assert.InRange(report.DurationSeconds, 4f - 1e-3f, 4f + 1e-3f);
        Assert.True(report.FollowingRigidPartCount > 0, "Boone's rigid eyes and hair must follow Bip01 Head.");
        Write($"Boone: bound {report.BoundTrackCount}, suppressed {report.SuppressedRootTrackCount}, " +
              $"following {report.FollowingRigidPartCount}, still {report.StillRigidPartCount}.");

        var evaluator = CreateEvaluator(scene);
        var worlds = new Matrix4x4[scene.Nodes.Count];

        evaluator.EvaluateNodeWorlds(0f, worlds);
        WriteTimeZeroTable("Boone", scene, worlds, storedWorlds);
        var (maximum, node) = LargestDifference(worlds, storedWorlds);
        Write($"t = 0: largest world difference {maximum:G6} at node {node} " +
              $"'{scene.Nodes[node].LookupName ?? scene.Nodes[node].Name}'.");
        await WriteTableFileAsync("boone", token);
        Assert.True(maximum <= TimeZeroTolerance,
            $"The clip's first frame differs from the static pose by {maximum:G6} at node {node}.");

        evaluator.EvaluateNodeWorlds(2f, worlds);
        var moved = Enumerable.Range(0, worlds.Length).Count(index =>
            scene.Nodes[index].Role == BethesdaViewerNodeRole.Skeleton &&
            Difference(worlds[index], storedWorlds[index]) > TimeZeroTolerance);
        Assert.True(moved > 0, "At t = 2 the idle must move at least one skeleton node.");
        Assert.True(scene.TryGetNodeIndex("Bip01", out var accumRoot));
        Assert.True(Difference(worlds[accumRoot], storedWorlds[accumRoot]) <= 1e-4f, "Bip01 is held in place.");

        // mtidle moves Bip01 NonAccum by about 1.77 sideways and keys the legs against it; with NonAccum played from
        // its static value the feet stay planted (they slid 1.77 while NonAccum was held as well, 2026-12-17).
        foreach (var foot in new[] { "Bip01 L Foot", "Bip01 R Foot" })
        {
            Assert.True(scene.TryGetNodeIndex(foot, out var footIndex));
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            for (var step = 0; step <= 16; step++)
            {
                evaluator.EvaluateNodeWorlds(step * 0.25f, worlds);
                var position = new Vector2(worlds[footIndex].Translation.X, worlds[footIndex].Translation.Y);
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
            }

            var range = max - min;
            Write($"Boone {foot}: horizontal range over the idle {range.X:G4} x {range.Y:G4}.");
            Assert.True(range.X <= 0.05f && range.Y <= 0.05f, $"{foot} slides {range} during the idle.");
        }
    }

    /// <summary>
    ///     A New Vegas fist weapon is drawn the way the game builds it (New Vegas X360 2010-08-22, Read): the skinned glove
    ///     from the weapon's biped model list in place of the race's right hand (TESNPC::InitWornObject 0x8243EE28), and
    ///     the rigid model on the skeleton's Weapon node, which the Holster animation reparents to its "prn:" bone, Bip01 R
    ///     ForeTwist, at (29.29, 0, -6.499) with no turn (MiddleHighProcess::ReparentWeapon 0x827337C8). In the forearm
    ///     twist's frame the rigid model's centre is therefore its model-space centre moved by that offset. The rigid model
    ///     follows the forearm during the idle (owner, 2026-12-17: "Power Fists are not animated along with the NPC").
    ///     Before 2026-12-18 the glove was missing, so the arm and sleeve showed inside the gauntlet (owner, 2026-12-18).
    /// </summary>
    [Theory]
    [InlineData(0x000E32AAu, "powerfistrigid", @"hand2hand\powerfist.nif")]
    [InlineData(0x001630C6u, "ballisticfistrigid", @"hand2hand\ballisticfist.nif")]
    public async Task NewVegasFistWeaponsAreBuiltLikeTheGameAndFollowTheForearm(uint npcFormId, string weaponNif,
        string gloveNif)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var (resolver, master, archives) =
            await LoadAsync(RealAssetPaths.Masters.FalloutNv(), "Installed FalloutNV.esm", token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master, archives, cancellationToken: token));
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(npcFormId, false, false, false,
            cancellationToken: token));
        var stored = scene.Nodes.Select(static node => node.WorldTransform).ToArray();
        var fistParts = scene.MeshParts
            .Where(part => part.Submesh.SourceNifPath?.Contains(weaponNif, StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        var gloveParts = scene.MeshParts
            .Where(part => part.Submesh.SourceNifPath?.Contains(gloveNif, StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.NotEmpty(fistParts);
        Assert.NotEmpty(gloveParts);
        Assert.DoesNotContain(scene.MeshParts, static part =>
            part.Submesh.SourceNifPath?.Contains("righthand", StringComparison.OrdinalIgnoreCase) == true);
        Assert.All(fistParts, static part => Assert.Equal("Bip01 R ForeTwist", part.FollowBoneName));
        Assert.True(scene.TryGetNodeIndex("Bip01 R ForeTwist", out var foreTwist));
        Assert.True(Matrix4x4.Invert(stored[foreTwist], out var inverseForeTwist));
        var inForeTwistFrame = Vector3.Transform(Centroid(fistParts), inverseForeTwist);
        var model = LoadWholeModel(archives, fistParts[0].Submesh.SourceNifPath!);
        var expected = Centroid(model.Submeshes.Select(static submesh => submesh.Positions)) +
                       new Vector3(29.29f, 0f, -6.499f);
        Write($"0x{npcFormId:X8}: {fistParts.Length} {weaponNif} parts, {gloveParts.Length} {gloveNif} parts; centre in " +
              $"the forearm twist's frame {inForeTwistFrame}, expected {expected}.");

        var report = service.AttachAuthoredIdleAnimation(scene, token);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Write($"0x{npcFormId:X8}: following {report.FollowingRigidPartCount}, still {report.StillRigidPartCount}.");
        Assert.Equal(0, report.StillRigidPartCount);
        Assert.True(Vector3.Distance(inForeTwistFrame, expected) <= HolsterFrameTolerance,
            $"In the forearm twist's frame the fist's centre is {inForeTwistFrame}; h2hholster.kf puts it at {expected}.");
    }

    /// <summary>
    ///     Baurus WITH his sheathed sword plays the male folder idle; the sword and its scabbard are two pieces on
    ///     SideWeapon at his hip, following it: expressed in SideWeapon's frame, their vertex centre is the model-space
    ///     centre of the same NIF (its root and Scb are at the identity, measured), and the two pieces split the
    ///     model's shapes between them. The bear plays its own folder idle.
    /// </summary>
    [Fact]
    public async Task OblivionBaurusAndBearPlayTheirFolderIdles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var (resolver, master, archives) =
            await LoadAsync(RealAssetPaths.Masters.Oblivion(), "Installed Oblivion.esm", token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master, archives, cancellationToken: token));
        var baurus = resolver.GetAllNpcs().Single(entry =>
            string.Equals(entry.Value.EditorId, "Baurus", StringComparison.OrdinalIgnoreCase)).Key;

        var npcScene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(baurus, false, false, false,
            cancellationToken: token));
        var npcStored = npcScene.Nodes.Select(static node => node.WorldTransform).ToArray();
        var weaponParts = npcScene.MeshParts
            .Where(static part => part.Submesh.SourceNifPath?.Contains(@"weapons\", StringComparison.OrdinalIgnoreCase)
                                  == true)
            .ToArray();
        Assert.NotEmpty(weaponParts);
        Assert.Contains(weaponParts, static part =>
            part.Submesh.SourceNifPath!.EndsWith(":Scb", StringComparison.Ordinal));
        Assert.All(weaponParts, static part => Assert.Equal("SideWeapon", part.FollowBoneName));
        Assert.True(npcScene.TryGetNodeIndex("SideWeapon", out var sideWeapon));
        Assert.True(npcScene.TryGetNodeIndex("Weapon", out var handWeapon));
        var centre = Centroid(weaponParts);
        var toSide = Vector3.Distance(centre, npcStored[sideWeapon].Translation);
        var toHand = Vector3.Distance(centre, npcStored[handWeapon].Translation);
        Write($"Baurus: weapon centre {centre}; {toSide:G6} from SideWeapon, {toHand:G6} from Weapon.");
        var blade = weaponParts.Where(static part =>
            !part.Submesh.SourceNifPath!.EndsWith(":Scb", StringComparison.Ordinal)).ToArray();
        var scabbard = weaponParts.Except(blade).ToArray();
        var model = LoadWholeModel(archives, blade[0].Submesh.SourceNifPath!);
        Assert.True(Matrix4x4.Invert(npcStored[sideWeapon], out var inverseSide));
        var inSideFrame = Vector3.Transform(centre, inverseSide);
        var modelCentre = Centroid(model.Submeshes.Select(static submesh => submesh.Positions));
        Write($"Baurus: centre in SideWeapon's frame {inSideFrame}; model-space centre {modelCentre}.");
        var npcReport = service.AttachAuthoredIdleAnimation(npcScene, token);
        var npcMaximum = WriteTimeZeroTable("Baurus", npcScene, npcStored);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, npcReport.Outcome);
        Assert.Equal(@"meshes\characters\_male\idle.kf", npcReport.SourcePath, ignoreCase: true);
        Assert.Equal(BethesdaViewerActorIdleReason.SkeletonFolderIdle, npcReport.Reason);
        Assert.True(Vector3.Distance(inSideFrame, modelCentre) <= SheathFrameTolerance,
            $"In SideWeapon's frame the sword's centre is {inSideFrame}; the model's own centre is {modelCentre}.");
        var bladeShapes = blade.Select(static part => part.Submesh.SourceBlockIndex).ToHashSet();
        Assert.DoesNotContain(scabbard, part => bladeShapes.Contains(part.Submesh.SourceBlockIndex));
        Assert.Equal(model.Submeshes.Sum(static submesh => submesh.Positions.Length),
            weaponParts.Sum(static part => part.Submesh.Positions.Length));

        var bear = resolver.GetAllCreatures()
            .Where(static entry => entry.Value.SkeletonPath?.Replace('/', '\\')
                .EndsWith(@"creatures\bear\skeleton.nif", StringComparison.OrdinalIgnoreCase) == true)
            .Select(static entry => entry.Key)
            .Order()
            .First();
        var creatureScene = Assert.IsType<BethesdaViewerScene>(service.BuildCreatureViewerScene(bear,
            cancellationToken: token));
        var creatureStored = creatureScene.Nodes.Select(static node => node.WorldTransform).ToArray();
        var creatureReport = service.AttachAuthoredIdleAnimation(creatureScene, token);
        var creatureMaximum = WriteTimeZeroTable($"Bear 0x{bear:X8}", creatureScene, creatureStored);
        Write($"Bear 0x{bear:X8}: {creatureReport.Reason}, following {creatureReport.FollowingRigidPartCount}.");
        await WriteTableFileAsync("oblivion", token);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, creatureReport.Outcome);
        Assert.Equal(@"meshes\creatures\bear\idle.kf", creatureReport.SourcePath, ignoreCase: true);
        Assert.True(npcMaximum <= TimeZeroTolerance,
            $"Baurus's first frame differs from his static pose by {npcMaximum:G6}.");
        Assert.True(creatureMaximum <= TimeZeroTolerance,
            $"The bear's first frame differs from its static pose by {creatureMaximum:G6}.");
    }

    /// <summary>The first Fallout 3 NPC by FormID with a skinned full body plays the locomotion idle.</summary>
    [Fact]
    public async Task Fallout3FirstFullBodyNpcPlaysMtidle()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var (resolver, master, archives) =
            await LoadAsync(RealAssetPaths.Masters.Fallout3(), "Installed Fallout3.esm", token);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master, archives, cancellationToken: token));
        BethesdaViewerScene? scene = null;
        var chosen = 0u;
        foreach (var formId in resolver.GetAllNpcs().Keys.Order().Take(25))
        {
            scene = service.BuildViewerScene(formId, false, false, false, cancellationToken: token);
            if (scene?.MeshParts.Any(static part => part.Skin is not null) == true)
            {
                chosen = formId;
                break;
            }

            scene = null;
        }

        Assert.NotNull(scene);
        var stored = scene.Nodes.Select(static node => node.WorldTransform).ToArray();
        var report = service.AttachAuthoredIdleAnimation(scene, token);
        var maximum = WriteTimeZeroTable($"Fallout 3 NPC 0x{chosen:X8}", scene, stored);
        Write($"Fallout 3 NPC 0x{chosen:X8}: {report.Outcome} {report.SourcePath}.");
        await WriteTableFileAsync("fallout3", token);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal(@"meshes\characters\_male\locomotion\mtidle.kf", report.SourcePath, ignoreCase: true);
        Assert.True(maximum <= TimeZeroTolerance,
            $"The Fallout 3 NPC's first frame differs from its static pose by {maximum:G6}.");
    }

    /// <summary>The installed master's resolver and archives; skipped when the install is absent.</summary>
    private static async Task<(NpcAppearanceResolver Resolver, string Master, BsaDiscoveryResult Archives)> LoadAsync(
        string? master, string what, CancellationToken token)
    {
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(what));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage(what + " meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        // The shared cache owns this result and its mapping: never disposed here.
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.NotNull(loaded.Accessor);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        return (resolver, master!, archives);
    }

    private static BethesdaViewerAnimationPoseEvaluator CreateEvaluator(BethesdaViewerScene scene) => new(
        scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
        scene.Nodes.Select(static node => node.ParentIndex).ToArray(),
        Assert.Single(scene.AnimationClips));

    /// <summary>
    ///     Evaluates the bound idle at time zero (when one was bound), writes the tables below and returns the
    ///     largest world difference (positive infinity when no clip was bound, so an assertion on it fails).
    /// </summary>
    private float WriteTimeZeroTable(string label, BethesdaViewerScene scene, Matrix4x4[] storedWorlds)
    {
        if (scene.AnimationClips.Count != 1)
        {
            Write($"{label}: no idle clip bound; no time-zero table.");
            return float.PositiveInfinity;
        }

        var worlds = new Matrix4x4[scene.Nodes.Count];
        CreateEvaluator(scene).EvaluateNodeWorlds(0f, worlds);
        WriteTimeZeroTable(label, scene, worlds, storedWorlds);
        var (maximum, node) = LargestDifference(worlds, storedWorlds);
        Write($"{label}: t = 0 largest world difference {maximum:G6} at node {node} " +
              $"'{scene.Nodes[node].LookupName ?? scene.Nodes[node].Name}'.");
        return maximum;
    }

    /// <summary>
    ///     Writes the ten largest time-zero differences (largest absolute matrix element, evaluated against stored)
    ///     with each node's index, name, role, parent and follow bone. For a rigid part re-hung under a bone it adds
    ///     the bone's own difference split into translation and rotation, the bone's distance from the origin (the
    ///     re-hung node's translation difference is about bone translation difference + distance x rotation
    ///     difference), and the largest displacement of the part's own vertices, the error a viewer would see.
    /// </summary>
    private void WriteTimeZeroTable(string label, BethesdaViewerScene scene, Matrix4x4[] worlds,
        Matrix4x4[] storedWorlds)
    {
        var partsByNode = scene.MeshParts
            .Where(static part => part.NodeIndex is not null)
            .GroupBy(static part => part.NodeIndex!.Value)
            .ToDictionary(static group => group.Key, static group => group.ToArray());
        Write($"{label}: the ten largest time-zero world differences of {worlds.Length} nodes:");
        var largest = Enumerable.Range(0, worlds.Length)
            .OrderByDescending(index => Difference(worlds[index], storedWorlds[index]))
            .Take(10);
        foreach (var index in largest)
        {
            var node = scene.Nodes[index];
            var parts = partsByNode.GetValueOrDefault(index) ?? [];
            var follow = parts.Select(static part => part.FollowBoneName)
                .FirstOrDefault(static name => name is not null) ?? "-";
            var parent = node.ParentIndex is { } parentIndex ? parentIndex.ToString("D", null) : "-";
            var line = $"  node {index} '{node.LookupName ?? node.Name}' {node.Role} parent {parent} " +
                       $"follow {follow}: {Difference(worlds[index], storedWorlds[index]):G6}";
            if (node.Role == BethesdaViewerNodeRole.Attachment && node.ParentIndex is { } bone && bone > 0)
            {
                var boneTranslation = Vector3.Distance(worlds[bone].Translation, storedWorlds[bone].Translation);
                var boneRotation = RotationDifference(worlds[bone], storedWorlds[bone]);
                var lever = storedWorlds[bone].Translation.Length();
                var displacement = parts.Length == 0
                    ? 0f
                    : parts.Max(part => LargestDisplacement(part.Submesh.Positions, worlds[index],
                        storedWorlds[index]));
                line += $"; bone {bone} translation {boneTranslation:G6}, rotation {boneRotation:G6}, " +
                        $"distance from origin {lever:G6}; part vertices moved at most {displacement:G6}";
            }

            Write(line);
        }

        WriteBoneLocalTable(label, scene, worlds);
    }

    /// <summary>
    ///     Writes the ten largest time-zero LOCAL differences among bones (every node that is not a re-hung rigid
    ///     part): the evaluated local (world x inverse(parent world)) against the stored local, as translation
    ///     distance and largest rotation-block element, so the bone a difference starts at is visible.
    /// </summary>
    private void WriteBoneLocalTable(string label, BethesdaViewerScene scene, Matrix4x4[] worlds)
    {
        var rows = new List<(int Index, float Translation, float Rotation)>(worlds.Length);
        for (var index = 1; index < worlds.Length; index++)
        {
            var node = scene.Nodes[index];
            if (node.Role == BethesdaViewerNodeRole.Attachment)
            {
                continue;
            }

            var evaluatedLocal = worlds[index];
            if (node.ParentIndex is { } parent && Matrix4x4.Invert(worlds[parent], out var inverseParent))
            {
                evaluatedLocal = worlds[index] * inverseParent;
            }

            rows.Add((index, Vector3.Distance(evaluatedLocal.Translation, node.LocalTransform.Translation),
                RotationDifference(evaluatedLocal, node.LocalTransform)));
        }

        Write($"{label}: the ten largest time-zero LOCAL differences among {rows.Count} bones:");
        foreach (var row in rows.OrderByDescending(static row => MathF.Max(row.Translation, row.Rotation)).Take(10))
        {
            var node = scene.Nodes[row.Index];
            var parent = node.ParentIndex is { } parentIndex ? parentIndex.ToString("D", null) : "-";
            Write($"  bone {row.Index} '{node.LookupName ?? node.Name}' {node.Role} parent {parent}: " +
                  $"local translation {row.Translation:G6}, local rotation {row.Rotation:G6}");
        }
    }

    private void Write(string line)
    {
        output.WriteLine(line);
        _lines.Add(line);
    }

    /// <summary>
    ///     Also writes this test's lines to BETHESDA_TEST_OUTPUT_DIR/actor-idle-time-zero-{stem}.txt when the
    ///     variable names an existing folder that is not under Sample/Builds, so a passing run's tables can be read.
    /// </summary>
    private async Task WriteTableFileAsync(string stem, CancellationToken token)
    {
        var folder = Environment.GetEnvironmentVariable(OutputDirectoryVariable);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder) ||
            folder.Replace('\\', '/').Contains("Sample/Builds", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var path = Path.Combine(folder, $"actor-idle-time-zero-{stem}.txt");
        await File.WriteAllLinesAsync(path, _lines, token);
    }

    /// <summary>The mean of the parts' vertices, which a static scene stores in world space.</summary>
    private static Vector3 Centroid(BethesdaViewerMeshPart[] parts) =>
        Centroid(parts.Select(static part => part.Submesh.Positions));

    /// <summary>The whole weapon model as the extractor returns it, in model space (root transform included).</summary>
    private static NifRenderableModel LoadWholeModel(BsaDiscoveryResult archives, string meshPath)
    {
        using var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray());
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(meshPath, meshes);
        Assert.True(raw.HasValue, $"The weapon model {meshPath} must load.");
        return Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(raw.Value.Data, raw.Value.Info));
    }

    /// <summary>The mean of a set of position arrays (x, y, z triples).</summary>
    private static Vector3 Centroid(IEnumerable<float[]> positionArrays)
    {
        var sum = Vector3.Zero;
        var count = 0;
        foreach (var positions in positionArrays)
        {
            for (var offset = 0; offset + 2 < positions.Length; offset += 3)
            {
                sum += new Vector3(positions[offset], positions[offset + 1], positions[offset + 2]);
                count++;
            }
        }

        return count == 0 ? new Vector3(float.NaN) : sum / count;
    }

    private static float RotationDifference(Matrix4x4 left, Matrix4x4 right)
    {
        var delta = left - right;
        return new[]
        {
            delta.M11, delta.M12, delta.M13, delta.M21, delta.M22, delta.M23, delta.M31, delta.M32, delta.M33
        }.Max(MathF.Abs);
    }

    private static float LargestDisplacement(float[] positions, Matrix4x4 evaluated, Matrix4x4 stored)
    {
        var largest = 0f;
        for (var offset = 0; offset + 2 < positions.Length; offset += 3)
        {
            var vertex = new Vector3(positions[offset], positions[offset + 1], positions[offset + 2]);
            largest = MathF.Max(largest,
                Vector3.Distance(Vector3.Transform(vertex, evaluated), Vector3.Transform(vertex, stored)));
        }

        return largest;
    }

    private static (float Maximum, int Node) LargestDifference(Matrix4x4[] evaluated, Matrix4x4[] stored)
    {
        var maximum = 0f;
        var node = 0;
        for (var index = 0; index < evaluated.Length; index++)
        {
            var difference = Difference(evaluated[index], stored[index]);
            if (difference > maximum)
            {
                maximum = difference;
                node = index;
            }
        }

        return (maximum, node);
    }

    private static float Difference(Matrix4x4 left, Matrix4x4 right)
    {
        var delta = left - right;
        return new[]
        {
            delta.M11, delta.M12, delta.M13, delta.M14, delta.M21, delta.M22, delta.M23, delta.M24,
            delta.M31, delta.M32, delta.M33, delta.M34, delta.M41, delta.M42, delta.M43, delta.M44
        }.Max(MathF.Abs);
    }
}
