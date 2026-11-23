namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>One held pose made of contiguous, fully materialized source mesh parts.</summary>
internal readonly record struct BethesdaViewerMeshFrame(float StartTime, int FirstPart, int PartCount)
{
    internal bool Contains(int part) => part >= FirstPart && part - FirstPart < PartCount;
}

/// <summary>Ordered discrete poses. Repeated entries can show the same mesh parts without duplicating geometry.</summary>
internal sealed class BethesdaViewerMeshFrameSequence
{
    private readonly BethesdaViewerMeshFrame[] _frames;

    internal BethesdaViewerMeshFrameSequence(BethesdaViewerMeshFrame[] frames, int? loopStartFrame = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        _frames = (BethesdaViewerMeshFrame[])frames.Clone();
        if (_frames.Length == 0 || _frames[0].StartTime != 0f)
            throw new ArgumentException("The first mesh frame must start at zero.", nameof(frames));
        if (loopStartFrame is { } loop && (uint)loop >= (uint)_frames.Length)
            throw new ArgumentOutOfRangeException(nameof(loopStartFrame));
        for (var index = 0; index < _frames.Length; index++)
        {
            var frame = _frames[index];
            if (!float.IsFinite(frame.StartTime) || index > 0 && frame.StartTime <= _frames[index - 1].StartTime ||
                frame.FirstPart < 0 || frame.PartCount <= 0)
                throw new ArgumentException("The frame sequence requires ordered finite times and nonempty part ranges.", nameof(frames));
        }
        LoopStartTime = loopStartFrame is { } start ? _frames[start].StartTime : null;
    }

    internal float? LoopStartTime { get; }

    internal bool Fits(float end, int partCount) => _frames[^1].StartTime < end &&
        _frames.All(frame => frame.PartCount <= partCount && frame.FirstPart <= partCount - frame.PartCount);

    /// <summary>The last pose holds at the one-shot endpoint and when seeking to the end.</summary>
    internal BethesdaViewerMeshFrame FrameAt(float time)
    {
        var low = 0;
        var high = _frames.Length;
        while (low + 1 < high)
        {
            var middle = low + (high - low) / 2;
            if (_frames[middle].StartTime <= time) low = middle;
            else high = middle;
        }
        return _frames[low];
    }
}
