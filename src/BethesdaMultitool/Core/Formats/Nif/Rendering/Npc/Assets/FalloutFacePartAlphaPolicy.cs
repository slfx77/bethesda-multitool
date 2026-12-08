using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;

/// <summary>
///     The Fallout 3 and New Vegas teeth alpha. BSFaceGenManager::CreateFaceGenHead removes the alpha property of the
///     lower and upper teeth (RACE head parts 3 and 4) and attaches the manager's one shared NiAlphaProperty instead
///     (facegen_shader_binding_decompiled_pdb_xenon.txt:2459-2467). The manager's constructor builds that property's
///     flags as 0xEC | 0x200, then (flags &amp; 0xE3FF) | 0x1000 = 0x12EC, with threshold 100
///     (facegen_default_fallback_texture.txt:317-331): alpha test GREATER 100 with blending off. The teeth NIFs carry
///     0x10ED with threshold 0 (blending on, no test), which the engine never uses for an actor.
/// </summary>
internal static class FalloutFacePartAlphaPolicy
{
    /// <summary>
    ///     The shared teeth NiAlphaProperty flags: blend bit 0 clear, source SRC_ALPHA (6), destination
    ///     INV_SRC_ALPHA (7), test bit 9 set, test function GREATER (4).
    /// </summary>
    internal const ushort EngineTeethAlphaFlags = 0x12EC;

    /// <summary>The shared teeth NiAlphaProperty alpha test threshold.</summary>
    internal const byte EngineTeethAlphaThreshold = 100;

    /// <summary>
    ///     True for the lower and upper teeth of a Fallout 3 or New Vegas actor. Every other part and every other game
    ///     keeps the alpha property its NIF authors.
    /// </summary>
    /// <param name="game">The actor's game.</param>
    /// <param name="kind">The race face part.</param>
    /// <returns>Whether <see cref="Apply" /> replaces the part's alpha state.</returns>
    internal static bool AppliesTo(BethesdaGame game, NpcFacePartKind kind)
    {
        return (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) &&
               (kind is NpcFacePartKind.LowerTeeth or NpcFacePartKind.UpperTeeth);
    }

    /// <summary>
    ///     Replaces the submesh's NiAlphaProperty state with the engine's shared teeth property, decoding the flags
    ///     the way <c>NifRenderPropertyReader.ReadAlphaProperty</c> decodes an authored one. Must run before the
    ///     submesh is cloned into a scene.
    /// </summary>
    /// <param name="submesh">A lower or upper teeth submesh.</param>
    internal static void Apply(RenderableSubmesh submesh)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        submesh.HasAlphaBlend = (EngineTeethAlphaFlags & 1) != 0;
        submesh.HasAlphaTest = (EngineTeethAlphaFlags & (1 << 9)) != 0;
        submesh.AlphaTestThreshold = EngineTeethAlphaThreshold;
        submesh.AlphaTestFunction = (byte)((EngineTeethAlphaFlags >> 10) & 0x7);
        submesh.SrcBlendMode = (byte)((EngineTeethAlphaFlags >> 1) & 0xF);
        submesh.DstBlendMode = (byte)((EngineTeethAlphaFlags >> 5) & 0xF);
    }
}
