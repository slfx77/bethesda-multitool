using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Localization;

namespace BethesdaMultitool;

/// <summary>Composes the selected actor even when this Fallout line cannot drive its face.</summary>
internal sealed record DialogueActorPreview(BethesdaViewerScene Scene, ActorSpeechScenePreparation? Face,
    ActorSpeechPlayback? Playback, BethesdaViewerAnimationClip? Idle, string? FacialIssue)
{
    internal static DialogueActorPreview Prepare(NpcBrowserService service, LoadOrderSelectionView selection,
        AssetSourcePlan? meshPlan, uint speaker, long epoch, LipTimeline? timeline, uint? responseIdle,
        int updatesPerSecond, string? facialIssue, CancellationToken token)
    {
        var fallout = selection.Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
        ActorSpeechScenePreparation? face = null;
        ActorSpeechPlayback? playback = null;
        if (facialIssue is null && timeline is not null)
        {
            try
            {
                face = service.BuildSpeechViewerScene(speaker, epoch, FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
                    cancellationToken: token, selectedSources: selection)
                    ?? throw new InvalidDataException(Strings.Get("DialogueSpeech_NoActorSource"));
                if (selection.Records.Game == BethesdaGame.Skyrim) face.ValidateOriginalSkyrimTimeline(timeline, token);
                // Fallout 3 and New Vegas head motion keeps the original game's default settings.
                playback = ActorSpeechPlayback.Prepare(epoch, selection, timeline, face, updatesPerSecond, token);
            }
            catch (Exception failure) when (fallout && IsFacialDataFailure(failure))
            {
                facialIssue = failure.Message;
            }
        }
        token.ThrowIfCancellationRequested();
        var scene = face?.Scene;
        if (scene is null && fallout)
            scene = service.BuildViewerScene(speaker, headOnly: false, noEquip: false, noWeapon: false,
                cancellationToken: token);
        if (scene is null) throw new InvalidDataException(Strings.Get("DialogueSpeech_NoActorSource"));
        var idle = DialogueResponseIdle.Bind(responseIdle, selection, meshPlan, scene, token);
        return new(scene, face, playback, idle, facialIssue);
    }

    internal static bool IsFacialDataFailure(Exception error) => error is IOException or InvalidDataException or
        NotSupportedException or ArgumentException or InvalidOperationException or OverflowException or UnauthorizedAccessException;
}
