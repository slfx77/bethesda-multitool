namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Bounded reads of borrowed Redguard scene streams; the caller retains stream ownership.</summary>
internal static class RedguardSceneBytes
{
    /// <summary>Copies at most the declared ceiling, detecting an extra byte before returning any source.</summary>
    internal static byte[] Read(Stream stream, int ceiling, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ceiling);
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.CanSeek && stream.Length - stream.Position > ceiling)
        {
            throw new InvalidDataException("The Redguard scene input exceeds its byte allowance.");
        }

        using var copy = new MemoryStream();
        var buffer = new byte[Math.Min(65536, ceiling)];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, ceiling - copy.Length + 1));
            cancellationToken.ThrowIfCancellationRequested();
            if (count == 0)
            {
                return copy.ToArray();
            }

            if (copy.Length + count > ceiling)
            {
                throw new InvalidDataException("The Redguard scene input exceeds its byte allowance.");
            }

            copy.Write(buffer, 0, count);
        }
    }

    /// <summary>Reads an exact span without disposing the source and observes cancellation between partial reads.</summary>
    internal static void ReadExactly(Stream stream, Span<byte> target, CancellationToken cancellationToken)
    {
        while (!target.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(target);
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0)
            {
                throw new InvalidDataException("The Redguard companion ended before its declared span.");
            }

            target = target[read..];
        }
    }
}
