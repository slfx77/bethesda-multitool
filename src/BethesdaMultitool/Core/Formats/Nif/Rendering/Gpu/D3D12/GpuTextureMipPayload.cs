namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>One mip's dimensions and read-only bytes, possibly a slice of an owned encoded DDS.</summary>
internal sealed record GpuTextureMipPayload
{
    private readonly byte[] _storage;

    internal GpuTextureMipPayload(int width, int height, byte[] bytes)
        : this(width, height, bytes, 0, bytes.Length)
    {
    }

    /// <summary>The caller transfers immutable use of the specified storage; no array is pooled or returned.</summary>
    internal GpuTextureMipPayload(int width, int height, byte[] storage, int offset, int length)
    {
        Bytes = storage.AsMemory(offset, length);
        _storage = storage;
        Width = width;
        Height = height;
    }

    public int Width { get; }
    public int Height { get; }
    public ReadOnlyMemory<byte> Bytes { get; }
    internal object StorageIdentity => _storage;
    internal long RetainedByteSize => _storage.LongLength;
}
