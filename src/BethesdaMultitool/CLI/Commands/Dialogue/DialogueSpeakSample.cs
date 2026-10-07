using BethesdaMultitool.Core.Actors.Dialogue;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>One evaluated <c>dialogue speak</c> sample.</summary>
/// <param name="AudioSeconds">The sample time in seconds of decoded audio.</param>
/// <param name="QueueSeconds">The same time on the speech queue: audio time plus the audio delay.</param>
/// <param name="Weights">The cursor's 33 weights at that time, in LIP track order.</param>
/// <param name="Frame">The rig's frame, or null when no part was requested.</param>
/// <param name="Png">The PNG's file name inside the output directory, or null when none was written.</param>
internal sealed record DialogueSpeakSample(double AudioSeconds, double QueueSeconds, float[] Weights,
    ActorSpeechFrame? Frame, string? Png);
