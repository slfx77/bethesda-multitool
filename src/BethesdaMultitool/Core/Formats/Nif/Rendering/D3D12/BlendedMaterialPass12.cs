using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Reuses material constants within one render-thread blend pass without changing placement order.</summary>
internal sealed class BlendedMaterialPass12
{
    // Original IDs select a slot cheaply. Only the exact live submesh and placement's emittance may share its value.
    private const int Capacity = 256;
    private readonly object?[] _owners = new object?[Capacity];
    private readonly uint[] _emittance = new uint[Capacity];
    private readonly Material[] _materials = new Material[Capacity];

    internal ref Material GetSlot(uint meshId, int sourceBlockIndex, object submesh, uint externalEmittanceFormId,
        out bool reused)
    {
        var slot = (int)((meshId ^ unchecked((uint)sourceBlockIndex)) & (Capacity - 1));
        reused = ReferenceEquals(_owners[slot], submesh) && _emittance[slot] == externalEmittanceFormId;
        if (!reused)
        {
            _owners[slot] = submesh;
            _emittance[slot] = externalEmittanceFormId;
        }
        return ref _materials[slot];
    }

    // Release every borrowed submesh and invalidate its numeric lanes on exit, including exceptional exits.
    internal void Clear() => Array.Clear(_owners);

    internal struct Material
    {
        public Vector4 TextureState;
        public Vector4 Specular;
        public Vector4 EffectTint;
        public Vector4 EffectFalloff;
        public Vector4 EnvMap;
        public Vector2 UvOffset;
        public uint NormalIndex;
        public uint AuxiliaryIndex;
        public uint GradientIndex;
    }
}
