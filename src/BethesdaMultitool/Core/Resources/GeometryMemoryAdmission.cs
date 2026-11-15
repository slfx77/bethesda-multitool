using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Resources;

/// <summary>Holds geometry backing and owned staging at the physical charge observed when live growth stops.</summary>
/// <remarks>Render-thread ownership is unchanged. Shared supplies backing charges; staging charges survive native release failures.</remarks>
internal sealed class GeometryMemoryAdmission
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private long _ceiling;
    private int _retiring;
    private bool _closed;

    /// <summary>Gets whether the current live pass forbids growth beyond its captured charge.</summary>
    internal bool Held { get; private set; }

    /// <summary>Gets reserved and allocated staging bytes until their native owners successfully release.</summary>
    internal long StagingBytes { get; private set; }

    /// <summary>Gets whether staging ownership is waiting for an actual retirement callback.</summary>
    internal bool RetirementPending => _retiring != 0;

    /// <summary>Gets the revision changed by policy transitions or successful staging-charge returns.</summary>
    internal ulong Revision { get; private set; }

    /// <summary>Publishes live policy without raising an already-active hold's ceiling.</summary>
    /// <param name="enabled">False for exact passes, which bypass the hold but retain accounting.</param>
    /// <param name="growthBlocked">Whether current pressure requests a live growth hold.</param>
    /// <param name="backingBytes">Shared's current reserved, resident and retiring physical backing charge.</param>
    internal void SetLiveMemoryAdmission(bool enabled, bool growthBlocked, long backingBytes)
    {
        VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(backingBytes);
        var held = enabled && growthBlocked;
        if (held && !Held)
        {
            _ceiling = checked(backingBytes + StagingBytes);
        }
        if (held != Held)
        {
            AdvanceRevision();
        }
        Held = held;
    }

    /// <summary>Checks a complete prospective physical birth without changing ownership or counters.</summary>
    /// <param name="backingBytes">Current measured backing charge, including retained failed releases.</param>
    /// <param name="additionalBytes">Measured new backing and staging bytes required by this upload.</param>
    /// <returns>Whether the birth fits the hold or an exact pass bypasses that hold.</returns>
    internal bool CanAdmit(long backingBytes, long additionalBytes)
    {
        VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(backingBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(additionalBytes);
        var nextTotal = checked(checked(backingBytes + StagingBytes) + additionalBytes);
        return !_closed && (additionalBytes == 0 || !Held || nextTotal <= _ceiling);
    }

    /// <summary>Reserves measured staging before native creation, retaining an exact release owner.</summary>
    /// <param name="backingBytes">Current Shared backing charge.</param>
    /// <param name="bytes">Positive device-reported allocation size.</param>
    /// <param name="allocation">Exclusive staging owner on success.</param>
    /// <returns>False for a temporary live hold or stopped owner, without publishing a partial charge.</returns>
    internal bool TryReserveStaging(long backingBytes, long bytes,
        [NotNullWhen(true)] out Allocation? allocation)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        allocation = null;
        if (!CanAdmit(backingBytes, bytes))
        {
            return false;
        }
        var nextBytes = checked(StagingBytes + bytes);
        var owner = new Allocation(this, bytes);
        StagingBytes = nextBytes;
        allocation = owner;
        return true;
    }

    /// <summary>Stops new births while preserving every outstanding staging owner and charge.</summary>
    internal void Close()
    {
        VerifyAccess();
        if (!_closed)
        {
            _closed = true;
            AdvanceRevision();
        }
    }

    /// <summary>Invalidates denied work after a meaningful policy or capacity change.</summary>
    private void AdvanceRevision()
    {
        if (Revision != ulong.MaxValue)
        {
            Revision++;
        }
    }

    /// <summary>Rejects mutation from outside the existing render-thread ownership domain.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Geometry memory admission belongs to its creating render thread.");
        }
    }

    /// <summary>Owns one staging reservation and its attached native child through successful disposal.</summary>
    internal sealed class Allocation : IDisposable
    {
        private readonly GeometryMemoryAdmission _owner;
        private readonly long _bytes;
        private IDisposable? _resource;
        private bool _attached;
        private bool _retiring;
        private bool _disposed;
        private bool _disposing;

        /// <summary>Constructs an owner before its reservation is published.</summary>
        /// <param name="owner">Admission domain retaining the charge.</param>
        /// <param name="bytes">Measured native allocation extent.</param>
        internal Allocation(GeometryMemoryAdmission owner, long bytes)
        {
            _owner = owner;
            _bytes = bytes;
        }

        /// <summary>Attaches a newly created child without further managed allocation.</summary>
        /// <param name="resource">Native child exclusively released through this owner.</param>
        internal void Attach(IDisposable resource)
        {
            _owner.VerifyAccess();
            ArgumentNullException.ThrowIfNull(resource);
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_attached)
            {
                throw new InvalidOperationException("The geometry staging allocation already owns a resource.");
            }
            _resource = resource;
            _attached = true;
        }

        /// <summary>Marks deferred cleanup without returning bytes before the native release.</summary>
        internal void MarkRetiring()
        {
            _owner.VerifyAccess();
            if (!_disposed && !_retiring)
            {
                var next = checked(_owner._retiring + 1);
                _retiring = true;
                _owner._retiring = next;
            }
        }

        /// <summary>Releases the child first; failure or reentrancy retains the owner and complete charge for retry.</summary>
        public void Dispose()
        {
            _owner.VerifyAccess();
            if (_disposed)
            {
                return;
            }
            if (_disposing)
            {
                throw new InvalidOperationException("Geometry staging retirement cannot reenter its release.");
            }
            _disposing = true;
            try
            {
                _resource?.Dispose();
                _resource = null;
                _owner.StagingBytes -= _bytes;
                if (_retiring)
                {
                    _owner._retiring--;
                }
                _owner.AdvanceRevision();
                _disposed = true;
            }
            finally
            {
                _disposing = false;
            }
        }
    }
}
