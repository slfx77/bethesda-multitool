using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.Core.Lifetime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks the narrow legacy callback and conditional-ownership adapters without native failure injection.</summary>
public sealed class GpuSubmissionCompatibilityTests
{
    /// <summary>Only definite abandonment invokes rollback; uncertain execution retains the legacy conservative commit route.</summary>
    /// <param name="outcome">Shared classification delivered through the existing application callback adapter.</param>
    /// <param name="commits">Expected conservative submitted notifications.</param>
    /// <param name="aborts">Expected definite-abandonment notifications.</param>
    [Theory]
    [InlineData(SubmissionOutcome.Submitted, 1, 0)]
    [InlineData(SubmissionOutcome.SubmissionUncertain, 1, 0)]
    [InlineData(SubmissionOutcome.DefinitelyAbandoned, 0, 1)]
    public void SharedOutcomePreservesLegacyCallback(SubmissionOutcome outcome, int commits, int aborts)
    {
        var probe = new GpuSubmissionProbe12();
        ((ISubmissionParticipant)probe).OnSubmissionOutcome(outcome);
        Assert.Equal(commits, probe.SubmittedCount);
        Assert.Equal(aborts, probe.AbortedCount);
    }

    /// <summary>The registered optional holder does not release a borrowed resource unless uncertain execution transfers it.</summary>
    [Fact]
    public void ConditionalHolderKeepsSuccessfulLifetimeWithCaller()
    {
        var probe = new GpuSubmissionProbe12();
        var holder = new GpuConditionalSubmissionLifetime12(probe);
        holder.KeepCallerOwnership();
        holder.Dispose();
        Assert.Equal(0, probe.ReleaseAttempts);
    }

    /// <summary>A transferred uncertain lifetime remains retained after a failed release and releases once on retry.</summary>
    [Fact]
    public void ConditionalHolderRetainsFailedUncertainRelease()
    {
        var probe = new GpuSubmissionProbe12 { RemainingReleaseFailures = 1 };
        var holder = new GpuConditionalSubmissionLifetime12(probe);
        holder.TakeOwnership();
        Assert.Throws<InvalidOperationException>(holder.Dispose);
        holder.Dispose();
        holder.Dispose();
        Assert.Equal(2, probe.ReleaseAttempts);
    }
}
