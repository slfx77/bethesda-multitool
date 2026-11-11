using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>Keeps the displayed map and failed releases reachable on the presenter's owner thread.</summary>
/// <remarks>Replacing a map transfers ownership without running cleanup inside the next map's render.</remarks>
internal sealed class Level2DSourceOwner : IDisposable
{
    private readonly RetiredResourceDisposal _retired = new();

    /// <summary>Gets the map currently available for rendering.</summary>
    public ILevel2DSource? Current { get; private set; }

    /// <summary>Gets whether no displayed or retired map remains owned.</summary>
    public bool IsEmpty => Current is null && !_retired.HasPending;

    /// <summary>Adopts a map and retains its predecessor for a separate cleanup attempt.</summary>
    /// <param name="source">The replacement, or null to clear.</param>
    public void Replace(ILevel2DSource? source)
    {
        if (ReferenceEquals(Current, source)) return;
        _retired.Add(Current as IDisposable, "Previous 2D map");
        Current = source;
    }

    /// <summary>Retains a superseded load result that was never displayed.</summary>
    /// <param name="source">The rejected result, whose readers have stopped.</param>
    public void Discard(ILevel2DSource? source)
    {
        if (source is not null && ReferenceEquals(source, Current))
            throw new InvalidOperationException("The displayed map cannot also be discarded.");
        _retired.Add(source as IDisposable, "Superseded 2D map");
    }

    /// <summary>Attempts each retired map once; failed owners remain here for explicit retry.</summary>
    public void DisposeRetired() => _retired.Dispose();

    /// <summary>Detaches the displayed map and attempts all retained cleanup.</summary>
    public void Dispose()
    {
        Replace(null);
        DisposeRetired();
    }
}
