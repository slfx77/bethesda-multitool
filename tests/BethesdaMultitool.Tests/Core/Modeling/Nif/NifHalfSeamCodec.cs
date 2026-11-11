using BethesdaMultitool.Core.Modeling.Nif;
using DDXConv;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Counts the existing codec seam while forwarding every operation to the real production codec.</summary>
internal sealed class NifHalfSeamCodec : INifTextureCodec
{
    /// <summary>The number of actual encoder entries, including a cancellation before the delegated work.</summary>
    internal int Encodes { get; private set; }

    /// <summary>The entries whose delegated production encoder returned a complete EXR array.</summary>
    /// <remarks>Every entry ends as exactly one output or one recorded <see cref="Failures" /> row.</remarks>
    internal int Outputs { get; private set; }

    /// <summary>Each exception that left an entry, including cancellation, with its one-based entry number.</summary>
    internal List<(int Entry, Exception Failure)> Failures { get; } = [];

    /// <summary>Optional cancellation injected at an exact counted encoder entry.</summary>
    internal Action<int>? BeforeEncode { get; init; }

    /// <inheritdoc />
    public DdsImageInfo InspectDds(ReadOnlySpan<byte> content, CancellationToken token) => NifTextureCodec.Instance.InspectDds(content, token);

    /// <inheritdoc />
    public byte[] RelayoutDdx(byte[] bytes, DecodeDiagnostics diagnostics) => NifTextureCodec.Instance.RelayoutDdx(bytes, diagnostics);

    /// <inheritdoc />
    public byte[] EncodeBc5SnormFloatExr(ReadOnlyMemory<byte> content, long maximumDecodedBytes,
        long maximumEncodedBytes, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("This fixture must not invoke signed pixel decoding.");

    /// <inheritdoc />
    public byte[] EncodeHalfExr(int width, int height, ReadOnlyMemory<byte> pixels, long maximumBytes, CancellationToken token)
    {
        Encodes++;
        var entry = Encodes;
        try
        {
            BeforeEncode?.Invoke(entry);
            var encoded = NifTextureCodec.Instance.EncodeHalfExr(width, height, pixels, maximumBytes, token);
            Outputs++;
            return encoded;
        }
        catch (Exception failure)
        {
            Failures.Add((entry, failure));
            throw;
        }
    }
}
