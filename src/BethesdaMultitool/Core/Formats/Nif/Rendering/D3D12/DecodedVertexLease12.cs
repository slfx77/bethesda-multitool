using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The vertex arrays one decoded model has on loan. The decode that makes the model borrows them on its own thread;
///     the world cache gives them all back on the window thread when the model is on the GPU. A model dropped without an
///     upload never gives its arrays back: they are collected like any other array.
/// </summary>
/// <param name="pool">The pool the arrays come from and return to.</param>
internal sealed class DecodedVertexLease12(DecodedVertexPool12 pool)
{
    private readonly List<GpuMeshUploader.GpuVertex[]> _arrays = [];
    private int _released;

    /// <summary>The model is on the GPU and its lent vertices are gone.</summary>
    internal bool IsReleased => Volatile.Read(ref _released) != 0;

    /// <summary>Provides room for one submesh. A small one gets a new array of its own.</summary>
    /// <param name="count">Vertices of the submesh.</param>
    /// <param name="destination">
    ///     Exactly <paramref name="count" /> vertices to write. A lent array holds an earlier model's vertices, so the
    ///     caller writes every field of every vertex.
    /// </param>
    /// <returns>The same vertices for the decoded submesh.</returns>
    internal DecodedVertices12 Rent(int count, out Span<GpuMeshUploader.GpuVertex> destination)
    {
        ObjectDisposedException.ThrowIf(IsReleased, this);
        if (count < DecodedVertexPool12.SmallestLentLength)
        {
            var own = new GpuMeshUploader.GpuVertex[count];
            destination = own;
            return own;
        }

        var array = pool.Rent(count);
        _arrays.Add(array);
        destination = array.AsSpan(0, count);
        return new DecodedVertices12(array, count, this);
    }

    /// <summary>Gives every array back. Only the first call does anything.</summary>
    internal void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        foreach (var array in _arrays)
        {
            pool.Return(array);
        }

        _arrays.Clear();
    }
}
