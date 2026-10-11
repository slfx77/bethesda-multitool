using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Every input an actor tile's composition looked up in its asset sources, stated by content (plan slice A4): the
///     composition's own read receipts (each read by the SHA-256 its source plan computed over the bytes it returned,
///     each miss as a miss) and its mesh archives' unreceipted lookups (path probes and bounded reads). The list is
///     sorted and de-duplicated into one canonical order, so the same inputs always state the same set. A composition
///     that looked up anything it cannot state is refused, never approximated.
/// </summary>
internal sealed class ActorTileDependencySet
{
    /// <summary>The most dependencies one set may state; a head composition looks up a few dozen.</summary>
    internal const int MaximumItems = 4096;

    /// <summary>The longest path a dependency may state, in characters.</summary>
    internal const int MaximumPathLength = 1024;

    /// <summary>The attempt status AssetSelectionSession.Read records for a candidate whose bytes it returned.</summary>
    private const string ReadAttemptStatus = "read";

    private static readonly Comparer<ActorTileDependency> CanonicalOrder = Comparer<ActorTileDependency>.Create(Compare);

    private ActorTileDependencySet(IReadOnlyList<ActorTileDependency> items)
    {
        Items = items;
    }

    /// <summary>The stated dependencies in canonical order: by kind, path without case, byte limit, then exact path.</summary>
    internal IReadOnlyList<ActorTileDependency> Items { get; }

    /// <summary>States a composition's inputs from what it captured, or refuses.</summary>
    /// <param name="meshReads">The read receipts of the mesh source plan captured around the composition.</param>
    /// <param name="textureReads">The read receipts of the texture source plan captured around the composition.</param>
    /// <param name="meshObservations">The mesh archives' unreceipted lookups captured around the composition.</param>
    /// <param name="refusal">None on success; otherwise IncompleteDependencies.</param>
    /// <returns>
    ///     The set, or null when a receipt is ambiguous or unavailable, fell back past a failed candidate or carries no
    ///     hash, when a bounded read failed, when one lookup has two results, or when nothing was looked up at all.
    /// </returns>
    internal static ActorTileDependencySet? TryCreate(
        IEnumerable<AssetSelectionReceipt> meshReads,
        IEnumerable<AssetSelectionReceipt> textureReads,
        IEnumerable<MeshArchiveObservation> meshObservations,
        out ActorTileRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(meshReads);
        ArgumentNullException.ThrowIfNull(textureReads);
        ArgumentNullException.ThrowIfNull(meshObservations);
        var stated = new List<ActorTileDependency>();
        var complete = AddReads(stated, ActorTileDependencyKind.MeshRead, meshReads) &&
                       AddReads(stated, ActorTileDependencyKind.TextureRead, textureReads) &&
                       AddObservations(stated, meshObservations);
        var set = complete ? Canonicalize(stated) : null;
        refusal = set is null ? ActorTileRefusal.IncompleteDependencies : ActorTileRefusal.None;
        return set;
    }

    /// <summary>Accepts a list read back from storage only when it is already a canonical, valid set.</summary>
    /// <param name="items">The stored dependencies.</param>
    /// <returns>The set, or null when the list is empty, invalid, out of order or repeats a lookup.</returns>
    internal static ActorTileDependencySet? FromCanonical(IReadOnlyList<ActorTileDependency> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var set = Canonicalize(items);
        return set is not null && set.Items.SequenceEqual(items) ? set : null;
    }

    /// <summary>States already-converted dependencies in canonical order, under the same validation and refusals.</summary>
    /// <param name="items">Dependencies in any order.</param>
    /// <returns>The set, or null when the list is empty, holds an invalid dependency or gives one lookup two results.</returns>
    internal static ActorTileDependencySet? FromItems(IEnumerable<ActorTileDependency> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return Canonicalize([.. items]);
    }

    /// <summary>Converts each read receipt, or reports that one cannot be stated.</summary>
    private static bool AddReads(List<ActorTileDependency> stated, ActorTileDependencyKind kind,
        IEnumerable<AssetSelectionReceipt> receipts)
    {
        foreach (var receipt in receipts)
        {
            if (FromReceipt(kind, receipt) is not { } dependency)
            {
                return false;
            }

            stated.Add(dependency);
        }

        return true;
    }

    /// <summary>Converts each unreceipted mesh lookup, or reports that one cannot be stated.</summary>
    private static bool AddObservations(List<ActorTileDependency> stated,
        IEnumerable<MeshArchiveObservation> observations)
    {
        foreach (var observation in observations)
        {
            if (FromObservation(observation) is not { } dependency)
            {
                return false;
            }

            stated.Add(dependency);
        }

        return true;
    }

    /// <summary>
    ///     A selected read whose single attempt returned bytes, with their hash; or a clean miss (no candidate, no
    ///     attempt). Anything else (ambiguous, unavailable, a fallback past a failed or undecodable candidate, a layer
    ///     that could not be searched) cannot be stated.
    /// </summary>
    private static ActorTileDependency? FromReceipt(ActorTileDependencyKind kind, AssetSelectionReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return receipt switch
        {
            { Status: AssetSelectionStatus.Selected, PayloadSha256: { } sha256, Attempts: [{ Status: ReadAttemptStatus }] }
                => new ActorTileDependency(kind, receipt.RequestedPath, 0, ActorTileDependencyOutcome.Read, sha256),
            { Status: AssetSelectionStatus.Missing, Candidates.IsEmpty: true, Attempts.IsEmpty: true }
                => new ActorTileDependency(kind, receipt.RequestedPath, 0, ActorTileDependencyOutcome.Missing, null),
            _ => null
        };
    }

