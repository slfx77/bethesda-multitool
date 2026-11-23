using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>One original Boone response through selected plugin, authored head target and full-actor preparation.</summary>
/// <param name="output">Retains the exact original source and assembled node identities without copying payloads.</param>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ActorSpeechHeadRetailTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SelectedOriginalBooneBindsAuthoredHeadAndPreparesHisHashedVoiceResponse()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        var voiceArchive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Voices1.bsa");
        Assert.SkipWhen(master is null || voiceArchive is null,
            RealAssetPaths.SkipMessage("Installed FalloutNV.esm and Fallout - Voices1.bsa"));
        Assert.True(string.Equals(Path.GetDirectoryName(master!), Path.GetDirectoryName(voiceArchive!),
            StringComparison.OrdinalIgnoreCase), "The selected master and voice archive must belong to the same original Data directory.");
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor); // The shared cache owns this result and its mapping.
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.Equal(BethesdaGame.FalloutNewVegas, scan.Game);
        var order = PluginLoadOrder.Create([master!], false, PluginLoadOrder.ReadMasters);
        var selected = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]);
        Assert.Empty(selected.Order.MissingMasters);
        Assert.True(selected.HasCompleteGameSettingSources);
        var identity = ActorSourceIdentity.FromSelectedView(selected);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);

        const uint boone = 0x00092BD2;
        const uint infoId = 0x00096530;
        const long generation = 109;
        const string voiceName = "MaleUniqueCraigBoone";
        const string voiceStem = "sound/voice/falloutnv.esm/maleuniquecraigboone/vdialoguec_craigboonewantm_00096530_1";
        var npc = resolver.GetAllNpcs()[boone];
        Assert.Equal("CraigBoone", npc.EditorId);
        // The appearance scanner reads VTCK only for Skyrim. The selected semantic record owns FNV voice identity.
        var selectedNpc = Assert.Single(selected.Records.Npcs, record => record.FormId == boone);
        Assert.Equal(npc.EditorId, selectedNpc.EditorId);
        var voiceId = Assert.IsType<uint>(selectedNpc.VoiceType);
        Assert.Equal(voiceName, selected.Records.FormIdToEditorId[voiceId]);
        Assert.Equal("VTYP", selected.Index.Records[voiceId].Winner.Signature);
        var info = Assert.Single(selected.Records.Dialogues, record => record.FormId == infoId);
        Assert.Contains(info.Responses, response => response.ResponseNumber == 1);
        Assert.True(info.SpeakerFormId is null or 0 || info.SpeakerFormId == boone,
            "An explicit INFO speaker must agree with the selected actor; dialogue conditions are not evaluated here.");
        var inspection = Assert.IsType<ActorInspection>(new ActorInspector(selected.Records, identity)
            .Inspect(boone, false, 5, 7, token));
        var inventory = Assert.IsType<ActorInventoryGeneration>(inspection.Generation);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(boone, Path.GetFileName(master),
            generation: inventory));
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master!, archives, cancellationToken: token));
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(boone, generation,
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, generation: inventory,
            cancellationToken: token, selectedSources: selected));

        var target = Assert.IsType<ActorSpeechHeadTarget>(prepared.HeadTarget);
        Assert.Equal(0x1Du, target.Source.LoadOrderFormId);
        Assert.Equal("BPTD", target.Source.Signature);
        Assert.Equal(selected.Index.Records[0x1D].Winner, target.Source);
        Assert.Equal(selected.Index.Records[boone].Winner, target.NpcSource);
        Assert.Equal(boone, target.NpcFormId);
        Assert.Equal(generation, target.SourceGeneration);
        Assert.Equal(Assert.Single(scan.MainRecords, record => record.RecordType == "BPTD" && record.FormId == 0x1D).Offset,
            target.Source.Offset);
        Assert.Equal(Assert.Single(scan.MainRecords, record => record.RecordType == "NPC_" && record.FormId == boone).Offset,
            target.NpcSource.Offset);
        var bodyParts = Assert.Single(selected.Records.BodyPartData, record => record.FormId == 0x1D);
        Assert.True(bodyParts.HasCompleteOrderedParts);
        var selectedPart = Assert.Single(bodyParts.OrderedParts, part => part.PartType == target.PartType);
        Assert.Equal(0x22, selectedPart.Flags & 0x22);
        Assert.Equal(selectedPart.IkStartNodeName, target.NodeName);
        var node = prepared.Scene.Nodes[target.NodeIndex];
        Assert.Equal(BethesdaViewerNodeRole.Skeleton, node.Role);
        Assert.Equal(target.SourceBlockIndex, node.SourceBlockIndex);
        Assert.True(string.Equals(target.NodeName, node.LookupName, StringComparison.OrdinalIgnoreCase));
        var portrait = Assert.IsType<BethesdaActorPortraitBinding>(prepared.Scene.ActorPortrait);
        Assert.Equal(portrait.HeadNode, target.NodeIndex);
        target.ValidateSource(prepared.Scene, generation, token);

        var kinds = prepared.Bindings.Values.Select(binding => binding.Kind).ToHashSet();
        Assert.Contains(ActorSpeechPartKind.Head, kinds);
        Assert.Contains(ActorSpeechPartKind.Mouth, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeLeft, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeRight, kinds);
        Assert.NotEmpty(appearance.EquippedItems!);
        Assert.Contains(prepared.Scene.MeshParts, part => appearance.EquippedItems!.Any(item =>
            ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath)));
        Assert.True(prepared.Scene.MeshParts.Any(part =>
            appearance.UpperBodyNifPath is { } body && ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, body) ||
            appearance.EquippedItems!.Any(item => (item.BipedFlags & 0x04) != 0 &&
                ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath))),
            "The complete actor must retain its body or the selected slot-4 replacement.");
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);

        using var voices = GameFileSystem.OpenArchive(voiceArchive!);
        var entries = voices.EnumerateFilesBounded(voiceStem, 8);
        Assert.False(entries.IsTruncated);
        var response = DialogueAudioIndex.Create(entries.Entries, token)
            .Resolve(new DialogueAudioIdentity("FalloutNV.esm", infoId, 1, voiceName));
        Assert.Equal(DialogueAudioMatchState.Resolved, response.State);
        var candidate = Assert.Single(response.Candidates);
        var speakers = FalloutDialogueSpeakers.Resolve(selected, candidate, info, token);
        Assert.Equal(boone, Assert.Single(speakers.Candidates).FormId);
        Assert.True(speakers.DeclaredSpeaker is null || speakers.DeclaredSpeaker == boone);
        Assert.True(string.Equals(voiceStem + ".ogg", candidate.Audio.Path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
        var lipEntry = Assert.Single(candidate.LipCompanions);
        Assert.True(string.Equals(voiceStem + ".lip", lipEntry.Path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
        var lip = Assert.IsType<GameFileReadResult>(voices.TryReadAllBytesBounded(lipEntry.Path, LipDecoder.MaximumEncodedBytes));
        var audio = Assert.IsType<GameFileReadResult>(voices.TryReadAllBytesBounded(candidate.Audio.Path,
            DialogueAudioPayload.ReadLimit(candidate.Audio.Path)));
        Assert.True(DialogueAudioPayload.MatchesSource(lipEntry, lip));
        Assert.True(DialogueAudioPayload.MatchesSource(candidate.Audio, audio));
        // Independent original pair identities already retained by LipSpeechRetailTests and the native Boone journey.
        Assert.Equal("ef5a3c87fbde19dd8f66f6ba5fac56f2e04ea502ec6843794bd16547a05acff8",
            Convert.ToHexStringLower(SHA256.HashData(lip.Data)));
        Assert.Equal("16b5776f527b3e71ed5498f782464ae543fbe9642b5fa5107dd0f2d41772828b",
            Convert.ToHexStringLower(SHA256.HashData(audio.Data)));
        var timeline = LipDecoder.Decode(lip.Data, token);
        Assert.Equal(192, timeline.FrameCount);
        Assert.Equal(-4, timeline.StartingFrame);
        Assert.Equal(1u, timeline.Flags);
        var playback = ActorSpeechPlayback.Prepare(generation, selected, timeline, prepared, 60, token);
        Assert.Equal("fnv-pc-1.4-witnessed-head-defaults-2.0", playback.HeadTrackProfileId);
        Assert.Equal(0.17f, playback.SpeechDelay.Value);
        // Retained peak row 103: (4 + 104) / 30 - 0.303 = 3.297 seconds of decoded audio.
        var sample = playback.Sample(generation, TimeSpan.FromMilliseconds(3297), token);
        Assert.Contains(sample.HeadTransformWeights.ToArray(), static value => value != 0f && float.IsFinite(value));
        Assert.NotEqual(Quaternion.Identity, FnvPcSpeechHeadMotion.CreateOffset(sample.Weights.Span));
        Assert.Equal(sample.Weights.ToArray(), playback.Sample(generation, TimeSpan.FromMilliseconds(3297), token).Weights.ToArray());
        var neutral = playback.Reset(generation, token);
        Assert.Equal(new float[33], neutral.Weights.ToArray());
        foreach (var (index, binding) in prepared.Bindings)
        {
            binding.ValidatePlayback(playback);
            var mesh = prepared.Scene.MeshParts[index].Submesh;
            var rest = ActorSpeechScenePreparation.Positions(mesh.Positions);
            binding.ValidateDestination(rest, mesh.Triangles.Select(value => (int)value).ToArray(), token);
            Assert.Equal(rest, binding.GetPose(neutral, token));
            var pose = binding.GetPose(sample, token);
            Assert.All(pose, point =>
                Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)));
            if (binding.Kind == ActorSpeechPartKind.Head)
            {
                Assert.False(rest.AsSpan().SequenceEqual(pose), "The retained phoneme peak must move the original shaped head.");
            }
        }
        output.WriteLine($"Boone {boone:X8}: NPC={target.NpcSource.FilePath}@0x{target.NpcSource.Offset:X}; " +
            $"BPTD={target.Source.FileLocalFormId:X8}@0x{target.Source.Offset:X}; partSlot={target.PartType}; " +
            $"BPNI={target.NodeName}; node={target.NodeIndex}; originalBlock={target.SourceBlockIndex}; " +
            $"fullParts={prepared.Scene.MeshParts.Count}; speechBindings={prepared.Bindings.Count}; " +
            $"INFO={infoId:X8}/1; voice={candidate.Audio.Source}::{candidate.Audio.Path}; profile={playback.HeadTrackProfileId}. " +
            "Managed original-source preparation only; no native codec, audio device, rendered motion or gesture acceptance.");
    }
}
