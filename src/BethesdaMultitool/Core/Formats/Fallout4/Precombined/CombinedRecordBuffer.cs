using System.Buffers;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The bytes of the last record its owner read, in an array from the shared pool. A Boston load reads records for
///     about half a gigabyte, which as fresh arrays was garbage as soon as each was decoded. Used by one thread.
/// </summary>
internal sealed class CombinedRecordBuffer : IDisposable
{
    private byte[] _bytes = [];

    /// <summary>Room for one record, replacing the record before it.</summary>
    /// <param name="length">The record's length.</param>
    /// <returns>Exactly <paramref name="length" /> bytes, not cleared.</returns>
    internal ArraySegment<byte> Reserve(int length)
    {
        if (_bytes.Length < length)
        {
            Dispose();
            _bytes = ArrayPool<byte>.Shared.Rent(length);
        }

        return new ArraySegment<byte>(_bytes, 0, length);
    }

    /// <summary>Returns the array; a record read into it must not be used afterwards.</summary>
    public void Dispose()
    {
        var bytes = _bytes;
        _bytes = [];
        if (bytes.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
