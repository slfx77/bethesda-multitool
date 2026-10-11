using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Verifies stated actor tile dependencies against an actor service's own mesh and texture source plans: a read is
///     repeated through the same AssetSelectionSession, which hashes the bytes it returns; a miss is probed; a mesh path
///     probe and a bounded read are repeated through the same <see cref="MeshArchiveSet" />.
///     <para>
///         The first time a path is verified in an open its bytes are read and hashed. After that, a read whose selected
///         candidate (the archive or loose file, the entry, and that file's length and write time) is unchanged reuses the
///         verified hash: the repository's in-memory admission rule (AssetCacheIdentity), never persisted. It is what
///         lets the shared race head, its EGM and its EGT be read once per open rather than once per tile. A new
///         higher-priority override or a rewritten file changes the candidate and is read again. Bounded reads (the
///         head-shape proof's NIF and TRI) are small and always repeated.
///     </para>
/// </summary>
internal sealed class SelectionActorTileDependencyReader : IActorTileDependencyReader
{
    /// <summary>The attempt status AssetSelectionSession.Read records for a candidate whose bytes it returned.</summary>
    private const string ReadAttemptStatus = "read";

    private readonly Lock _gate = new();
    private readonly MeshArchiveSet _meshes;
    private readonly AssetSelectionSession _textures;
    private readonly Dictionary<string, (AssetCandidate Candidate, string Sha256)> _verified =
        new(StringComparer.OrdinalIgnoreCase);

    private long _payloadReads;

    /// <summary>Verifies against one service's sources; the caller keeps them open while this reader is used.</summary>
    /// <param name="meshes">The service's mesh archive set.</param>
    /// <param name="textures">The service's texture source plan session.</param>
    internal SelectionActorTileDependencyReader(MeshArchiveSet meshes, AssetSelectionSession textures)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(textures);
        _meshes = meshes;
        _textures = textures;
    }

    /// <summary>Selected reads whose bytes were read and hashed (verified-hash reuse excluded), for diagnostics and tests.</summary>
    internal long PayloadReads => Interlocked.Read(ref _payloadReads);

    /// <inheritdoc />
    public ActorTileDependency Observe(ActorTileDependency dependency, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dependency);
        cancellationToken.ThrowIfCancellationRequested();
        return dependency.Kind switch
        {
            ActorTileDependencyKind.MeshRead => ObserveRead(_meshes.Selection, dependency),
            ActorTileDependencyKind.TextureRead => ObserveRead(_textures, dependency),
            ActorTileDependencyKind.MeshPathProbe => ObserveProbe(dependency),
            ActorTileDependencyKind.MeshBoundedRead => ObserveBoundedRead(dependency),
            _ => Unavailable(dependency)
        };
    }

    /// <summary>Probes the path; reads and hashes it unless the same candidate was verified earlier in this open.</summary>
    private ActorTileDependency ObserveRead(AssetSelectionSession session, ActorTileDependency dependency)
    {
        AssetSelectionReceipt probe;
        try
        {
            probe = session.Probe(dependency.RequestedPath);
        }
        catch (ArgumentException)
        {
            return Unavailable(dependency);
        }

        if (probe is { Status: AssetSelectionStatus.Missing, Attempts.IsEmpty: true })
        {
            return dependency with { Outcome = ActorTileDependencyOutcome.Missing, PayloadSha256 = null };
        }

        if (probe is not { Status: AssetSelectionStatus.Selected, Selected: { } candidate })
        {
            return Unavailable(dependency);
        }

        var memoKey = ((int)dependency.Kind).ToString(CultureInfo.InvariantCulture) + "|" +
                      dependency.RequestedPath;
        lock (_gate)
        {
            if (_verified.TryGetValue(memoKey, out var known) && known.Candidate == candidate)
            {
                return dependency with { Outcome = ActorTileDependencyOutcome.Read, PayloadSha256 = known.Sha256 };
            }
        }

        Interlocked.Increment(ref _payloadReads);
        var receipt = session.Read(dependency.RequestedPath).Receipt;
        if (receipt is not
            {
                Status: AssetSelectionStatus.Selected,
                PayloadSha256: { } sha256,
                Selected: { } read,
                Attempts: [{ Status: ReadAttemptStatus }]
            } || read != candidate)
        {
            return Unavailable(dependency);
        }

        lock (_gate)
        {
            _verified[memoKey] = (candidate, sha256);
        }

        return dependency with { Outcome = ActorTileDependencyOutcome.Read, PayloadSha256 = sha256 };
    }

    /// <summary>Repeats the creature planner's probe through the same archive set.</summary>
    private ActorTileDependency ObserveProbe(ActorTileDependency dependency)
    {
        try
        {
            var present = _meshes.TryResolvePath(dependency.RequestedPath, out _, out _);
            return dependency with
            {
                Outcome = present ? ActorTileDependencyOutcome.Present : ActorTileDependencyOutcome.Missing,
                PayloadSha256 = null
            };
        }
        catch (ArgumentException)
        {
            return Unavailable(dependency);
        }
    }

    /// <summary>Repeats the bounded read with the same limit and hashes what it returns.</summary>
    private ActorTileDependency ObserveBoundedRead(ActorTileDependency dependency)
    {
        try
        {
            if (!_meshes.TryExtractFileBounded(dependency.RequestedPath, dependency.MaximumBytes, out var data, out _,
                    out _))
            {
                return dependency with { Outcome = ActorTileDependencyOutcome.Missing, PayloadSha256 = null };
            }

            return dependency with
            {
                Outcome = ActorTileDependencyOutcome.Read,
                PayloadSha256 = Convert.ToHexStringLower(SHA256.HashData(data))
            };
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or
                                          ArgumentException or UnauthorizedAccessException)
        {
            return Unavailable(dependency);
        }
    }

    /// <summary>The same lookup, reported as not cleanly observable; it never matches.</summary>
    private static ActorTileDependency Unavailable(ActorTileDependency dependency)
    {
        return dependency with { Outcome = ActorTileDependencyOutcome.Unavailable, PayloadSha256 = null };
    }
}
