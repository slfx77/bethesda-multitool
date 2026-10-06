namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>An empty source that requests cancellation during its final synchronous read.</summary>
internal sealed class Bs6SceneCancelingStream : MemoryStream
{
    private readonly CancellationTokenSource _cancellation;

    /// <summary>Creates an empty stream that cancels the supplied operation on its EOF read.</summary>
    /// <param name="cancellation">The operation's cancellation owner, retained by the caller.</param>
    internal Bs6SceneCancelingStream(CancellationTokenSource cancellation)
    {
        _cancellation = cancellation;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        _cancellation.Cancel();
        return base.Read(buffer, offset, count);
    }
}