    /// <summary>A probe's answer, a bounded read's hash or a bounded miss; a failed bounded read cannot be stated.</summary>
    private static ActorTileDependency? FromObservation(MeshArchiveObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return (observation.Kind, observation.Outcome) switch
        {
            (MeshArchiveObservationKind.PathProbe, MeshArchiveObservationOutcome.Present) => new ActorTileDependency(
                ActorTileDependencyKind.MeshPathProbe, observation.RequestedPath, 0,
                ActorTileDependencyOutcome.Present, null),
            (MeshArchiveObservationKind.PathProbe, MeshArchiveObservationOutcome.Missing) => new ActorTileDependency(
                ActorTileDependencyKind.MeshPathProbe, observation.RequestedPath, 0,
                ActorTileDependencyOutcome.Missing, null),
            (MeshArchiveObservationKind.BoundedRead, MeshArchiveObservationOutcome.Read)
                when observation.PayloadSha256 is { } sha256 => new ActorTileDependency(
                    ActorTileDependencyKind.MeshBoundedRead, observation.RequestedPath, observation.MaximumBytes,
                    ActorTileDependencyOutcome.Read, sha256),
            (MeshArchiveObservationKind.BoundedRead, MeshArchiveObservationOutcome.Missing) => new ActorTileDependency(
                ActorTileDependencyKind.MeshBoundedRead, observation.RequestedPath, observation.MaximumBytes,
                ActorTileDependencyOutcome.Missing, null),
            _ => null
        };
    }

    /// <summary>
    ///     Validates, sorts and de-duplicates. One lookup stated twice with the same result is kept once (its first
    ///     spelling in exact order); with two different results the file changed under the composition, so the set is
    ///     refused.
    /// </summary>
    private static ActorTileDependencySet? Canonicalize(IReadOnlyCollection<ActorTileDependency> items)
    {
        if (items.Count == 0 || items.Any(static item => !IsValid(item)))
        {
            return null;
        }

        var canonical = new List<ActorTileDependency>(items.Count);
        foreach (var item in items.Order(CanonicalOrder))
        {
            if (canonical.Count > 0 && IsSameLookup(canonical[^1], item))
            {
                if (canonical[^1].Outcome != item.Outcome ||
                    !string.Equals(canonical[^1].PayloadSha256, item.PayloadSha256, StringComparison.Ordinal))
                {
                    return null;
                }

                continue;
            }

            canonical.Add(item);
        }

        return canonical.Count <= MaximumItems ? new ActorTileDependencySet(canonical) : null;
    }

    /// <summary>Whether a dependency can be stated at all: a known kind, a bounded path, and an outcome its kind can have.</summary>
    private static bool IsValid(ActorTileDependency item)
    {
        if (string.IsNullOrWhiteSpace(item.RequestedPath) ||
            item.RequestedPath.Length > MaximumPathLength || item.MaximumBytes < 0)
        {
            return false;
        }

        var bounded = item.Kind == ActorTileDependencyKind.MeshBoundedRead;
        if (!bounded && item.MaximumBytes != 0)
        {
            return false;
        }

        return item.Kind switch
        {
            ActorTileDependencyKind.MeshRead or ActorTileDependencyKind.TextureRead or
                ActorTileDependencyKind.MeshBoundedRead => item.Outcome switch
                {
                    ActorTileDependencyOutcome.Read => IsSha256(item.PayloadSha256),
                    ActorTileDependencyOutcome.Missing => item.PayloadSha256 is null,
                    _ => false
                },
            ActorTileDependencyKind.MeshPathProbe =>
                item.Outcome is ActorTileDependencyOutcome.Present or ActorTileDependencyOutcome.Missing &&
                item.PayloadSha256 is null,
            _ => false
        };
    }

    /// <summary>Whether a value is a lowercase hexadecimal SHA-256.</summary>
    private static bool IsSha256(string? value)
    {
        return value is { Length: 64 } && value.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
    }

    /// <summary>Whether two dependencies describe the same lookup.</summary>
    private static bool IsSameLookup(ActorTileDependency left, ActorTileDependency right)
    {
        return left.Kind == right.Kind && left.MaximumBytes == right.MaximumBytes &&
               string.Equals(left.RequestedPath, right.RequestedPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Kind, then path without case, then byte limit, then exact path, so one lookup's entries are adjacent.</summary>
    private static int Compare(ActorTileDependency? left, ActorTileDependency? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        var order = ((int)left.Kind).CompareTo((int)right.Kind);
        if (order == 0)
        {
            order = StringComparer.OrdinalIgnoreCase.Compare(left.RequestedPath, right.RequestedPath);
        }

        if (order == 0)
        {
            order = left.MaximumBytes.CompareTo(right.MaximumBytes);
        }

        return order == 0 ? StringComparer.Ordinal.Compare(left.RequestedPath, right.RequestedPath) : order;
    }
}
