using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The disk half of one open's actor tiles (plan slice A4): tiles are stored in the application's shared thumbnail
///     cache under their full identity (<see cref="ActorTilePersistentKeys" />) and served from it on a later open
///     without composing.
///     <list type="number">
///         <item>
///             When the open is attached it is checked once (<see cref="Evaluate" />): a memory dump, an unstated record
///             file and a service whose archives leave no read receipts never persist. Otherwise, the first time a tile
///             asks, every record file is read in full and hashed on a background thread (<see cref="ActorSourceContent" />),
///             once per open. The native worker waits cancellably for that identity before its first lookup; callers
///             that do not wait may compose session-only tiles meanwhile. An open whose gallery is never shown reads nothing.
///         </item>
///         <item>
///             <see cref="TryLoad" />: the manifest stored under the actor's manifest key names every input its tile was
///             composed from. Each is repeated against the current sources (<see cref="IActorTileDependencyReader" />);
///             only when all of them match is the tile key computed and the stored pixels read.
///         </item>
///         <item>
///             <see cref="TryStore" />: a composition that stated every input stores its pixels under the tile key, then
///             its manifest under the manifest key. Anything that cannot be stated is drawn and never stored.
///         </item>
///     </list>
///     Thread-safe: the tile worker calls it while the UI thread may dispose it; disposal only stops the hashing.
/// </summary>
internal sealed class ActorTilePersistence : IDisposable
{
    private static readonly int RefusalCount = Enum.GetValues<ActorTileRefusal>().Length;

    private readonly CancellationTokenSource _cancellation = new();
    private readonly Guid _code;
    private readonly Func<ActorRecordSources, CancellationToken, (ActorSourceContent? Content, ActorTileRefusal Refusal)>
        _computeContent;

    private readonly Lock _gate = new();
    private readonly ActorTileManifestStore? _manifests;
    private readonly ActorTileRefusal _openRefusal;
    private readonly ActorThumbnailRecipe _recipe;
    private readonly ActorRecordSources _records;
    private readonly long[] _refused = new long[RefusalCount];
    private readonly ApplicationThumbnailCache? _thumbnails;
    private Task<ActorSourceContent?>? _content;
    private volatile ActorTileRefusal _contentRefusal = ActorTileRefusal.IdentityPending;
    private bool _disposed;
    private volatile ActorSourceContent? _ready;
    private long _hits;
    private long _misses;
    private long _stores;
    private long _verificationMisses;

    /// <summary>Checks the open; the records are hashed later, when a tile first asks.</summary>
    /// <param name="records">The record files as the service was attached with them.</param>
    /// <param name="dependencyRefusal">Why the service cannot state its compositions' inputs, or None.</param>
    /// <param name="recipe">How every tile of this open is drawn.</param>
    /// <param name="thumbnails">The shared pixel store, or null when there is none.</param>
    /// <param name="manifests">The dependency manifest store, or null when there is none.</param>
    /// <param name="codeIdentity">The composing code's identity.</param>
    /// <param name="computeContent">Hashes the record files on a background thread; observes its token.</param>
    internal ActorTilePersistence(
        ActorRecordSources records,
        ActorTileRefusal dependencyRefusal,
        ActorThumbnailRecipe recipe,
        ApplicationThumbnailCache? thumbnails,
        ActorTileManifestStore? manifests,
        Guid codeIdentity,
        Func<ActorRecordSources, CancellationToken, (ActorSourceContent? Content, ActorTileRefusal Refusal)>
            computeContent)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(computeContent);
        _records = records;
        _recipe = recipe;
        _thumbnails = thumbnails;
        _manifests = manifests;
        _code = codeIdentity;
        _computeContent = computeContent;
        _openRefusal = Evaluate(records.Kind, records.IsStated, dependencyRefusal, hasGeneration: false);
        if (_openRefusal == ActorTileRefusal.None && (thumbnails is null || manifests is null))
        {
            _openRefusal = ActorTileRefusal.StorageUnavailable;
        }

