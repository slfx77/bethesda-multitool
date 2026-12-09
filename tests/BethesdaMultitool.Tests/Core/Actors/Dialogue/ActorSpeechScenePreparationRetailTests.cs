using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using SessionLoadOrder = BethesdaMultitool.LoadOrder;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Fixed installed FNV/Skyrim actors through selected source preparation, without a native device or output copy.</summary>
/// <param name="output">Receives the selected original identities and the exact preparation stage or refusal.</param>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ActorSpeechScenePreparationRetailTests(ITestOutputHelper output)
{
    /// <summary>Joins one pinned original FUZ to an explicitly selected direct NPC and the ordinary complete-actor speech path.</summary>
    /// <remarks>
    ///     The lowest source-qualified NPC FormID with the exact authored voice is a deterministic tool selection,
    ///     not proof that the game's dialogue conditions choose that actor. Only that one actor is prepared; no alternate
    ///     actor or timeline is substituted after refusal. A failed carrier or timeline gate remains a test failure with
    ///     its original exception and source identity, not successful native playback or codec acceptance.
    /// </remarks>
    [Fact]
    public async Task SelectedOriginalMaleVoiceUsesSameFuzThroughCompletePreparation()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        var voiceArchive = RealAssetPaths.SteamGameFile("Skyrim", @"Data\Skyrim - Voices.bsa",
            @"Sample\Builds\The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)\Data\Skyrim - Voices.bsa");
        Assert.SkipWhen(master is null || voiceArchive is null,
            RealAssetPaths.SkipMessage("Installed original Skyrim.esm and Skyrim - Voices.bsa"));
        Assert.Equal(249371467L, new FileInfo(master!).Length);
        await using (var stream = File.OpenRead(master!))
        {
            Assert.Equal("bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed",
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)));
        }

        const uint infoId = 0x0003FF66;
        const string voiceName = "MaleCommonerAccented";
        const string voicePath = "sound/voice/skyrim.esm/malecommoneraccented/dgintimidatequest__0003ff66_1.fuz";
        using var voices = GameFileSystem.OpenArchive(voiceArchive!);
        var identity = new DialogueAudioIdentity("Skyrim.esm", infoId, 1, voiceName);
        var resolution = DialogueAudioIndex.Create(voices.EnumerateFiles("sound/voice/"), token).Resolve(identity);
        Assert.Equal(DialogueAudioMatchState.Resolved, resolution.State);
        var candidate = Assert.Single(resolution.Candidates);
        Assert.True(string.Equals(voicePath, candidate.Audio.Path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
        var read = Assert.IsType<GameFileReadResult>(voices.TryReadAllBytesBounded(candidate.Audio.Path,
            DialogueAudioPayload.ReadLimit(candidate.Audio.Path)));
        Assert.Equal(26080, read.Data.Length);
        Assert.Equal("704cdd1ce8c86e621d41772ba2cfda3019c620ec55177df52046c42360e471ba",
            Convert.ToHexStringLower(SHA256.HashData(read.Data)));
        var payload = DialogueAudioPayload.Create(candidate.Audio, read, token);
        var container = payload.Container;
        Assert.NotNull(container);
        Assert.Equal(5140, container.LipLength);
        Assert.Equal("49420e013ca9c56a43b0880892cc1e05ccd3b5e8a9f4ccabec73f36740a368fa",
            Convert.ToHexStringLower(SHA256.HashData(container.Lip.Span)));
        var decoded = payload.ReadEmbeddedLip(token);
        Assert.Null(decoded.Error);
        var timeline = Assert.IsType<LipTimeline>(decoded.Timeline);
        Assert.Equal(0x0Du, timeline.Flags);
        Assert.Equal(136, timeline.FrameCount);
        Assert.Equal(-4, timeline.StartingFrame);

        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var session = new SessionLoadOrder();
        var selected = Assert.IsType<LoadOrderSelectionView>(await session.GetSelectedViewAsync(master!,
            AnalysisFileType.EsmFile, loaded.Records, scan));
        Assert.Same(selected, session.SelectedView);
        Assert.Empty(selected.Order.MissingMasters);
        var info = Assert.Single(selected.Records.Dialogues, record => record.FormId == infoId);
        Assert.Contains(info.Responses, response => response.ResponseNumber == 1);
        var declaredSpeaker = info.SpeakerFormId is > 0 ? info.SpeakerFormId : null;
        Assert.Equal("INFO", selected.Index.Records[infoId].Winner.Signature);
        var voice = Assert.Single(selected.Records.FormIdToEditorId, pair =>
            pair.Value.Equals(voiceName, StringComparison.Ordinal) &&
            selected.Index.Records.TryGetValue(pair.Key, out var owner) && owner.Winner.Signature == "VTYP");
        var resolver = NpcAppearanceResolver.Build(selected.Order, selected.Index, token);
        var eligible = resolver.GetAllNpcs().Where(pair => pair.Value.TemplateFormId is not > 0 &&
                pair.Value.VoiceTypeFormId == voice.Key &&
                (declaredSpeaker is null || pair.Key == declaredSpeaker))
            .OrderBy(pair => pair.Key).Take(1).ToArray();
        Assert.True(eligible.Length == 1,
            $"No direct selected NPC has authored VTYP {voice.Key:X8}/{voice.Value} and satisfies INFO {infoId:X8}'s explicit speaker.");
        var npc = Assert.Single(eligible);
        var npcOwner = selected.Index.Records[npc.Key].Winner;
        Assert.Equal("NPC_", npcOwner.Signature);
        Assert.Equal(npcOwner, resolver.Sources[npc.Key]);
        output.WriteLine($"Original Skyrim explicit speaker: NPC={npc.Key:X8}; EDID={npc.Value.EditorId}; " +
            $"owner={npcOwner.Plugin}::{npcOwner.FileLocalFormId:X8}@0x{npcOwner.Offset:X}; " +
            $"source={npcOwner.FilePath}; VTYP={voice.Key:X8}/{voice.Value}; " +
            $"INFO={infoId:X8}/1; declaredSpeaker={declaredSpeaker?.ToString("X8") ?? "none"}; " +
            $"FUZ={candidate.Audio.Source}::{candidate.Audio.Path}");

        var stage = "voice admission";
        try
        {
            ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(candidate, identity, npc.Key,
                declaredSpeaker, resolver.GetOriginalSkyrimSpeechVoice(npc.Key, selected));
            stage = "complete actor and expression carriers";
            var archives = BsaDiscovery.Discover(master!);
            Assert.True(archives.HasMeshes, "The selected original actor requires its meshes archive.");
            using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
                master!, archives, cancellationToken: token));
            var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(npc.Key, 98,
                FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, cancellationToken: token));
            stage = "complete same-FUZ timeline admission";
            prepared.ValidateOriginalSkyrimTimeline(timeline, token);
            stage = "original selected-source speech clock";
            var playback = ActorSpeechPlayback.Prepare(98, selected, timeline, prepared.Rig, 60, token);
            Assert.Equal(98, playback.SourceGeneration);
            Assert.Same(prepared.Rig, playback.Rig);
            Assert.NotEmpty(prepared.Bindings);
            output.WriteLine($"Preparation admitted: NPC={npc.Key:X8}; parts={prepared.Rig.Parts.Count}; " +
                $"bindings={prepared.Bindings.Count}; sceneParts={prepared.Scene.MeshParts.Count}; " +
                $"rows={timeline.FrameCount}; speechDelay={playback.SpeechDelay.Value}. " +
                "No native codec, device, audio transport or rendered playback was exercised.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            output.WriteLine($"Preparation refused: NPC={npc.Key:X8}; stage={stage}; " +
                $"{exception.GetType().Name}: {exception.Message}");
            throw;
        }
    }

    [Fact]
    public async Task SelectedLydiaBindsOriginalExpressionTriToBakedFaceWithoutEnablingLiveSpeech()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        Assert.Equal(249371467L, new FileInfo(master!).Length);
        await using (var stream = File.OpenRead(master!))
        {
            Assert.Equal("bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed",
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)));
        }
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        const uint lydia = 0x000A2C8E;
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(lydia, "Skyrim.esm"));
        Assert.Equal("HousecarlWhiterun", appearance.EditorId);
        var face = Assert.Single(appearance.HeadParts, part => part.FormId == 0x51623);
        Assert.Equal(SkyrimHeadPartType.Face, face.Definition.PartType);
        Assert.Equal("Skyrim.esm", face.Owner.Plugin);
        Assert.Equal(0x51623u, face.Owner.FileLocalFormId);
        Assert.Equal(@"meshes\Actors\Character\Character Assets\FemaleHead.tri",
            NpcAppearancePathDeriver.AsMeshPath(Assert.Single(face.Definition.Morphs, morph => morph.Type == 1).Path));
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives, cancellationToken: token);
        Assert.NotNull(service);
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSkyrimSpeechBinding(lydia, 97, token));
        var head = Assert.Single(prepared.Rig.Parts, part => part.Kind == ActorSpeechPartKind.Head);
        Assert.Equal(ActorSpeechPartStatus.Bound, head.Status);
        Assert.Same(FaceGenMorphNamePolicy.ExactSource, prepared.Rig.Policy);
        // Independently inspected original archive entry, bedc8b99 CLI archive inspect; no runtime-derived oracle.
        var header = head.Document!.Header;
        Assert.Equal(996, header.VertexCount);
        Assert.Equal(1706, header.TriangleCount);
        Assert.Equal(996, header.TextureCoordinateCount);
        Assert.Equal(1u, header.ExtensionFlags);
        Assert.Equal(44, header.DifferentialMorphCount);
        Assert.Equal(0, header.StatisticalMorphCount);
        Assert.Equal(0, header.StatisticalVertexCount);
        Assert.EndsWith(@"::meshes\actors\character\facegendata\facegeom\Skyrim.esm\000A2C8E.nif",
            head.NifLocator, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(@"::meshes\Actors\Character\Character Assets\FemaleHead.tri",
            head.TriLocator, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(prepared.Scene.AssetUses.Nodes, node => node.Component == "head-morph" &&
            node.Owner is { Signature: "HDPT", FileLocalFormId: 0x51623 } && node.Field == "NAM0=1/NAM1");
        var attached = Assert.Single(prepared.Bindings, pair => pair.Value.Kind == ActorSpeechPartKind.Head);
        Assert.Equal(ActorSpeechPartKind.Head, attached.Value.Kind);
        var rest = ActorSpeechScenePreparation.Positions(prepared.Scene.MeshParts[attached.Key].Submesh.Positions);
        var neutral = prepared.Rig.EvaluateForSource(new float[33], 97, token);
        Assert.Equal(rest, attached.Value.GetPose(neutral, token));
        var driven = head.Channels.First(channel => channel.Status == ActorSpeechChannelStatus.Mapped &&
            channel.Morph is { Kind: TriMorphKind.Differential } morph &&
            head.Document!.DifferentialMorphs[morph.Index].Scale != 0f &&
            head.Document.DifferentialMorphs[morph.Index].PackedDeltas.ToArray().Any(value => value != 0));
        var weights = new float[33];
        weights[driven.ChannelIndex] = .5f;
        var pose = attached.Value.GetPose(prepared.Rig.EvaluateForSource(weights, 97, token), token);
        Assert.False(rest.AsSpan().SequenceEqual(pose), "The selected original differential channel produced no facial displacement.");
        Assert.All(pose, point => Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)));
        Assert.Contains(prepared.Scene.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(@"F\CuirassLight_1.nif",
            StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(prepared.Scene.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(@"Steel\Shield.nif",
            StringComparison.OrdinalIgnoreCase) == true);
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);
        Assert.Equal(0x13ADDu, resolver.GetAllNpcs()[lydia].VoiceTypeFormId); // Original NPC VTCK, independently shown before this slice.
        foreach (var carrier in prepared.Rig.Parts)
        {
            var record = Assert.IsType<NpcHeadPartSource>(carrier.Source.HeadPart);
            Assert.Equal(ActorSpeechPartStatus.Bound, carrier.Status);
            var destination = Assert.Single(prepared.Bindings, pair => ReferenceEquals(pair.Value.Part, carrier));
            Assert.Equal(record.Definition.EditorId, prepared.Scene.MeshParts[destination.Key].Submesh.ShapeName);
        }
        // The existing pinned male-commoner FUZ is not Lydia's voice; source binding cannot qualify that live join.
        var male = new BethesdaMultitool.Core.Media.Audio.Dialogue.DialogueAudioCandidate("Skyrim.esm", "MaleCommonerAccented",
            0x3FF66, 1, new BethesdaMultitool.Core.Vfs.GameFileEntry("sound/voice/skyrim.esm/MaleCommonerAccented/topic_0003FF66_1.fuz", 1, "original-voices"), []);
        Assert.Throws<NotSupportedException>(() => ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(male,
            new("Skyrim.esm", 0x3FF66, 1), lydia, lydia, "FemaleEvenToned"));
    }

    [Fact]
    public async Task SelectedBooneRetainsFullActorAndBindsHeadMouthAndBothEyes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var accessor = new MmfMemoryAccessor(loaded.Accessor);
        var resolver = NpcAppearanceResolver.Build(accessor, loaded.RawResult.FileSize, scan.MainRecords,
            scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        const uint boone = 0x00092BD2;
        var inspection = Assert.IsType<ActorInspection>(new ActorInspector(loaded.Records).Inspect(boone, false, 5, 7, token));
        var inventory = Assert.IsType<ActorInventoryGeneration>(inspection.Generation);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(boone, Path.GetFileName(master),
            generation: inventory));
        Assert.Equal("CraigBoone", appearance.EditorId);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token);
        Assert.NotNull(service);
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(boone, 73,
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, generation: inventory, cancellationToken: token));
        Assert.Equal(73, prepared.SourceGeneration);
        var kinds = prepared.Bindings.Values.Select(binding => binding.Kind).ToHashSet();
        Assert.Contains(ActorSpeechPartKind.Head, kinds);
        Assert.Contains(ActorSpeechPartKind.Mouth, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeLeft, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeRight, kinds);
        AssertTeethAndTongueBound(prepared);
        Assert.NotEmpty(appearance.EquippedItems!);
        Assert.True(prepared.Scene.MeshParts.Any(part =>
            appearance.UpperBodyNifPath is { } body && ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, body) ||
            appearance.EquippedItems!.Any(item => (item.BipedFlags & 0x04) != 0 &&
                ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath))),
            "Neither the selected body nor its slot-4 equipped replacement reached the full scene.");
        Assert.Contains(prepared.Scene.MeshParts, part => appearance.EquippedItems!.Any(item =>
            ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath)));
        var head = Assert.Single(prepared.Rig.Parts, part => part.Kind == ActorSpeechPartKind.Head);
        Assert.True(head.Document!.Header.StatisticalVertexCount > 0);
        Assert.Contains("complete V+K", head.ShapeProvenance!, StringComparison.Ordinal);
        var neutral = prepared.Rig.EvaluateForSource(new float[33], 73, token);
        var sample = prepared.Rig.EvaluateForSource(SpeechRigFixture.Sample(("BigAah", 1), ("LookLeft", 1)), 73, token);
        var aah = prepared.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 73, token);
        foreach (var (index, binding) in prepared.Bindings)
        {
            var mesh = prepared.Scene.MeshParts[index].Submesh;
            var rest = ActorSpeechScenePreparation.Positions(mesh.Positions);
            binding.ValidateDestination(rest, mesh.Triangles.Select(value => (int)value).ToArray(), token);
            Assert.Equal(rest, binding.GetPose(neutral, token));
            AssertEngineTeethAlpha(binding.Kind, mesh);
            if (binding.Kind == ActorSpeechPartKind.Mouth)
            {
                // The original human Mouth.Aah record is mapped but contains zero deltas; BigAah moves it.
                Assert.Equal(rest, binding.GetPose(aah, token));
            }
            var pose = binding.GetPose(sample, token);
            Assert.All(pose, point => Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)));
            if (binding.Kind is ActorSpeechPartKind.Head or ActorSpeechPartKind.Mouth or ActorSpeechPartKind.EyeLeft)
            {
                Assert.False(rest.AsSpan().SequenceEqual(pose), $"{binding.Kind} did not move under its known channel.");
            }
        }
        // The native body-clip/gesture/presentation gates are deliberately not exercised by this managed test.
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);
    }

    /// <summary>
    ///     A Fallout 3 speaker through the same complete-actor speech path: Paul Hannon (NPC_ 0x0001CE28, male,
    ///     AfricanAmerican, FGGS mean 2.1) binds the head, mouth, both sets of teeth, the tongue and both eyes, and
    ///     every rigid face part's captured neutral is exactly its scene mesh after the engine-order EGM.
    /// </summary>
    [Fact]
    public async Task SelectedPaulHannonFallout3BindsHeadMouthTeethTongueAndBothEyes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed Fallout 3 meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        const uint paulHannon = 0x0001CE28;
        const long generation = 74;
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(paulHannon, Path.GetFileName(master)));
        Assert.Equal("CG03PaulHannon", appearance.EditorId);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token);
        Assert.NotNull(service);
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(paulHannon,
            generation, FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, cancellationToken: token));
        Assert.Equal(generation, prepared.SourceGeneration);
        var kinds = prepared.Bindings.Values.Select(binding => binding.Kind).ToHashSet();
        foreach (var kind in new[]
                 {
                     ActorSpeechPartKind.Head, ActorSpeechPartKind.Mouth, ActorSpeechPartKind.EyeLeft,
                     ActorSpeechPartKind.EyeRight
                 })
        {
            Assert.True(kinds.Contains(kind), $"{kind} is not bound: {string.Join("; ", prepared.Issues)}");
        }

        AssertTeethAndTongueBound(prepared);
        var neutral = prepared.Rig.EvaluateForSource(new float[33], generation, token);
        var sample = prepared.Rig.EvaluateForSource(SpeechRigFixture.Sample(("BigAah", 1)), generation, token);
        foreach (var (index, binding) in prepared.Bindings)
        {
            var mesh = prepared.Scene.MeshParts[index].Submesh;
            var rest = ActorSpeechScenePreparation.Positions(mesh.Positions);
            binding.ValidateDestination(rest, mesh.Triangles.Select(value => (int)value).ToArray(), token);
            Assert.Equal(rest, binding.GetPose(neutral, token));
            AssertEngineTeethAlpha(binding.Kind, mesh);
            var pose = binding.GetPose(sample, token);
            Assert.All(pose, point =>
                Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)));
            if (binding.Kind is ActorSpeechPartKind.Head or ActorSpeechPartKind.Mouth)
            {
                Assert.False(rest.AsSpan().SequenceEqual(pose), $"{binding.Kind} did not move under BigAah.");
            }
        }
    }

    /// <summary>
    ///     Arcade Gannon (NPC_ 0x0010C767): New Vegas speech turns Bip01 Head, so every rigid part the assembler
    ///     hangs on that bone (both eyes, mouth, both sets of teeth, tongue, hair, glasses) is its child in the speech
    ///     scene with an unchanged static world. Left at the root, they stay still while the skinned head and its
    ///     lids turn, and the lower eye shows below the lid.
    /// </summary>
    [Fact]
    public async Task SelectedArcadeHangsEveryRigidHeadPartUnderTheSpeechHeadBone()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        const uint arcade = 0x0010C767;
        var inspection = Assert.IsType<ActorInspection>(new ActorInspector(loaded.Records).Inspect(arcade, false, 5, 7, token));
        var inventory = Assert.IsType<ActorInventoryGeneration>(inspection.Generation);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token);
        Assert.NotNull(service);
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(arcade, 75,
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, generation: inventory, cancellationToken: token));
        var scene = prepared.Scene;
        Assert.True(scene.TryFindUniqueSkeletonBone(BethesdaViewerActorIdleAnimation.HeadFollowBoneName, out var head));
        var headWorld = scene.Nodes[head].WorldTransform;
        var following = scene.MeshParts.Select((part, index) => (Part: part, Index: index)).Where(entry =>
            entry.Part.Skin is null && entry.Part.Submesh.Triangles.Length > 0 &&
            string.Equals(entry.Part.FollowBoneName, BethesdaViewerActorIdleAnimation.HeadFollowBoneName,
                StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(following);
        foreach (var (part, index) in following)
        {
            var nodeIndex = part.NodeIndex ?? -1;
            Assert.True(nodeIndex > head, $"Part {index} ({part.Submesh.SourceNifPath}) has no node after Bip01 Head.");
            var node = scene.Nodes[nodeIndex];
            Assert.True(node.ParentIndex == head,
                $"Part {index} ({part.Submesh.SourceNifPath}) hangs from node {node.ParentIndex}, not Bip01 Head {head}.");
            Assert.Equal(Matrix4x4.Identity, node.WorldTransform);
            Assert.True(MatrixAssert.NearlyEqual(Matrix4x4.Identity, node.LocalTransform * headWorld, 0.0001f),
                $"Part {index} ({part.Submesh.SourceNifPath}) moved in the static picture.");
        }

        var hung = following.Select(entry => entry.Index).ToHashSet();
        foreach (var kind in new[]
                 {
                     ActorSpeechPartKind.EyeLeft, ActorSpeechPartKind.EyeRight, ActorSpeechPartKind.Mouth,
                     ActorSpeechPartKind.TeethLower, ActorSpeechPartKind.TeethUpper, ActorSpeechPartKind.Tongue
                 })
        {
            Assert.True(prepared.Bindings.Any(binding => binding.Value.Kind == kind && hung.Contains(binding.Key)),
                $"{kind} does not follow Bip01 Head: {string.Join("; ", prepared.Issues)}");
        }

        foreach (var name in new[] { "hairwavy", "glassesblackrimmed" })
        {
            Assert.True(following.Any(entry => entry.Part.Submesh.SourceNifPath?.Contains(name,
                StringComparison.OrdinalIgnoreCase) == true), $"{name} does not follow Bip01 Head.");
        }
    }

    /// <summary>
    ///     The Dialogue tab keeps one actor service per selected load order for every response of a row
    ///     (DialogueSpeakerActorSource), as the Actors tab keeps one for every NPC it shows. Arcade Gannon's speech
    ///     scene from a service that has already composed Arcade and then Boone equals, part for part and pixel for
    ///     pixel, the scene from a service built for him alone. The service is built as the speaker preview builds it:
    ///     the selected view's appearance index, and the asset sources of the selected load order with loose files.
    ///     Near miss: a cache of an earlier composition (FaceGen texture, morphed head, equipment) leaking into the
    ///     next picture.
    /// </summary>
    [Fact]
    public async Task SelectedArcadeFromAReusedServiceEqualsAFreshService()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        // As the Dialogue tab asks for it: a standalone Fallout master has a selection view only for Dialogue.
        using var session = new SessionLoadOrder();
        var selected = Assert.IsType<LoadOrderSelectionView>(await session.GetSelectedViewAsync(master!,
            AnalysisFileType.EsmFile, loaded.Records, scan, forDialogue: true));
        var assets = AssetSourceDiscovery.Discover(master!, selected.Order.Entries.Select(entry => entry.Path),
            includeLooseFiles: true, cancellationToken: token);
        Assert.SkipWhen(!assets.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));
        const uint arcade = 0x0010C767;
        const uint boone = 0x00092BD2;

        NpcBrowserService CreateService() => Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(
            NpcAppearanceResolver.Build(selected.Order, selected.Index, token), master!, assets,
            cancellationToken: token, selectedSources: selected));
        string Compose(NpcBrowserService service, uint npc, long epoch) =>
            SceneDigest(Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(npc, epoch,
                FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, cancellationToken: token,
                selectedSources: selected)));

        string fresh;
        using (var service = CreateService())
        {
            fresh = Compose(service, arcade, 1);
        }

        using (var service = CreateService())
        {
            Assert.Equal(fresh, Compose(service, arcade, 1));
            Assert.NotEqual(fresh, Compose(service, boone, 2));
            Assert.Equal(fresh, Compose(service, arcade, 3));
        }

        output.WriteLine($"Arcade {arcade:X8} speech scene digest, fresh and after Boone {boone:X8}: {fresh}");
    }

    /// <summary>
    ///     What the renderer reads from a speech scene, in order: nodes, every part's geometry, texture paths, node and
    ///     skin, the generated textures' pixels, and the speech bindings. The preparation's source generation is left
    ///     out: each response has its own.
    /// </summary>
    private static string SceneDigest(ActorSpeechScenePreparation prepared)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Text(string? value) => hash.AppendData(Encoding.UTF8.GetBytes((value ?? "\0") + "\n"));
        void Data<T>(T[]? values) where T : unmanaged
        {
            Text(values?.Length.ToString(CultureInfo.InvariantCulture));
            if (values is not null) hash.AppendData(MemoryMarshal.AsBytes(values.AsSpan()));
        }

        var scene = prepared.Scene;
        foreach (var node in scene.Nodes)
        {
            Text(node.Name);
            Text(node.ParentIndex?.ToString(CultureInfo.InvariantCulture));
            Data(new[] { node.LocalTransform, node.WorldTransform });
        }

        foreach (var part in scene.MeshParts)
        {
            var mesh = part.Submesh;
            Text(part.Name);
            Text(part.NodeIndex?.ToString(CultureInfo.InvariantCulture));
            Text(part.FollowBoneName);
            Text(mesh.SourceNifPath);
            Text(mesh.ShapeName);
            Text(mesh.DiffuseTexturePath);
            Text(mesh.NormalMapTexturePath);
            Data(mesh.Positions);
            Data(mesh.Normals);
            Data(mesh.UVs);
            Data(mesh.Triangles);
            Data(mesh.VertexColors);
            Text(part.Skin is null ? "rigid" : "skinned");
            if (part.Skin is { } skin)
            {
                Data(skin.JointNodeIndices);
                Data(skin.InverseBindMatrices);
            }
        }

        foreach (var (path, texture) in scene.GeneratedTextures.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            Text(path);
            foreach (var level in texture.MipLevels)
            {
                Text(string.Create(CultureInfo.InvariantCulture, $"{level.Width}x{level.Height}"));
                Data(level.Pixels);
            }
        }

        foreach (var (index, binding) in prepared.Bindings.OrderBy(pair => pair.Key))
        {
            Text(string.Create(CultureInfo.InvariantCulture, $"{index}:{binding.Kind}:{binding.ShapeBlockIndex}"));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    ///     The engine builds, textures and lip-syncs both sets of teeth and the tongue (RACE INDX 3 to 5) as it does
    ///     the mouth, so each must reach the scene with exactly one captured, bound destination.
    /// </summary>
    private static void AssertTeethAndTongueBound(ActorSpeechScenePreparation prepared)
    {
        foreach (var kind in new[]
                 {
                     ActorSpeechPartKind.TeethLower, ActorSpeechPartKind.TeethUpper, ActorSpeechPartKind.Tongue
                 })
        {
            Assert.True(prepared.Bindings.Values.Count(binding => binding.Kind == kind) == 1,
                $"{kind} is not bound exactly once: {string.Join("; ", prepared.Issues)}");
        }
    }

    /// <summary>
    ///     Both sets of teeth carry the engine's shared alpha property: test GREATER 100 with blending off
    ///     (FalloutFacePartAlphaPolicy). The teeth NIFs author blending with no test, so a kept NIF alpha fails.
    /// </summary>
    private static void AssertEngineTeethAlpha(ActorSpeechPartKind kind,
        BethesdaMultitool.Core.Formats.Nif.Rendering.RenderableSubmesh mesh)
    {
        if (kind is not (ActorSpeechPartKind.TeethLower or ActorSpeechPartKind.TeethUpper))
        {
            return;
        }

        Assert.False(mesh.HasAlphaBlend, $"{kind} still blends.");
        Assert.True(mesh.HasAlphaTest, $"{kind} has no alpha test.");
        Assert.Equal(4, mesh.AlphaTestFunction);
        Assert.Equal(100, mesh.AlphaTestThreshold);
    }
}
