using System.Security.Cryptography;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The per-item cache scope <see cref="NifModelReader" /> requires. The operation creates one per item and disposes
///     it after the read and all companion work; it retains nothing across items, so the first read binds it to its
///     occurrence and a read of another occurrence is refused.
/// </summary>
/// <remarks>
///     Texture companions (plan section 4, "Resolution") are read through <see cref="ReadCompanion" />, bounded by what is
///     left of <see cref="MaximumCompanionBytes" />, hashed with SHA-256 and accounted together with every DDX relayout
///     output (<see cref="TryAccount" />). The texture source reads each occurrence once (it memoizes by request, by
///     occurrence and by digest). The scope keeps the accounting and the digests, not the payloads: each image owns its
///     single retained copy, so the budget bounds what one read may pull in without doubling it.
///     Distant-object mesh scopes share the remaining aggregate allowance. A cursor or child scope that fails
///     retirement stays owned by this cache; admission closes and the caller can retry <see cref="DisposeAsync" />.
/// </remarks>
public sealed class NifModelReadCache : IModelReadCacheScope
{
    /// <summary>The default companion budget: encoded texture bytes plus DDX relayout outputs per item.</summary>
    public const long DefaultMaximumCompanionBytes = 256L * 1024 * 1024;

    private readonly Dictionary<AssetReference, string> _digests = [];
    private readonly List<Stream> _streams = [];
    private readonly List<NifModelReadCache> _children = [];
    private bool _disposed;
    private bool _retiring;
    private AssetReference? _owner;

    /// <summary>Creates a scope with the default companion budget.</summary>
    public NifModelReadCache()
        : this(DefaultMaximumCompanionBytes)
    {
    }

    /// <summary>Creates a scope with an explicit companion budget.</summary>
    /// <param name="maximumCompanionBytes">The positive budget for texture bytes and relayout outputs.</param>
    public NifModelReadCache(long maximumCompanionBytes)
        : this(maximumCompanionBytes, allowEmpty: false)
    {
    }

