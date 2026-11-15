using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Resources;

/// <summary>Checks physical geometry admission and staging ownership without a device or timing dependency.</summary>
public sealed class GeometryMemoryAdmissionTests
{
    /// <summary>Watch at zero permits reuse with no physical birth but refuses new backing or staging.</summary>
    [Fact]
    public void WatchAtZeroAllowsZeroGrowthAndDefersPhysicalBirths()
    {
        var admission = new GeometryMemoryAdmission();
        admission.SetLiveMemoryAdmission(enabled: true, growthBlocked: true, backingBytes: 0);

        Assert.True(admission.Held);
        Assert.True(admission.CanAdmit(0, 0));
        Assert.False(admission.CanAdmit(0, 1));
        Assert.False(admission.TryReserveStaging(0, 1, out var denied));
        Assert.Null(denied);
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>The ceiling combines external backing and owned staging without growing on repeated Watch samples.</summary>
    [Fact]
    public void RepeatedWatchKeepsOriginalCombinedCeiling()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(128, 32, out var initial));
        using var initialOwner = initial;
        admission.SetLiveMemoryAdmission(true, true, 128);
        var heldRevision = admission.Revision;

        admission.SetLiveMemoryAdmission(true, true, 1024);

        Assert.Equal(heldRevision, admission.Revision);
        Assert.True(admission.CanAdmit(1024, 0));
        Assert.False(admission.CanAdmit(1024, 1));
        Assert.True(admission.CanAdmit(128, 0));
        Assert.False(admission.CanAdmit(128, 1));
        // Only a lower actual external charge creates room; the original total ceiling is 160.
        Assert.True(admission.CanAdmit(80, 48));
        Assert.False(admission.CanAdmit(80, 49));
        Assert.True(admission.TryReserveStaging(80, 48, out var replacement));
        using var replacementOwner = replacement;
        Assert.Equal(80L, admission.StagingBytes);
        Assert.False(admission.CanAdmit(80, 1));
    }

    /// <summary>A reservation predating Watch remains charged when attached and marked for deferred retirement.</summary>
    [Fact]
    public void ExistingReservationAndRetirementMarkDoNotCreateCapacity()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(64, 16, out var staging));
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe();
        admission.SetLiveMemoryAdmission(true, true, 64);
        var heldRevision = admission.Revision;

        stagingOwner.Attach(resource);
        stagingOwner.MarkRetiring();
        stagingOwner.MarkRetiring();

        Assert.Equal(16L, admission.StagingBytes);
        Assert.True(admission.RetirementPending);
        Assert.Equal(heldRevision, admission.Revision);
        Assert.Equal(0, resource.ReleaseCount);
        Assert.False(admission.CanAdmit(64, 1));
        stagingOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
        Assert.True(admission.CanAdmit(64, 16));
        Assert.False(admission.CanAdmit(64, 17));
    }

    /// <summary>Exact passes bypass Watch while retaining staging charges for the next live hold.</summary>
    [Fact]
    public void ExactBypassRetainsChargesWhenLiveAdmissionResumes()
    {
        var admission = new GeometryMemoryAdmission();
        admission.SetLiveMemoryAdmission(true, true, 0);
        Assert.False(admission.TryReserveStaging(0, 64, out _));
        admission.SetLiveMemoryAdmission(false, true, 512);
        Assert.False(admission.Held);
        Assert.True(admission.TryReserveStaging(512, 64, out var staging));
        using var stagingOwner = staging;
        Assert.Equal(64L, admission.StagingBytes);

        admission.SetLiveMemoryAdmission(true, true, 512);

        Assert.True(admission.CanAdmit(512, 0));
        Assert.False(admission.CanAdmit(512, 1));
        stagingOwner.Dispose();
        Assert.Equal(0L, admission.StagingBytes);
        Assert.True(admission.CanAdmit(512, 64));
        Assert.False(admission.CanAdmit(512, 65));
    }

    /// <summary>A native release failure preserves the exact charge and retirement witness until a successful retry.</summary>
    [Fact]
    public void FailedDisposalKeepsChargeAndRevisionUntilActualRelease()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(100, 32, out var staging));
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe { FailNextRelease = true };
        stagingOwner.Attach(resource);
        stagingOwner.MarkRetiring();
        admission.SetLiveMemoryAdmission(true, true, 100);
        var heldRevision = admission.Revision;
        resource.BeforeRelease = () =>
        {
            Assert.Equal(32L, admission.StagingBytes);
            Assert.True(admission.RetirementPending);
            Assert.False(admission.CanAdmit(100, 1));
        };

        Assert.Throws<InvalidOperationException>(stagingOwner.Dispose);

        Assert.Equal(0, resource.ReleaseCount);
        Assert.Equal(32L, admission.StagingBytes);
        Assert.True(admission.RetirementPending);
        Assert.Equal(heldRevision, admission.Revision);
        stagingOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
        Assert.NotEqual(heldRevision, admission.Revision);
        var releasedRevision = admission.Revision;
        stagingOwner.Dispose();
        Assert.Equal(releasedRevision, admission.Revision);
        Assert.Equal(1, resource.ReleaseCount);
    }

    /// <summary>A child cannot recursively release its own staging charge; explicit retry retains the same owner.</summary>
    [Fact]
    public void ReentrantDisposalRetainsChargeUntilExplicitRetry()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(0, 32, out var staging));
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe { BeforeRelease = stagingOwner.Dispose };
        stagingOwner.Attach(resource);
        stagingOwner.MarkRetiring();
        var revision = admission.Revision;

        Assert.Throws<InvalidOperationException>(stagingOwner.Dispose);

        Assert.Equal(0, resource.ReleaseCount);
        Assert.Equal(32L, admission.StagingBytes);
        Assert.True(admission.RetirementPending);
        Assert.Equal(revision, admission.Revision);
        resource.BeforeRelease = null;
        stagingOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>Unused reservations release independently, and one retiring owner cannot clear another's witness.</summary>
    [Fact]
    public void IndependentReservationsKeepRetirementPendingUntilBothRelease()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(64, 16, out var first));
        using var firstOwner = first;
        Assert.True(admission.TryReserveStaging(64, 32, out var second));
        using var secondOwner = second;
        using var resource = new ReleaseProbe();
        secondOwner.Attach(resource);
        firstOwner.MarkRetiring();
        secondOwner.MarkRetiring();
        admission.SetLiveMemoryAdmission(true, true, 64);

        firstOwner.Dispose();

        Assert.Equal(32L, admission.StagingBytes);
        Assert.True(admission.RetirementPending);
        Assert.Equal(0, resource.ReleaseCount);
        Assert.True(admission.CanAdmit(64, 16));
        Assert.False(admission.CanAdmit(64, 17));
        secondOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>Closing prevents later physical births even if an exact pass disables the live hold.</summary>
    [Fact]
    public void ClosedAdmissionCannotReopenWhileOutstandingOwnersCanRetire()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.True(admission.TryReserveStaging(16, 32, out var staging));
        using var stagingOwner = staging;
        admission.Close();
        var closedRevision = admission.Revision;
        admission.Close();
        Assert.Equal(closedRevision, admission.Revision);
        admission.SetLiveMemoryAdmission(false, false, 16);

        Assert.False(admission.CanAdmit(16, 1));
        Assert.False(admission.TryReserveStaging(16, 1, out var denied));
        Assert.Null(denied);
        Assert.Equal(32L, admission.StagingBytes);
        stagingOwner.MarkRetiring();
        stagingOwner.Dispose();
        Assert.Equal(0L, admission.StagingBytes);
        Assert.False(admission.RetirementPending);
        Assert.False(admission.CanAdmit(0, 1));
    }

    /// <summary>Combined arithmetic failures publish neither staging bytes nor a partly established hold.</summary>
    [Fact]
    public void OverflowLeavesChargesAndPolicyUnchanged()
    {
        var admission = new GeometryMemoryAdmission();
        Assert.Throws<OverflowException>(() => admission.TryReserveStaging(long.MaxValue, 1, out _));
        Assert.Equal(0L, admission.StagingBytes);
        Assert.True(admission.TryReserveStaging(0, 8, out var staging));
        using var stagingOwner = staging;
        var revision = admission.Revision;

        Assert.Throws<OverflowException>(() => admission.CanAdmit(long.MaxValue, 0));
        Assert.Throws<OverflowException>(() => admission.TryReserveStaging(long.MaxValue - 8, 1, out _));
        Assert.Throws<OverflowException>(() => admission.SetLiveMemoryAdmission(true, true, long.MaxValue));

        Assert.Equal(8L, admission.StagingBytes);
        Assert.Equal(revision, admission.Revision);
        Assert.False(admission.Held);
        Assert.False(admission.RetirementPending);
        admission.SetLiveMemoryAdmission(true, true, 0);
        Assert.True(admission.CanAdmit(0, 0));
        Assert.False(admission.CanAdmit(0, 1));
    }

    /// <summary>Invalid physical footprints cannot create a staging owner or credit the ledger.</summary>
    /// <param name="backingBytes">External backing footprint supplied by the caller.</param>
    /// <param name="stagingBytes">Proposed positive staging allocation size.</param>
    [Theory]
    [InlineData(-1L, 1L)]
    [InlineData(0L, -1L)]
    [InlineData(0L, 0L)]
    public void InvalidReservationFootprintsLeaveStateUnchanged(long backingBytes, long stagingBytes)
    {
        var admission = new GeometryMemoryAdmission();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            admission.TryReserveStaging(backingBytes, stagingBytes, out _));

        Assert.Equal(0L, admission.StagingBytes);
        Assert.Equal(0UL, admission.Revision);
        Assert.False(admission.Held);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>A denial belongs to one exact payload and one complete capacity stamp.</summary>
    [Fact]
    public void DenialReuseRequiresExactPayloadAndEveryStampComponent()
    {
        var denial = new GeometryMemoryDenial();
        var payload = Tuple.Create(7);
        var equalPayload = Tuple.Create(7);
        var stamp = new GeometryMemoryAdmissionStamp(1, 2, 3, 64);
        Assert.Equal(payload, equalPayload);
        Assert.NotSame(payload, equalPayload);
        Assert.False(denial.IsCurrent(payload, stamp));
        Assert.False(denial.IsCurrent(stamp));

        denial.Record(payload, stamp);

        Assert.True(denial.IsCurrent(payload, stamp));
        Assert.True(denial.IsCurrent(payload, stamp));
        Assert.True(denial.IsCurrent(stamp));
        Assert.False(denial.IsCurrent(equalPayload, stamp));
        Assert.False(denial.IsCurrent(payload, stamp with { Policy = 2 }));
        Assert.False(denial.IsCurrent(payload, stamp with { Ranges = 3 }));
        Assert.False(denial.IsCurrent(payload, stamp with { Ring = 4 }));
        Assert.False(denial.IsCurrent(payload, stamp with { Backing = 65 }));
        Assert.False(denial.IsCurrent(stamp with { Policy = 2 }));
        Assert.False(denial.IsCurrent(stamp with { Ranges = 3 }));
        Assert.False(denial.IsCurrent(stamp with { Ring = 4 }));
        Assert.False(denial.IsCurrent(stamp with { Backing = 65 }));
        Assert.True(denial.IsCurrent(payload, stamp));

        denial.Record(equalPayload, stamp);
        Assert.False(denial.IsCurrent(payload, stamp));
        Assert.True(denial.IsCurrent(equalPayload, stamp));
        denial.Clear();
        Assert.False(denial.IsCurrent(payload, stamp));
        Assert.False(denial.IsCurrent(equalPayload, stamp));
        Assert.False(denial.IsCurrent(stamp));
    }

    /// <summary>Capacity queries preserve FIFO ownership, alignment, wrap padding, and allocation sequence.</summary>
    [Fact]
    public void RingCapacityQueriesDoNotReserveOrAdvanceAllocationState()
    {
        var ring = new StagingRingAllocator(64) { StrictValidation = true };
        Assert.True(ring.TryAllocate(17, out var firstOffset, out var firstCharge, out var firstSequence));
        Assert.Equal(0L, firstOffset);
        Assert.Equal(17L, firstCharge);
        Assert.Equal(1UL, firstSequence);

        Assert.True(ring.CanAllocate(16));
        Assert.True(ring.CanAllocate(16));
        Assert.False(ring.CanAllocate(48));
        Assert.Equal(17L, ring.LiveBytes);
        Assert.Equal(1, ring.OutstandingCount);

        Assert.True(ring.TryAllocate(16, out var secondOffset, out var secondCharge, out var secondSequence));
        Assert.Equal(32L, secondOffset);
        Assert.Equal(31L, secondCharge);
        Assert.Equal(2UL, secondSequence);
        Assert.Equal(48L, ring.LiveBytes);
        Assert.Equal(2, ring.OutstandingCount);
        Assert.Equal(17L, ring.Release(firstSequence));
        Assert.False(ring.CanAllocate(32));
        Assert.Equal(31L, ring.LiveBytes);
        Assert.Equal(1, ring.OutstandingCount);

        Assert.Equal(31L, ring.Release(secondSequence));
        Assert.True(ring.CanAllocate(32));
        Assert.True(ring.CanAllocate(32));
        Assert.Equal(0L, ring.LiveBytes);
        Assert.Equal(0, ring.OutstandingCount);
        Assert.True(ring.TryAllocate(32, out var wrappedOffset, out var wrappedCharge, out var wrappedSequence));
        Assert.Equal(0L, wrappedOffset);
        Assert.Equal(48L, wrappedCharge);
        Assert.Equal(3UL, wrappedSequence);
        Assert.Equal(48L, ring.LiveBytes);
        Assert.Equal(1, ring.OutstandingCount);
        Assert.Equal(48L, ring.Release(wrappedSequence));
        Assert.Equal(0L, ring.LiveBytes);
        Assert.Equal(0, ring.OutstandingCount);
    }

    /// <summary>Exposes the attempted child release before recording a single idempotent successful disposal.</summary>
    private sealed class ReleaseProbe : IDisposable
    {
        internal Action? BeforeRelease { get; set; }
        internal bool FailNextRelease { get; set; }
        internal int ReleaseCount { get; private set; }

        /// <summary>Fails once when requested and leaves failed or reentrant releases uncounted.</summary>
        public void Dispose()
        {
            if (ReleaseCount != 0)
            {
                return;
            }
            BeforeRelease?.Invoke();
            if (FailNextRelease)
            {
                FailNextRelease = false;
                throw new InvalidOperationException("Synthetic release failure.");
            }
            ReleaseCount++;
        }
    }
}
