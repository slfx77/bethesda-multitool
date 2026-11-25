#if WINDOWS_GUI
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     A batch set's transparent list as the static slot assignment reads it. The identity is built here and
///     only here, so the compare against the previous list and the lookup use the same one; the static class is
///     <see cref="BlendedStaticConstants12.IsStaticClass" />, unchanged.
/// </summary>
internal readonly struct ReferenceBlendedStaticDraws(List<BlendedReferenceDraw> draws) : IBlendedStaticDrawList
{
    private readonly List<BlendedReferenceDraw> _draws = draws;

    /// <inheritdoc />
    public int Count => _draws.Count;

    /// <inheritdoc />
    public BlendedStaticDrawIdentity Identity(int index)
    {
        ref readonly var draw = ref CollectionsMarshal.AsSpan(_draws)[index];
        return new BlendedStaticDrawIdentity(draw.Submesh, draw.PhysicsLiteSeed,
            draw.ExternalEmittanceFormId, draw.SourceWorld, draw.AlphaState, draw.RenderState);
    }

    /// <inheritdoc />
    public bool IsGrass(int index) => CollectionsMarshal.AsSpan(_draws)[index].IsGrass;

    /// <inheritdoc />
    public bool IsStaticClass(int index) =>
        BlendedStaticConstants12.IsStaticClass(in CollectionsMarshal.AsSpan(_draws)[index]);

    /// <inheritdoc />
    public object Submesh(int index) => CollectionsMarshal.AsSpan(_draws)[index].Submesh;

    /// <inheritdoc />
    public uint ExternalEmittance(int index) => CollectionsMarshal.AsSpan(_draws)[index].ExternalEmittanceFormId;
}
#endif
