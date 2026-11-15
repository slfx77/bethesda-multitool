using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Resources;

/// <summary>Reserves streamed texture and staging allocations against a live hold's existing charge.</summary>
/// <remarks>Exact callers bypass the hold, not accounting. Charges survive ownership transfer until actual disposal.</remarks>
internal sealed class TextureUploadMemoryAdmission
{
    private readonly Lock _gate = new();
    private long _defaultBytes;
    private long _uploadBytes;
    private long _ceiling;
    private long _revision;
    private int _retiring;
    private bool _held;
    private bool _closed;

    /// <summary>Gets reserved or allocated DEFAULT bytes, including deferred retirement.</summary>
    internal long DefaultBytes
    {
        get
        {
            lock (_gate)
            {
                return _defaultBytes;
            }
        }
    }

    /// <summary>Gets reserved or allocated UPLOAD bytes, including copy-fence retirement.</summary>
    internal long UploadBytes
    {
        get
        {
            lock (_gate)
            {
                return _uploadBytes;
            }
        }
    }

    /// <summary>Gets whether any allocation is awaiting its actual retirement callback.</summary>
    internal bool RetirementPending
    {
        get
        {
            lock (_gate)
            {
                return _retiring != 0;
            }
        }
    }

    /// <summary>Invalidates denied work only when policy or actual released capacity changes.</summary>
    internal long Revision
    {
        get
        {
            lock (_gate)
            {
                return _revision;
            }
        }
    }

    /// <summary>Gets whether the live hold currently leaves no room for another positive allocation.</summary>
    internal bool GrowthStopped
    {
        get
        {
            lock (_gate)
            {
                return _closed || (_held && _defaultBytes + _uploadBytes >= _ceiling);
            }
        }
    }

    /// <summary>Publishes live pressure before dispatch; an existing hold never resets its ceiling upward.</summary>
    /// <param name="enabled">False for exact capture/export; existing charges remain tracked.</param>
    /// <param name="growthBlocked">Current pressure forbids growth when live admission is enabled.</param>
    internal void SetLiveMemoryAdmission(bool enabled, bool growthBlocked)
    {
        lock (_gate)
        {
            var held = enabled && growthBlocked;
            if (held && !_held)
            {
                _ceiling = checked(_defaultBytes + _uploadBytes);
            }
            if (held != _held)
            {
                _revision++;
            }
            _held = held;
        }
    }

    /// <summary>Reserves both physical allocations atomically before either native allocation can begin.</summary>
    /// <param name="defaultBytes">Device-reported DEFAULT allocation footprint.</param>
    /// <param name="uploadBytes">Device-reported UPLOAD allocation footprint.</param>
    /// <param name="texture">Texture ownership token on success.</param>
    /// <param name="staging">Staging ownership token on success.</param>
    /// <param name="revision">Policy/capacity revision at the admission decision.</param>
    /// <returns>False while held or closed; this is deferred work, not a missing asset or upload failure.</returns>
    internal bool TryReserve(long defaultBytes, long uploadBytes,
        [NotNullWhen(true)] out Allocation? texture, [NotNullWhen(true)] out Allocation? staging,
        out long revision)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(defaultBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(uploadBytes);
        texture = null;
        staging = null;
        lock (_gate)
        {
            revision = _revision;
            var nextDefault = checked(_defaultBytes + defaultBytes);
            var nextUpload = checked(_uploadBytes + uploadBytes);
            var nextTotal = checked(nextDefault + nextUpload);
            if (_closed || (_held && nextTotal > _ceiling))
            {
                return false;
            }
            // Allocate the complete ownership pair before publishing either charge.
            var textureOwner = new Allocation(this, defaultBytes, isUpload: false);
            var stagingOwner = new Allocation(this, uploadBytes, isUpload: true);
            _defaultBytes = nextDefault;
            _uploadBytes = nextUpload;
            texture = textureOwner;
            staging = stagingOwner;
            return true;
        }
    }

    /// <summary>Prevents later births before uploader drain without erasing any outstanding charge.</summary>
    internal void Close()
    {
        lock (_gate)
        {
            _closed = true;
            _revision++;
        }
    }

    /// <summary>Marks an allocation handed to a deferred release owner.</summary>
    /// <param name="allocation">The exact charge whose native resource is retiring.</param>
    private void MarkRetiring(Allocation allocation)
    {
        lock (_gate)
        {
            if (allocation.Charged && !allocation.Retiring)
            {
                allocation.Retiring = true;
                _retiring++;
            }
        }
    }

    /// <summary>Returns a charge only after its resource has successfully disposed.</summary>
    /// <param name="allocation">The exact completed ownership token.</param>
    private void Release(Allocation allocation)
    {
        lock (_gate)
        {
            if (!allocation.Charged)
            {
                return;
            }
            if (allocation.IsUpload)
            {
                _uploadBytes -= allocation.Bytes;
            }
            else
            {
                _defaultBytes -= allocation.Bytes;
            }
            if (allocation.Retiring)
            {
                _retiring--;
            }
            allocation.Charged = false;
            if (allocation.Bytes != 0)
            {
                _revision++;
            }
        }
    }

    /// <summary>Owns one reservation and, once attached, its native resource until successful release.</summary>
    internal sealed class Allocation : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly TextureUploadMemoryAdmission _owner;
        private IDisposable? _resource;
        private bool _attached;
        private bool _disposed;
        private bool _disposing;

        /// <summary>Creates an ownership token before its charge is published.</summary>
        /// <param name="owner">Ledger that owns the physical charge.</param>
        /// <param name="bytes">Device-reported allocation footprint.</param>
        /// <param name="isUpload">Whether the allocation belongs to the UPLOAD heap.</param>
        internal Allocation(TextureUploadMemoryAdmission owner, long bytes, bool isUpload)
        {
            _owner = owner;
            Bytes = bytes;
            IsUpload = isUpload;
        }

        internal long Bytes { get; }
        internal bool IsUpload { get; }
        internal bool Charged { get; set; } = true;
        internal bool Retiring { get; set; }

        /// <summary>Attaches the just-created resource without another allocation or ownership handoff.</summary>
        /// <param name="resource">Resource now exclusively owned by this token.</param>
        internal void Attach(IDisposable resource)
        {
            ArgumentNullException.ThrowIfNull(resource);
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_attached)
                {
                    throw new InvalidOperationException("An allocation already owns its resource.");
                }
                _resource = resource;
                _attached = true;
            }
        }

        /// <summary>Retains the charge while a copy or draw retirement owner still holds the resource.</summary>
        internal void MarkRetiring() => _owner.MarkRetiring(this);

        /// <summary>Releases the resource first; failures retain ownership and charge for an explicit retry.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }
                if (_disposing)
                {
                    throw new InvalidOperationException("Allocation retirement cannot reenter its release.");
                }
                _disposing = true;
                try
                {
                    _resource?.Dispose();
                    _resource = null;
                    _owner.Release(this);
                    _disposed = true;
                }
                finally
                {
                    _disposing = false;
                }
            }
        }
    }
}
