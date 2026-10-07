using BethesdaMultitool.Core.Actors.Dialogue;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>The evaluated samples of one <c>dialogue speak</c> run and the render view they were drawn with.</summary>
/// <param name="View">The fixed render view, or null when no PNG is written.</param>
/// <param name="Samples">Every sample, in ascending time.</param>
internal sealed record DialogueSpeakProbe(ActorSpeechRenderView? View, IReadOnlyList<DialogueSpeakSample> Samples);
