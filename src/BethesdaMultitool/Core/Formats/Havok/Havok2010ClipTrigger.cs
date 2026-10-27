// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One authored clip event; timing and event delivery are not evaluated by the reader.</summary>
/// <param name="LocalTime">Raw local event time, including negative end-relative values.</param>
/// <param name="EventId">Stored signed graph event identifier.</param>
/// <param name="Payload">Optional declared payload object identity.</param>
/// <param name="RelativeToEndOfClip">Whether the time is relative to the clip end.</param>
/// <param name="Acyclic">Stored acyclic event option.</param>
/// <param name="IsAnnotation">Whether this trigger came from an annotation.</param>
internal sealed record Havok2010ClipTrigger(
    float LocalTime,
    int EventId,
    Havok2010Address? Payload,
    bool RelativeToEndOfClip,
    bool Acyclic,
    bool IsAnnotation);
