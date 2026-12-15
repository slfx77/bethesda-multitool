using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The native memory of one decoded model's large vertex blocks. As arrays they would go on the large object heap,
///     which only a full collection empties, and WinUI stops the window for the whole length of one: streaming central
///     Boston made 1.25 GB of them in 25 seconds. Reusing arrays did not help, because decoding runs ahead of uploading
///     and hundreds of megabytes wait for the GPU at once.
///     <para>
///         The decode that makes the model fills the blocks on its own thread; the world cache frees them on the window
///         thread when the model is on the GPU. A model dropped without an upload frees them when it is collected.
///     </para>
/// </summary>
internal sealed unsafe class DecodedVertexLease12 : IDisposable
{
    /// <summary>The runtime puts an object of this many bytes or more on the large object heap.</summary>
    private const int LargeObjectBytes = 85_000;

    /// <summary>The shortest block worth lending. A shorter one is cheap to make and to collect as an array.</summary>
    internal static readonly int SmallestLentLength = LargeObjectBytes / GpuMeshUploader.GpuVertexSize;

    private readonly List<nint> _blocks = [];
    private int _released;

    /// <summary>Frees what a dropped model still holds.</summary>
    ~DecodedVertexLease12()
    {
        FreeBlocks();
    }

    /// <summary>The model is on the GPU and its lent vertices are gone.</summary>
    internal bool IsReleased => Volatile.Read(ref _released) != 0;

    /// <summary>Provides room for one submesh. A small one gets an array of its own.</summary>
    /// <param name="count">Vertices of the submesh.</param>
    /// <param name="destination">
    ///     Exactly <paramref name="count" /> vertices to write, which may hold anything: the caller writes every field of
    ///     every vertex.
    /// </param>
    /// <returns>The same vertices for the decoded submesh.</returns>
    internal DecodedVertices12 Rent(int count, out Span<GpuMeshUploader.GpuVertex> destination)
    {
        ObjectDisposedException.ThrowIf(IsReleased, this);
        if (count < SmallestLentLength)
        {
            var own = new GpuMeshUploader.GpuVertex[count];
            destination = own;
            return own;
        }

        // Room in the list first, so a block that was allocated is always listed.
        _blocks.EnsureCapacity(_blocks.Count + 1);
        var block = (nint)NativeMemory.Alloc((nuint)count, (nuint)sizeof(GpuMeshUploader.GpuVertex));
        _blocks.Add(block);
        destination = new Span<GpuMeshUploader.GpuVertex>((void*)block, count);
        return new DecodedVertices12(block, count, this);
    }

    /// <summary>
    ///     Frees every block. Only the first call does anything. Nothing may be reading the vertices; a later read throws.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        FreeBlocks();
        GC.SuppressFinalize(this);
    }

    private void FreeBlocks()
    {
        foreach (var block in _blocks)
        {
            NativeMemory.Free((void*)block);
        }

        _blocks.Clear();
    }
}
