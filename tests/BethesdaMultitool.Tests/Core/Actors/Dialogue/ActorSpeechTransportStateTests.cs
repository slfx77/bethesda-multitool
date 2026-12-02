using BethesdaMultitool.Core.Actors.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

public sealed class ActorSpeechTransportStateTests
{
    [Fact]
    public void AssignedIdleUsesPlayPauseSeekAndStopFromThisOpening()
    {
        var transport = new ActorSpeechTransportState();
        transport.ObservePlayback(false, true, transport.Revision);
        Assert.False(transport.SamplesResponseIdle);
        transport.ObservePlayback(true, false, transport.Revision);
        transport.ObservePlayback(false, true, transport.Revision);
        Assert.True(transport.SamplesResponseIdle);
        var playing = transport.Revision;
        transport.Stop(isPaused: true);
        transport.ObservePlayback(true, false, playing);
        Assert.False(transport.SamplesResponseIdle);
        transport.Seek();
        Assert.True(transport.SamplesResponseIdle);
        transport.Retire();
        Assert.False(transport.SamplesResponseIdle);
    }

    [Fact]
    public void StopRejectsOldPlayingUntilThisStopHasObservedPause()
    {
        var transport = new ActorSpeechTransportState();
        var beforeStop = transport.Revision;
        transport.Stop(isPaused: false); // Native Pause has not published its state yet.
        transport.ObservePlayback(false, true, beforeStop); // Queued before Stop: cannot arm resumption.
        transport.ObservePlayback(true, false, transport.Revision);
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.True(transport.IsStopped);

        transport.ObservePlayback(false, true, transport.Revision);
        Assert.True(transport.IsStopped); // Pause itself never resumes the speech queue.
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.False(transport.IsStopped);
    }

    [Fact]
    public void OpeningOrBufferingDoesNotAcknowledgeStopPause()
    {
        var transport = new ActorSpeechTransportState();
        transport.Stop(isPaused: false);
        transport.ObservePlayback(false, false, transport.Revision); // Opening, Buffering or None.
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.True(transport.IsStopped);

        transport.ObservePlayback(false, true, transport.Revision);
        transport.ObservePlayback(false, false, transport.Revision);
        Assert.True(transport.IsStopped);
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.False(transport.IsStopped);
    }

    [Fact]
    public void OldResumeObservationCannotUndoASecondStop()
    {
        var transport = new ActorSpeechTransportState();
        transport.Stop(isPaused: true);
        var previousStop = transport.Revision;
        transport.Stop(isPaused: true);
        transport.ObservePlayback(true, false, previousStop);
        Assert.True(transport.IsStopped);
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.False(transport.IsStopped);
    }

    [Fact]
    public void ExplicitSeekResumesWithoutAPlaybackStateTransition()
    {
        var transport = new ActorSpeechTransportState();
        transport.Stop(isPaused: true);
        transport.ObservePlayback(false, true, transport.Revision);
        Assert.True(transport.IsStopped);
        transport.Seek(); // Includes an explicit seek to the unchanged zero position.
        Assert.False(transport.IsStopped);
    }

    [Fact]
    public void RetiredOpeningRefusesStopSeekAndQueuedPlaybackWhileReplacementIsIndependent()
    {
        var old = new ActorSpeechTransportState();
        old.Stop(isPaused: true);
        var revision = old.Revision;
        old.Retire();
        var replacement = new ActorSpeechTransportState();
        old.Seek();
        old.Stop(isPaused: true);
        old.ObservePlayback(true, false, revision);
        old.ObservePlayback(true, false, old.Revision);
        Assert.True(old.IsRetired);
        Assert.True(old.IsStopped);
        Assert.False(replacement.IsRetired);
        Assert.False(replacement.IsStopped);
    }
}
