namespace BethesdaMultitool.Tests.Core.Media.Video;

/// <summary>A retained-input stand-in that counts its releases and completes each with a chosen task.</summary>
/// <param name="retirement">The task every release returns, or null for an immediate success.</param>
internal sealed class RetainedInputProbe(Task? retirement = null) : IAsyncDisposable
{
    /// <summary>The number of release calls observed.</summary>
    internal int Calls { get; private set; }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Calls++;
        return new ValueTask(retirement ?? Task.CompletedTask);
    }
}
