using BethesdaMultitool.Core.Resources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Resources;

/// <summary>Exercises physical streamed allocation ownership without a native device or timing dependency.</summary>
public sealed class TextureUploadMemoryAdmissionTests
{
    /// <summary>A fresh Watch signal denies a job queued before the signal without inventing an allocation.</summary>
    [Fact]
    public void WatchAtZeroDefersAlreadyQueuedBirth()
    {
        var admission = new TextureUploadMemoryAdmission();
        Func<bool> queued = () => admission.TryReserve(64, 32, out _, out _, out _);
        admission.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
        Assert.False(queued());
        Assert.True(admission.GrowthStopped);
        Assert.Equal(0, admission.DefaultBytes);
        Assert.Equal(0, admission.UploadBytes);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>Both heaps consume the held ceiling, and repeated pressure samples cannot raise it.</summary>
    [Fact]
    public void WatchRetainsCombinedCeilingUntilActualCapacityIsReleased()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(100, 50, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        admission.SetLiveMemoryAdmission(true, true);
        Assert.False(admission.TryReserve(1, 0, out _, out _, out _));
        stagingOwner.Dispose();
        admission.SetLiveMemoryAdmission(true, true);
        Assert.True(admission.TryReserve(20, 30, out var replacement, out var upload, out _));
        using var replacementOwner = replacement;
        using var uploadOwner = upload;
        Assert.Equal(120, admission.DefaultBytes);
        Assert.Equal(30, admission.UploadBytes);
        Assert.False(admission.TryReserve(0, 1, out _, out _, out _));
    }

    /// <summary>Admitted work remains charged when a pressure transition precedes its native birth.</summary>
    [Fact]
    public void ExistingReservationSurvivesWatchAndAttach()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 16, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe();
        admission.SetLiveMemoryAdmission(true, true);
        textureOwner.Attach(resource);
        Assert.Equal(64, admission.DefaultBytes);
        Assert.Equal(16, admission.UploadBytes);
        Assert.False(admission.TryReserve(1, 1, out _, out _, out _));
        textureOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0, admission.DefaultBytes);
        Assert.Equal(16, admission.UploadBytes);
    }

    /// <summary>Exact capture bypasses pressure but never bypasses physical ownership accounting.</summary>
    [Fact]
    public void ExactBypassRemainsChargedWhenLiveAdmissionResumes()
    {
        var admission = new TextureUploadMemoryAdmission();
        admission.SetLiveMemoryAdmission(true, true);
        Assert.False(admission.TryReserve(64, 16, out _, out _, out _));
        admission.SetLiveMemoryAdmission(false, true);
        Assert.True(admission.TryReserve(64, 16, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        admission.SetLiveMemoryAdmission(true, true);
        Assert.False(admission.TryReserve(1, 0, out _, out _, out _));
        Assert.Equal(64, admission.DefaultBytes);
        Assert.Equal(16, admission.UploadBytes);
    }

    /// <summary>Ownership transfer is not release; a failing resource remains charged until an explicit successful retry.</summary>
    [Fact]
    public void FailedResourceDisposalRetainsChargeAndRetriesExactlyOnce()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 0, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe { FailNextRelease = true };
        resource.BeforeRelease = () => Assert.Equal(64, admission.DefaultBytes);
        textureOwner.Attach(resource);
        textureOwner.MarkRetiring();
        textureOwner.MarkRetiring();
        Assert.True(admission.RetirementPending);
        Assert.Throws<InvalidOperationException>(textureOwner.Dispose);
        Assert.Equal(64, admission.DefaultBytes);
        Assert.True(admission.RetirementPending);
        textureOwner.Dispose();
        Assert.Equal(0, admission.DefaultBytes);
        Assert.False(admission.RetirementPending);
        textureOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        resource.BeforeRelease = null;
    }

    /// <summary>A resource cannot recursively retire its own charge; a later explicit retry can complete.</summary>
    [Fact]
    public void ReentrantDisposalRetainsOwnershipUntilExplicitRetry()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 0, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe { BeforeRelease = textureOwner.Dispose };
        textureOwner.Attach(resource);
        textureOwner.MarkRetiring();
        Assert.Throws<InvalidOperationException>(textureOwner.Dispose);
        Assert.Equal(0, resource.ReleaseCount);
        Assert.Equal(64, admission.DefaultBytes);
        Assert.True(admission.RetirementPending);
        resource.BeforeRelease = null;
        textureOwner.Dispose();
        Assert.Equal(1, resource.ReleaseCount);
        Assert.Equal(0, admission.DefaultBytes);
        Assert.False(admission.RetirementPending);
    }

    /// <summary>A failed second allocation refunds its unused reservation without releasing the first resource.</summary>
    [Fact]
    public void UnusedStagingReservationReleasesIndependently()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 32, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        using var resource = new ReleaseProbe();
        textureOwner.Attach(resource);
        stagingOwner.Dispose();
        Assert.Equal(64, admission.DefaultBytes);
        Assert.Equal(0, admission.UploadBytes);
        Assert.Equal(0, resource.ReleaseCount);
    }

    /// <summary>Deferred work becomes eligible only after a relevant pressure or actual-release change.</summary>
    [Fact]
    public void DenialRevisionDoesNotChangeForRepeatedWatchOrTransfer()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 32, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        admission.SetLiveMemoryAdmission(true, true);
        Assert.False(admission.TryReserve(1, 0, out _, out _, out var denied));
        admission.SetLiveMemoryAdmission(true, true);
        stagingOwner.MarkRetiring();
        Assert.Equal(denied, admission.Revision);
        stagingOwner.Dispose();
        Assert.NotEqual(denied, admission.Revision);
        var afterRelease = admission.Revision;
        admission.SetLiveMemoryAdmission(false, false);
        Assert.NotEqual(afterRelease, admission.Revision);
    }

    /// <summary>Cache shutdown prevents all later births while outstanding owners can still retire.</summary>
    [Fact]
    public void ClosedAdmissionCannotReopenForExactCapture()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.True(admission.TryReserve(64, 16, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        admission.Close();
        admission.SetLiveMemoryAdmission(false, false);
        Assert.False(admission.TryReserve(1, 1, out _, out _, out _));
        Assert.Equal(64, admission.DefaultBytes);
        stagingOwner.Dispose();
        textureOwner.Dispose();
        Assert.Equal(0, admission.DefaultBytes);
        Assert.Equal(0, admission.UploadBytes);
    }

    /// <summary>Even an unheld overflow cannot partially publish either heap charge.</summary>
    [Fact]
    public void CombinedOverflowLeavesBothChargesUnchanged()
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.Throws<OverflowException>(() => admission.TryReserve(long.MaxValue, 1, out _, out _, out _));
        Assert.Equal(0, admission.DefaultBytes);
        Assert.Equal(0, admission.UploadBytes);
        Assert.True(admission.TryReserve(4, 8, out var texture, out var staging, out _));
        using var textureOwner = texture;
        using var stagingOwner = staging;
        Assert.Throws<OverflowException>(() => admission.TryReserve(long.MaxValue - 4, 0, out _, out _, out _));
        Assert.Equal(4, admission.DefaultBytes);
        Assert.Equal(8, admission.UploadBytes);
        admission.SetLiveMemoryAdmission(true, true);
        Assert.True(admission.GrowthStopped);
    }

    /// <summary>Negative footprints are invalid input rather than an admission credit.</summary>
    /// <param name="textureBytes">Proposed DEFAULT footprint.</param>
    /// <param name="stagingBytes">Proposed UPLOAD footprint.</param>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void NegativeFootprintCannotCreditTheLedger(long textureBytes, long stagingBytes)
    {
        var admission = new TextureUploadMemoryAdmission();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            admission.TryReserve(textureBytes, stagingBytes, out _, out _, out _));
        Assert.Equal(0, admission.DefaultBytes);
        Assert.Equal(0, admission.UploadBytes);
    }

    /// <summary>A deterministic disposable that exposes the moment before native release.</summary>
    private sealed class ReleaseProbe : IDisposable
    {
        internal Action? BeforeRelease { get; set; }
        internal bool FailNextRelease { get; set; }
        internal int ReleaseCount { get; private set; }

        /// <summary>Fails once when requested, otherwise records one idempotent release.</summary>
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
