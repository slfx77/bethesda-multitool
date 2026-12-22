using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The clips an Oblivion PSP character's body can play, the one its first state names foremost, and what a scene says
///     about them.
/// </summary>
/// <remarks>
///     <para>
///         A clip comes from the character's own member, else from the set <c>CCharacterBehaviour</c> 12 names; one name
///         in both is the character's own. A clip numbers its tracks as the body's hierarchy does, so a clip with
///         another number of nodes belongs to another skeleton and is left out. Measured over the six builds
///         (TestOutput/mobile-20261111/PSP-ACTORS/stage2/resolve.py).
///     </para>
///     <para>
///         The state list names the idle clip of every character that has one. That the game starts in the list's first
///         state is Inferred from that. Every clip is repeated here; which of them the game repeats is not read.
///     </para>
/// </remarks>
/// <param name="Clips">The clips by name, the first one foremost.</param>
/// <param name="Notes">What the scene says about them.</param>
internal sealed record OblivionPspActorMotion(
    IReadOnlyList<(string Name, OblivionPspClip Clip)> Clips,
    IReadOnlyList<string> Notes)
{
    /// <summary>Reads a character's clips.</summary>
    /// <param name="source">The pack's models.</param>
    /// <param name="actor">What the character is drawn from.</param>
    /// <param name="skeleton">The body's hierarchy, or null when it has none.</param>
    /// <param name="token">Cancels the reads.</param>
    /// <returns>The clips and their notes.</returns>
    public static OblivionPspActorMotion Read(OblivionPspMemberSource source, OblivionPspActorModel actor,
        OblivionPspSkeleton? skeleton, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(actor);
        if (skeleton is null)
        {
            return new OblivionPspActorMotion([], []);
        }

        var clips = new List<(string Name, OblivionPspClip Clip)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var otherSkeleton = 0;
        var unread = 0;
        foreach (var member in new[] { actor.Member, actor.AnimationMember }.OfType<string>()
                     .Distinct(StringComparer.Ordinal))
        {
            foreach (var (name, payload) in source.ReadResources(member, OblivionPspClip.ResourceType, token))
            {
                token.ThrowIfCancellationRequested();
                if (OblivionPspClip.TryRead(payload, out _) is not { Duration: > 0 } clip)
                {
                    unread++;
                }
                else if (clip.Tracks.Count != skeleton.Nodes.Count)
                {
                    otherSkeleton++;
                }
                else if (names.Add(OblivionPspSpareParts.Fold(name)))
                {
                    clips.Add((name.Length == 0 ? "clip" : name, clip));
                }
            }
        }

        var notes = new List<string>();
        if (clips.Count > 0)
        {
            var state = actor.Member is null
                ? null
                : source.ReadResources(actor.Member, OblivionPspStateList.ResourceType, token)
                    .Select(static list => OblivionPspStateList.TryRead(list.Payload)).FirstOrDefault();
            notes.Add(PutFirst(clips, state));
        }

        Count(otherSkeleton, "is made for another skeleton and left out", "are made for another skeleton and left out");
        Count(unread, "does not read", "do not read");
        return new OblivionPspActorMotion(clips.AsReadOnly(), notes.AsReadOnly());

        void Count(int count, string one, string more)
        {
            if (count > 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{count} {(count == 1 ? "clip " + one : "clips " + more)}"));
            }
        }
    }

    /// <summary>Moves the clip to start with to the front and says why it is that one.</summary>
    private static string PutFirst(List<(string Name, OblivionPspClip Clip)> clips, OblivionPspStateList? state)
    {
        var named = state is null
            ? -1
            : clips.FindIndex(clip => string.Equals(OblivionPspSpareParts.Fold(clip.Name),
                OblivionPspSpareParts.Fold(state.Clip), StringComparison.Ordinal));
        var idle = clips.FindIndex(static clip =>
            OblivionPspSpareParts.Fold(clip.Name).Contains("IDLE", StringComparison.Ordinal));
        var first = named >= 0 ? named : Math.Max(idle, 0);
        var chosen = clips[first];
        clips.RemoveAt(first);
        clips.Insert(0, chosen);
        return named >= 0
            ? $"starts with {chosen.Name}, the clip of its first state, {state!.State}"
            : $"starts with {chosen.Name}, this tool's choice: " + (state is null
                ? "it has no state list"
                : $"its first state, {state.State}, names {state.Clip}, which no clip here answers");
    }

    /// <summary>The clips as the viewer plays them.</summary>
    /// <param name="joints">The scene node of each hierarchy node.</param>
    /// <returns>The viewer's clips, in order.</returns>
    public IEnumerable<BethesdaViewerAnimationClip> ViewerClips(IReadOnlyList<int> joints)
    {
        ArgumentNullException.ThrowIfNull(joints);
        return Clips.Select(clip => new BethesdaViewerAnimationClip(clip.Name, 0f, clip.Clip.Duration, true,
            [.. clip.Clip.Tracks.Select((keys, node) => Track(joints[node], keys))], [], []));
    }

    private static BethesdaViewerNodeAnimationTrack Track(int node, IReadOnlyList<OblivionPspClipKey> keys)
    {
        return new BethesdaViewerNodeAnimationTrack(node, 1f, 0f,
            BethesdaViewerKeyInterpolation.Linear,
            [.. keys.Select(static key => new BethesdaViewerQuaternionKey(key.Time, Quaternion.Normalize(key.Rotation)))],
            BethesdaViewerKeyInterpolation.Linear,
            [.. keys.Select(static key => new BethesdaViewerVector3Key(key.Time, key.Translation))],
            BethesdaViewerKeyInterpolation.Linear, []);
    }
}
