using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using SessionLoadOrder = BethesdaMultitool.LoadOrder;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Installed SE records, FUZ and authored dynamic FaceGen through the normal actor speech preparation.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimSeSpeechRetailTests(ITestOutputHelper output)
{
    [Fact]
    public async Task OriginalSelectedResponseBindsDynamicFaceAndRetainsSeekAndReset()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim.esm"));
        var voiceArchive = RealAssetPaths.SteamGameFile("Skyrim Special Edition",
            Path.Combine("Data", "Skyrim - Voices_en0.bsa"));
        Assert.SkipWhen(master is null || voiceArchive is null,
            RealAssetPaths.SkipMessage("Installed Skyrim Special Edition master and English voice archive"));
        const uint infoId = 0x3FF66;
        const string voiceName = "MaleCommonerAccented";
        using var voices = GameFileSystem.OpenArchive(voiceArchive!);
        var identity = new DialogueAudioIdentity("Skyrim.esm", infoId, 1, voiceName);
        var resolution = DialogueAudioIndex.Create(voices.EnumerateFiles("sound/voice/"), token).Resolve(identity);
        Assert.Equal(DialogueAudioMatchState.Resolved, resolution.State);
        var candidate = Assert.Single(resolution.Candidates);
        var read = Assert.IsType<GameFileReadResult>(voices.TryReadAllBytesBounded(candidate.Audio.Path,
            DialogueAudioPayload.ReadLimit(candidate.Audio.Path)));
        var decoded = DialogueAudioPayload.Create(candidate.Audio, read, token).ReadEmbeddedLip(token);
        Assert.Null(decoded.Error);
        var timeline = Assert.IsType<LipTimeline>(decoded.Timeline);
        Assert.Equal(0x0Du, timeline.Flags);
        Assert.True(timeline.FrameCount > 0);

        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var session = new SessionLoadOrder();
        var selected = Assert.IsType<LoadOrderSelectionView>(await session.GetSelectedViewAsync(master!,
            AnalysisFileType.EsmFile, loaded.Records, scan));
        var info = Assert.Single(selected.Records.Dialogues, row => row.FormId == infoId);
        Assert.Contains(info.Responses, response => response.ResponseNumber == 1);
        var voice = Assert.Single(selected.Records.FormIdToEditorId, pair => pair.Value == voiceName &&
            selected.Index.Records.TryGetValue(pair.Key, out var owner) && owner.Winner.Signature == "VTYP");
        var resolver = NpcAppearanceResolver.Build(selected.Order, selected.Index, token);
        uint? declared = info.SpeakerFormId is > 0 ? info.SpeakerFormId : null;
        // An explicit deterministic compatible actor choice, not an inference about game dialogue conditions.
        var npc = Assert.Single(resolver.GetAllNpcs().Where(pair => pair.Value.TemplateFormId is not > 0 &&
                pair.Value.VoiceTypeFormId == voice.Key && (declared is null || declared == pair.Key))
            .OrderBy(pair => pair.Key).Take(1));
        ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(candidate, identity, npc.Key, declared,
            resolver.GetOriginalSkyrimSpeechVoice(npc.Key, selected));
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master!, BsaDiscovery.Discover(master!), cancellationToken: token));
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(npc.Key, 76,
            FaceGenMorphNamePolicy.ExactSource, cancellationToken: token, selectedSources: selected));
        prepared.ValidateOriginalSkyrimTimeline(timeline, token);
        Assert.All(prepared.Rig.Parts, part =>
        {
            Assert.Equal(ActorSpeechPartStatus.Bound, part.Status);
            var nif = Assert.IsType<NifInfo>(NifParser.Parse(part.Source.NifArray));
            Assert.Equal(100u, nif.BsVersion);
            Assert.Equal("BSDynamicTriShape", nif.Blocks[part.GeometryBlockIndex!.Value].TypeName);
            var binding = Assert.Single(prepared.Bindings, pair => ReferenceEquals(pair.Value.Part, part));
            var mesh = prepared.Scene.MeshParts[binding.Key];
            Assert.NotNull(mesh.Skin);
            Assert.Equal(part.Source.HeadPart!.Definition.EditorId, mesh.Submesh.ShapeName);
            Assert.Equal(ActorSpeechScenePreparation.Positions(mesh.Submesh.Positions), part.RestPose.ToArray());
        });
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);
        var playback = ActorSpeechPlayback.Prepare(76, selected, timeline, prepared, 60, token);
        var rest = playback.Reset(76, token);
        var changed = false;
        foreach (var seconds in new[] { .25, .5, 1, 1.5, 2 })
        {
            var sample = playback.Sample(76, TimeSpan.FromSeconds(seconds), token);
            var paused = playback.Sample(76, TimeSpan.FromSeconds(seconds), token);
            foreach (var binding in prepared.Bindings.Values)
            {
                var pose = binding.GetPose(sample, token);
                Assert.Equal(pose, binding.GetPose(paused, token));
                changed |= !pose.AsSpan().SequenceEqual(binding.GetPose(rest, token));
            }
        }
        Assert.True(changed, "The original voiced response must change at least one bound facial destination.");
        var seek = playback.Sample(76, TimeSpan.FromSeconds(.5), token);
        var reset = playback.Reset(76, token);
        var replay = playback.Sample(76, TimeSpan.FromSeconds(.5), token);
        foreach (var binding in prepared.Bindings.Values)
        {
            Assert.Equal(binding.GetPose(rest, token), binding.GetPose(reset, token));
            Assert.Equal(binding.GetPose(seek, token), binding.GetPose(replay, token));
        }
        output.WriteLine($"SE NPC {npc.Key:X8} {npc.Value.EditorId}; INFO {infoId:X8}/1; " +
            $"voice {candidate.Audio.Path}; {prepared.Bindings.Count} attached original carriers. " +
            "CPU preparation and transport samples only; native audio and visible playback are not exercised.");
    }
}