        if (_openRefusal != ActorTileRefusal.None)
        {
            _contentRefusal = _openRefusal;
            Logger.Instance.Info("[ActorGallery] tile disk cache off for this open: {0}.", _openRefusal);
        }
    }

    /// <summary>
    ///     The refusal that applies to every tile right now: None once the records' content identity is ready and the
    ///     open may persist; IdentityPending while it is being computed (asking starts it); otherwise why this open never
    ///     persists.
    /// </summary>
    internal ActorTileRefusal CurrentRefusal
    {
        get
        {
            if (_openRefusal != ActorTileRefusal.None)
            {
                return _openRefusal;
            }

            var hashing = StartContent();
            if (_ready is not null)
            {
                return ActorTileRefusal.None;
            }

            if (!hashing.IsCompleted)
            {
                return ActorTileRefusal.IdentityPending;
            }

            var refusal = _contentRefusal;
            return refusal is ActorTileRefusal.None or ActorTileRefusal.IdentityPending
                ? ActorTileRefusal.SourceUnreadable
                : refusal;
        }
    }

    /// <summary>Starts the records' hashing if no tile has yet, and completes when it has been computed or refused.</summary>
    internal Task ContentSettled => StartContent();

    /// <summary>Waits on the calling worker for the one record-identity task before deciding a persistent lookup.</summary>
    /// <param name="cancellationToken">Cancels this tile's wait without canceling hashing shared by later tiles.</param>
    /// <returns>The settled open refusal, or None when the current sources may be checked against a stored tile.</returns>
    internal ActorTileRefusal WaitForContent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ContentSettled.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        cancellationToken.ThrowIfCancellationRequested();
        return CurrentRefusal;
    }

    /// <summary>Tiles served from disk.</summary>
    internal long Hits => Interlocked.Read(ref _hits);

    /// <summary>Lookups that found no manifest or no stored pixels.</summary>
    internal long Misses => Interlocked.Read(ref _misses);

    /// <summary>Lookups whose manifest named an input that changed since the tile was stored.</summary>
    internal long VerificationMisses => Interlocked.Read(ref _verificationMisses);

    /// <summary>Tiles stored.</summary>
    internal long Stores => Interlocked.Read(ref _stores);

    /// <summary>Starts persistence for one open with the production hasher and the composing assembly's identity.</summary>
    /// <param name="records">The record files as the service was attached with them.</param>
    /// <param name="dependencyRefusal">Why the service cannot state its compositions' inputs, or None.</param>
    /// <param name="recipe">How every tile of this open is drawn.</param>
    /// <param name="thumbnails">The shared pixel store, or null when there is none.</param>
    /// <param name="manifests">The dependency manifest store, or null when there is none.</param>
    /// <returns>The open's persistence; dispose it after the tile worker has drained.</returns>
    internal static ActorTilePersistence Begin(ActorRecordSources records, ActorTileRefusal dependencyRefusal,
        ActorThumbnailRecipe recipe, ApplicationThumbnailCache? thumbnails, ActorTileManifestStore? manifests)
    {
        return new ActorTilePersistence(records, dependencyRefusal, recipe, thumbnails, manifests,
            ActorTilePersistentKeys.CodeIdentity, ComputeContent);
    }

    /// <summary>
    ///     The open-wide rule, checked in this order. A generated inventory never persists (tiles never compose one, and no
    ///     identity can describe one). A memory dump never persists, NPC or creature: its NPC appearances come from runtime
    ///     memory, which only the whole dump could identify, and its service opens its archives from path lists, so no
    ///     read leaves a receipt; even the creatures it reads from the companion master have no statable inputs. A record
    ///     file that cannot be stated never persists, and neither does a service that cannot state its compositions'
    ///     inputs: archives that leave no receipts (a loose-directory mount included), or an unreviewed game.
    /// </summary>
    /// <param name="kind">What the service was built from.</param>
    /// <param name="recordsStated">Whether every record file was stated.</param>
    /// <param name="dependencyRefusal">Why the service cannot state its compositions' inputs, or None.</param>
    /// <param name="hasGeneration">Whether a generated inventory shapes the compositions.</param>
    /// <returns>None when the open may persist; otherwise the first refusal that applies.</returns>
    internal static ActorTileRefusal Evaluate(ActorThumbnailSourceKind kind, bool recordsStated,
        ActorTileRefusal dependencyRefusal, bool hasGeneration)
    {
        if (hasGeneration)
        {
            return ActorTileRefusal.InventoryGeneration;
        }

        if (kind == ActorThumbnailSourceKind.MemoryDump)
        {
            return ActorTileRefusal.MemoryDump;
        }

        if (!recordsStated)
        {
            return ActorTileRefusal.SourceUnstated;
        }

        return dependencyRefusal;
    }

    /// <summary>Why the shared pixel store did not keep a tile, or None when it did.</summary>
    /// <param name="outcome">The store's outcome, or null when the owner opened no cache.</param>
    /// <param name="ownerError">The owner's last storage error, read after a null open.</param>
    /// <returns>None for a stored tile (or one already stored), else the refusal to count.</returns>
    /// <remarks>
    ///     The owner opens no cache while the limit is Off (no error) or after a retained open failure (an error), so a
    ///     null open with no error is counted as Off. A tile too large for one part at the current limit counts as
    ///     Full: a higher limit would admit it.
    /// </remarks>
    internal static ActorTileRefusal StoreRefusal(ThumbnailStoreOutcome? outcome, string? ownerError)
    {
        return outcome switch
        {
            ThumbnailStoreOutcome.Stored or ThumbnailStoreOutcome.AlreadyStored => ActorTileRefusal.None,
            ThumbnailStoreOutcome.Full or ThumbnailStoreOutcome.TooLarge => ActorTileRefusal.StorageFull,
            ThumbnailStoreOutcome.Off => ActorTileRefusal.StorageOff,
            null when ownerError is null => ActorTileRefusal.StorageOff,
            _ => ActorTileRefusal.StorageUnavailable
        };
    }

    /// <summary>Tiles not stored for a reason, by reason.</summary>
    /// <param name="refusal">The reason.</param>
    /// <returns>How many times this open refused for it.</returns>
    internal long Refused(ActorTileRefusal refusal)
    {
        return Interlocked.Read(ref _refused[(int)refusal]);
    }

    /// <summary>Serves a stored tile when its manifest's every input matches the current sources.</summary>
    /// <param name="actor">The list row.</param>
    /// <param name="reader">Repeats stated inputs against this open's sources.</param>
    /// <param name="cancellationToken">Observed before each input is repeated and by the storage reads.</param>
    /// <returns>The stored pixels, or null to compose.</returns>
    internal DecodedImage? TryLoad(NpcListItem actor, IActorTileDependencyReader reader,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(reader);
        if (ReadyContent() is not { } content || _manifests is null || _thumbnails is null)
        {
            return null;
        }

        var identity = ActorTilePersistentKeys.TryManifestIdentity(_code, _recipe, content, actor.FormId,
            actor.IsCreature);
        if (identity is null)
        {
            Refuse(ActorTileRefusal.IdentityTooLarge);
            return null;
        }

        var stated = _manifests.TryLoad(ActorTilePersistentKeys.ManifestKeyText(identity));
        if (stated is null)
        {
            Interlocked.Increment(ref _misses);
            return null;
        }

        foreach (var dependency in stated.Items)
        {
            if (!dependency.Matches(reader.Observe(dependency, cancellationToken)))
            {
                Interlocked.Increment(ref _verificationMisses);
                return null;
            }
        }

        if (ActorTilePersistentKeys.TryTileKey(identity, stated) is not { } key)
        {
            Refuse(ActorTileRefusal.IdentityTooLarge);
            return null;
        }

        var storage = _thumbnails.TryOpen(cancellationToken);
        if (storage is null)
        {
            // Off is an ordinary read miss; the subsequent store attempt records it once.
            if (_thumbnails.LastError is not null)
            {
                Refuse(ActorTileRefusal.StorageUnavailable);
            }
            return null;
        }

        var image = storage.TryRead(key, cancellationToken);
        if (image is null)
        {
            Interlocked.Increment(ref _misses);
            return null;
        }

        Interlocked.Increment(ref _hits);
        return image;
    }

    /// <summary>Stores a drawn tile whose composition stated every input; anything else is counted and not stored.</summary>
    /// <param name="actor">The list row.</param>
    /// <param name="composition">The composition that drew the tile.</param>
    /// <param name="image">The tile's pixels, as returned to the gallery.</param>
    /// <param name="cancellationToken">
    ///     The tile's token. A cancellation during the store leaves the tile unstored but still drawn: the composition is
    ///     complete, so the caller returns it rather than composing it again.
    /// </param>
    /// <returns>Whether the tile was stored.</returns>
    internal bool TryStore(NpcListItem actor, ActorSpriteComposition composition, DecodedImage image,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(image);
        var refusal = CurrentRefusal;
        if (refusal == ActorTileRefusal.None && composition.Dependencies is null)
        {
            refusal = composition.Refusal == ActorTileRefusal.None
                ? ActorTileRefusal.IncompleteDependencies
                : composition.Refusal;
        }

        if (refusal != ActorTileRefusal.None)
        {
            Refuse(refusal);
            return false;
        }

        if (ReadyContent() is not { } content || composition.Dependencies is not { } dependencies ||
            _thumbnails is null || _manifests is null)
        {
            Refuse(ActorTileRefusal.StorageUnavailable);
            return false;
        }

        var identity = ActorTilePersistentKeys.TryManifestIdentity(_code, _recipe, content, actor.FormId,
            actor.IsCreature);
        var key = identity is null ? null : ActorTilePersistentKeys.TryTileKey(identity, dependencies);
        if (identity is null || key is null)
        {
            Refuse(ActorTileRefusal.IdentityTooLarge);
            return false;
        }

        try
        {
            var storage = _thumbnails.TryOpen(cancellationToken);
            var storeRefusal = StoreRefusal(storage?.Store(key, image, cancellationToken), _thumbnails.LastError);
            if (storeRefusal != ActorTileRefusal.None)
            {
                Refuse(storeRefusal);
                return false;
            }

            // Pixels first: a manifest may only ever point at a tile that exists, or at nothing (a miss).
            _manifests.Store(ActorTilePersistentKeys.ManifestKeyText(identity), dependencies);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        Interlocked.Increment(ref _stores);
        return true;
    }

    /// <summary>Counts a tile drawn without the disk cache, for the reason the producer saw.</summary>
    /// <param name="refusal">The current refusal; None is ignored.</param>
    internal void NoteUnpersisted(ActorTileRefusal refusal)
    {
        if (refusal != ActorTileRefusal.None)
        {
            Refuse(refusal);
        }
    }

    /// <summary>One line of counters for the diagnostic log.</summary>
    /// <returns>Hits, misses, verification misses, stores and every non-zero refusal.</returns>
    internal string Describe()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture,
            $"hits={Hits} misses={Misses} verificationMisses={VerificationMisses} stores={Stores}");
        foreach (var refusal in Enum.GetValues<ActorTileRefusal>())
        {
            var count = Refused(refusal);
            if (count > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $" {refusal}={count}");
            }
        }

        return text.ToString();
    }

    /// <summary>Stops the background hashing; tiles in flight may still read and store.</summary>
    public void Dispose()
    {
        Task<ActorSourceContent?>? content;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            content = _content;
        }

        _cancellation.Cancel();
        if (content is null)
        {
            _cancellation.Dispose();
            return;
        }

        _ = content.ContinueWith(
            static (_, state) => ((CancellationTokenSource)state!).Dispose(),
            _cancellation,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>The production hasher.</summary>
    private static (ActorSourceContent? Content, ActorTileRefusal Refusal) ComputeContent(ActorRecordSources records,
        CancellationToken cancellationToken)
    {
        var content = ActorSourceContent.TryCompute(records, cancellationToken, out var refusal);
        return (content, refusal);
    }

    /// <summary>The content identity when it is ready and the open may persist; otherwise null.</summary>
    private ActorSourceContent? ReadyContent()
    {
        return CurrentRefusal == ActorTileRefusal.None ? _ready : null;
    }

    /// <summary>The records' hashing task, started on first use unless the open is refused or disposed.</summary>
    private Task<ActorSourceContent?> StartContent()
    {
        lock (_gate)
        {
            if (_content is not null)
            {
                return _content;
            }

            if (_openRefusal != ActorTileRefusal.None || _disposed)
            {
                _content = Task.FromResult<ActorSourceContent?>(null);
                return _content;
            }

            var token = _cancellation.Token;
            _content = Task.Factory.StartNew(
                () => Compute(token),
                token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            return _content;
        }
    }

    /// <summary>Runs the hasher on the background thread and records the outcome before the task completes.</summary>
    private ActorSourceContent? Compute(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        ActorSourceContent? content;
        ActorTileRefusal refusal;
        try
        {
            (content, refusal) = _computeContent(_records, cancellationToken);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                                          NotSupportedException or SecurityException)
        {
            (content, refusal) = (null, ActorTileRefusal.SourceUnreadable);
        }

        if (content is not null)
        {
            refusal = ActorTileRefusal.None;
        }
        else if (refusal == ActorTileRefusal.None)
        {
            refusal = ActorTileRefusal.SourceUnreadable;
        }

        _contentRefusal = refusal;
        _ready = content;
        var elapsed = Stopwatch.GetElapsedTime(started);
        if (content is null)
        {
            Logger.Instance.Info("[ActorGallery] tile disk cache off for this open: {0} ({1:N0} ms).",
                refusal, elapsed.TotalMilliseconds);
        }
        else
        {
            Logger.Instance.Info("[ActorGallery] record content identity ready: {0} file(s), {1:N0} bytes, {2:N0} ms.",
                content.Files.Count, content.TotalBytes, elapsed.TotalMilliseconds);
        }

        return content;
    }

    /// <summary>Counts a refusal, logging the first of each reason this open.</summary>
    private void Refuse(ActorTileRefusal refusal)
    {
        if (Interlocked.Increment(ref _refused[(int)refusal]) == 1)
        {
            Logger.Instance.Info("[ActorGallery] a tile stays off the disk cache: {0} (first this open).", refusal);
        }
    }
}
