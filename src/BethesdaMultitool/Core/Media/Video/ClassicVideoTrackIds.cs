using System.Globalization;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     Stable track occurrence identities for the classic movie adapters, derived from the caller's identity of the
///     source occurrence (the browser passes its source, generation, path, provenance and SHA-256) and the track's slot.
/// </summary>
internal static class ClassicVideoTrackIds
{
    /// <summary>The identity of a movie's one video track.</summary>
    /// <param name="occurrenceId">The caller's stable identity of the movie occurrence.</param>
    /// <returns>The occurrence identity followed by <c>#video:0</c>.</returns>
    internal static string Video(string occurrenceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        return occurrenceId + "#video:0";
    }

    /// <summary>The identity of the audio track in a native slot.</summary>
    /// <param name="occurrenceId">The caller's stable identity of the movie occurrence.</param>
    /// <param name="nativeIndex">The container's own track slot.</param>
    /// <returns>The occurrence identity followed by <c>#audio:</c> and the slot.</returns>
    internal static string Audio(string occurrenceId, int nativeIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        ArgumentOutOfRangeException.ThrowIfNegative(nativeIndex);
        return occurrenceId + "#audio:" + nativeIndex.ToString(CultureInfo.InvariantCulture);
    }
}
