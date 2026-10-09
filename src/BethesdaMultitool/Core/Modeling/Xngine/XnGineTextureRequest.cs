using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>What <see cref="XnGineModelTextures.Resolve" /> needs from a read.</summary>
/// <param name="Item">The model occurrence whose companions are resolved.</param>
/// <param name="Context">The read context: its companion resolver and its purpose (inspection builds no pixel payload).</param>
/// <param name="Game">The established game (Unknown resolves nothing).</param>
/// <param name="Container">The container facts of the item (a ROB names the map whose palette applies), or null.</param>
/// <param name="Keys">The primitive keys, in primitive order.</param>
/// <param name="Mode">Whether textured keys bind images (<c>.3D</c>) or stay untextured (<c>.3DC</c>, decision D3).</param>
/// <param name="Codec">Every pixel operation (a spy in tests).</param>
/// <param name="AllowanceBytes">The read's companion allowance.</param>
internal sealed record XnGineTextureRequest(
    ModelSourceItem Item,
    ModelReadContext Context,
    BethesdaGame Game,
    ClassicContainerFacts? Container,
    IReadOnlyList<XnGineTextureKey> Keys,
    XnGineTextureMode Mode,
    IXnGineTextureCodec Codec,
    long AllowanceBytes)
{
    /// <summary>
    ///     The context a Daggerfall read's keys are remapped in (<see cref="DaggerfallTextureVariants" />, B5): the TEXTURE
    ///     set each plane is drawn from; null keeps every stored set (a mesh read alone, or another game).
    /// </summary>
    public DaggerfallTextureVariants? Variants { get; init; }
}