    private NifModelReadCache(long maximumCompanionBytes, bool allowEmpty)
    {
        if (allowEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maximumCompanionBytes);
        }
        else
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCompanionBytes);
        }

        MaximumCompanionBytes = maximumCompanionBytes;
    }

    /// <summary>The occurrence this scope serves, once a read has bound it; null before the first read.</summary>
    public AssetReference? Owner => _owner;

    /// <summary>The companion budget in bytes.</summary>
    public long MaximumCompanionBytes { get; }

    /// <summary>The companion bytes accounted so far.</summary>
    public long AccountedBytes { get; private set; }

    /// <summary>The SHA-256 of every companion occurrence read so far.</summary>
    public IReadOnlyDictionary<AssetReference, string> Digests => _digests;

    /// <summary>Releases independent handles, retaining only failures for a later retry; all later reads are refused.</summary>
    /// <exception cref="AggregateException">Some handles could not retire; retry this same cache.</exception>
    public async ValueTask DisposeAsync()
    {
        _retiring = true;
        List<Exception>? failures = null;
        for (var i = _children.Count - 1; i >= 0; i--)
        {
            try
            {
                await _children[i].DisposeAsync().ConfigureAwait(false);
                _children.RemoveAt(i);
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }
        }

        for (var i = _streams.Count - 1; i >= 0; i--)
        {
            try
            {
                await _streams[i].DisposeAsync().ConfigureAwait(false);
                _streams.RemoveAt(i);
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("NIF companion retirement is incomplete; retry the same cache.", failures);
        }

        _disposed = true;
        _owner = null;
        _digests.Clear();
        AccountedBytes = 0;
    }

    /// <summary>Binds the scope to the occurrence being read, or confirms it is the one already bound.</summary>
    /// <exception cref="ObjectDisposedException">The scope was disposed.</exception>
    /// <exception cref="ArgumentException">The scope already served another occurrence.</exception>
    internal void Bind(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed || _retiring, this);
        if (_owner is null)
        {
            _owner = reference;
            return;
        }

        if (!_owner.Equals(reference))
        {
            throw new ArgumentException(
                "This NIF read cache already served another item; the operation must create one per item.",
                nameof(reference));
        }
    }

    /// <summary>
    ///     Reads one companion occurrence under the remaining budget and hashes it. The borrowed stream is disposed; the
    ///     source stays owned by the resolver's caller. Failed stream retirement is propagated and remains retryable.
    /// </summary>
    /// <param name="item">The exact retained source occurrence.</param>
    /// <param name="cancellationToken">Cancels opening and reading, without abandoning cleanup.</param>
    /// <param name="maximumSourceBytes">An optional tighter per-source cap, enforced even when length is unknown.</param>
    /// <returns>The bytes and digest, or a failure reason (budget exhausted, unreadable).</returns>
    internal NifCompanionRead ReadCompanion(ModelSourceItem item, CancellationToken cancellationToken,
        int maximumSourceBytes = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(item);
        ObjectDisposedException.ThrowIf(_disposed || _retiring, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSourceBytes);
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = Math.Min(MaximumCompanionBytes - AccountedBytes, maximumSourceBytes);
        if (item.Length is { } declared && declared > remaining)
        {
            return NifCompanionRead.Failed(
                $"its {declared} bytes exceed the {remaining}-byte read allowance under the {MaximumCompanionBytes}-byte companion budget");
        }

        byte[] bytes;
        var retirementFailed = false;
        try
        {
            var input = item.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            _streams.Add(input);
            Exception? readFailure = null;
            try
            {
                var limit = (int)Math.Min(remaining, Array.MaxLength);
                bytes = NifModelReader.ReadBytes(input, limit, cancellationToken);
            }
            catch (Exception failure)
            {
                readFailure = failure;
                throw;
            }
            finally
            {
                try
                {
                    input.Dispose();
                    _streams.RemoveAt(_streams.FindIndex(stream => ReferenceEquals(stream, input)));
                }
                catch when (readFailure is not null)
                {
                    retirementFailed = true;
                    _retiring = true;
                    // The original read failure remains primary; the caller still owns this cursor for retry.
                }
                catch
                {
                    retirementFailed = true;
                    _retiring = true;
                    throw;
                }
            }
        }
        catch (NotSupportedException) when (!retirementFailed)
        {
            return NifCompanionRead.Failed(
                $"it exceeds the {remaining}-byte read allowance under the {MaximumCompanionBytes}-byte companion budget");
        }
        catch (Exception failure) when (!retirementFailed && (failure is IOException or UnauthorizedAccessException))
        {
            return NifCompanionRead.Failed("it could not be read: " + failure.Message);
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        _digests[item.Reference] = sha256;
        AccountedBytes += bytes.Length;
        return NifCompanionRead.Succeeded(bytes, sha256);
    }

    /// <summary>Retains a nested NIF scope under the parent's remaining aggregate companion allowance.</summary>
    internal NifModelReadCache CreateChild()
    {
        ObjectDisposedException.ThrowIf(_disposed || _retiring, this);
        var remaining = MaximumCompanionBytes - AccountedBytes;
        var child = new NifModelReadCache(remaining, allowEmpty: true);
        _children.Add(child);
        return child;
    }

    /// <summary>Accounts a completed child before retiring it; a failed retirement stays owned for retry.</summary>
    internal void CompleteChild(NifModelReadCache child)
    {
        if (!_children.Contains(child))
        {
            throw new ArgumentException("The NIF child cache is not owned by this read.", nameof(child));
        }

        if (!TryAccount(child.AccountedBytes))
        {
            throw new NotSupportedException("The nested NIF exceeds the aggregate companion budget.");
        }

        foreach (var (reference, digest) in child.Digests)
        {
            _digests[reference] = digest;
        }

        try
        {
            child.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _children.Remove(child);
        }
        catch
        {
            _retiring = true;
            throw;
        }
    }

    /// <summary>Accounts produced bytes (a DDX relayout output) against the budget.</summary>
    /// <returns>False, and nothing accounted, when the bytes would exceed the budget.</returns>
    internal bool TryAccount(long bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed || _retiring, this);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (bytes > MaximumCompanionBytes - AccountedBytes)
        {
            return false;
        }

        AccountedBytes += bytes;
        return true;
    }
}
