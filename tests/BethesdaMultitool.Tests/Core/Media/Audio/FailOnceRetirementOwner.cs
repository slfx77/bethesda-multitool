namespace BethesdaMultitool.Tests.Core.Media.Audio;

/// <summary>Retains the real prepared file after one deliberate cleanup failure, then permits explicit retry.</summary>
internal sealed class FailOnceRetirementOwner : IAsyncDisposable
{
    private readonly IAsyncDisposable _owner;
    private bool _failed;

    /// <summary>Takes the input prerequisite whose premature deletion the control rejects.</summary>
    internal FailOnceRetirementOwner(IAsyncDisposable owner)
    {
        _owner = owner;
    }

    /// <summary>Fails once before touching input, then forwards prerequisite retirement on retry.</summary>
    public ValueTask DisposeAsync()
    {
        if (!_failed)
        {
            _failed = true;
            throw new IOException("Deliberate first retirement failure.");
        }
        return _owner.DisposeAsync();
    }
}
