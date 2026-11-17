using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>One skeleton-folder idle file an NPC's static pose may be sampled from, and why.</summary>
internal readonly record struct ActorIdlePoseCandidate(string Path, BethesdaViewerActorIdleReason Reason);

/// <summary>The skeleton-folder idle files an NPC's static pose is probed from, in probe order.</summary>
internal static class ActorIdlePoseCandidates
{
    // Fallout 3 / New Vegas: locomotion\mtidle.kf; Oblivion: idle.kf (NpcSkeletonLoader probe order).
    private static readonly string[] StandardRelativePaths = ["locomotion\\mtidle.kf", "idle.kf"];

    /// <summary>The standard idle files to try for a skeleton folder, in the order they are tried.</summary>
    /// <param name="skeletonDirectory">ResolveSkeletonDirectory output, ending in a separator.</param>
    /// <returns>For each standard file, the folder's own copy, then (for a _female folder) the _male copy.</returns>
    internal static ActorIdlePoseCandidate[] Standard(string skeletonDirectory)
    {
        ArgumentNullException.ThrowIfNull(skeletonDirectory);
        var female = skeletonDirectory.Contains("_female", StringComparison.OrdinalIgnoreCase);
        var maleDirectory = female
            ? skeletonDirectory.Replace("_female", "_male", StringComparison.OrdinalIgnoreCase)
            : skeletonDirectory;
        var candidates = new List<ActorIdlePoseCandidate>(StandardRelativePaths.Length * 2);
        foreach (var relativePath in StandardRelativePaths)
        {
            candidates.Add(new ActorIdlePoseCandidate(
                skeletonDirectory + relativePath, BethesdaViewerActorIdleReason.SkeletonFolderIdle));
            if (female)
            {
                candidates.Add(new ActorIdlePoseCandidate(
                    maleDirectory + relativePath, BethesdaViewerActorIdleReason.MaleSkeletonFallback));
            }
        }

        return candidates.ToArray();
    }

    /// <summary>Picks the first candidate that is present.</summary>
    /// <returns>The first candidate whose path <paramref name="isPresent" /> accepts, else null.</returns>
    internal static ActorIdlePoseCandidate? SelectFirst(IEnumerable<ActorIdlePoseCandidate> candidates,
        Func<string, bool> isPresent)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(isPresent);
        foreach (var candidate in candidates)
        {
            if (isPresent(candidate.Path))
            {
                return candidate;
            }
        }

        return null;
    }
}
