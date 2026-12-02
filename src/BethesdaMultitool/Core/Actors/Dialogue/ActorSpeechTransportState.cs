namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Retains explicit Stop/rest intent for one audio opening independently of its seek position.</summary>
/// <remarks>Mutations belong to the preview dispatcher; native callbacks may capture only <see cref="Revision" />.</remarks>
internal sealed class ActorSpeechTransportState
{
    private long _revision;
    private bool _resumeArmed;

    /// <summary>An assigned body idle stays at actor rest until native playback or a deliberate seek.</summary>
    internal bool SamplesResponseIdle { get; private set; }

    /// <summary>Whether this opening must show authored rest rather than the sample at audio zero.</summary>
    internal bool IsStopped { get; private set; }

    /// <summary>Whether all later transport notifications belong to a retired source.</summary>
    internal bool IsRetired { get; private set; }

    /// <summary>Identifies the intent that a queued native state observation is allowed to update.</summary>
    internal long Revision => Volatile.Read(ref _revision);

    /// <summary>Holds rest after explicit Stop; an old Playing state cannot immediately undo it.</summary>
    /// <param name="isPaused">Whether the actual native state after the stock Stop handler is Paused.</param>
    internal void Stop(bool isPaused)
    {
        if (IsRetired) return;
        Interlocked.Increment(ref _revision);
        IsStopped = true;
        SamplesResponseIdle = false;
        _resumeArmed = isPaused;
    }

    /// <summary>Resumes scheduled sampling after explicit seek intent, even when it seeks to zero.</summary>
    internal void Seek()
    {
        if (IsRetired) return;
        Interlocked.Increment(ref _revision);
        IsStopped = false;
        SamplesResponseIdle = true;
        _resumeArmed = false;
    }

    /// <summary>Accepts actual playback resumption only after this Stop has observed Paused.</summary>
    /// <param name="isPlaying">The captured current player's native playback state.</param>
    /// <param name="isPaused">Whether that native state is Paused; opening and buffering do not acknowledge Stop.</param>
    /// <param name="revision">The intent revision captured before reading that native state.</param>
    internal void ObservePlayback(bool isPlaying, bool isPaused, long revision)
    {
        if (IsRetired || revision != Revision) return;
        if (!IsStopped)
        {
            if (isPlaying) SamplesResponseIdle = true;
            return;
        }
        if (isPaused)
        {
            _resumeArmed = true;
        }
        else if (isPlaying && _resumeArmed)
        {
            Interlocked.Increment(ref _revision);
            IsStopped = false;
            SamplesResponseIdle = true;
            _resumeArmed = false;
        }
    }

    /// <summary>Permanently refuses late events and samples from the retired audio opening.</summary>
    internal void Retire()
    {
        Interlocked.Increment(ref _revision);
        IsRetired = true;
        SamplesResponseIdle = false;
        IsStopped = true;
        _resumeArmed = false;
    }
}
