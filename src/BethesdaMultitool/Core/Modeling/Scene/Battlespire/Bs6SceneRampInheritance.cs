using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     GAME.EXE's light-ramp binding in load order (docs/formats/battlespire-bsi-lighting-20261008.md, sections 1 and 11):
///     a texture that carries an HTBL binds its own, and a texture that carries none binds the HTBL of the last texture
///     loaded before it that carried one, because the texture loader only writes the slot pointer <c>dat_421fb8</c> when
///     it meets an HTBL chunk.
/// </summary>
/// <remarks>
///     <para>
///         Read and emulated: the chunk walker <c>sub_741c8</c> stores the HTBL slot to <c>dat_421fb8</c> (0x7440A, its
///         only writer) and <c>sub_73c6c</c> copies <c>dat_421fb8</c> to the texture descriptor after the walk
///         (0x73EB7..0x73EE2), so the 101 retail entries without an HTBL inherit the previous texture's ramp (101 of 101;
///         the investigator's run 18 of 18). The 2D UI loaders never touch the pointer.
///     </para>
///     <para>
///         Load order is first use: a texture is loaded once (the descriptor tree <c>sub_8a139</c> caches it), so binding it
///         again returns its first binding and does not move the pointer. GAME.EXE loads a texture the first time it draws
///         it, so its order depends on what the camera draws first; a scene passes its own first-use order instead
///         (<see cref="Bs6SceneLighting" />), a stated approximation. A texture with no HTBL bound before any texture
///         that carries one has no ramp (in the game the pointer would hold whatever an earlier level or the start-up left
///         there).
///     </para>
///     <para>
///         Retail (lighting doc section 11, v09): seven mesh textures carry no HTBL, METL01 (112 planes), LANWOD (102),
///         STON05 (90), TUBE (46), STON04 (18), STON03 (6) and WATF2B (1).
///     </para>
/// </remarks>
internal sealed class Bs6SceneRampInheritance
{
    private readonly Dictionary<string, Bs6SceneRampBinding> _bound = new(StringComparer.Ordinal);
    private readonly List<Bs6SceneRampBinding> _order = [];
    private Bs6SceneRampBinding? _current;

    /// <summary>Every texture bound so far, in load order.</summary>
    public IReadOnlyList<Bs6SceneRampBinding> LoadOrder => _order;

    /// <summary>
    ///     Binds one texture at its first use, or returns the binding it took then (see the type remarks).
    /// </summary>
    /// <param name="texture">The texture's identity (its entry name and content hash): two uses of one entry share it.</param>
    /// <param name="name">The texture's name.</param>
    /// <param name="ramp">The texture's own HTBL rows, or null when it carries none.</param>
    /// <param name="location">Where the texture's own HTBL lies, or null.</param>
    /// <returns>The binding.</returns>
    public Bs6SceneRampBinding Bind(string texture, string name, BsiLightRamp? ramp, SceneSourceLocation? location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texture);
        ArgumentNullException.ThrowIfNull(name);
        if (_bound.TryGetValue(texture, out var known))
        {
            return known;
        }

        Bs6SceneRampBinding binding;
        if (ramp is not null)
        {
            binding = new Bs6SceneRampBinding(texture, name, ramp, name, texture, location, false, _order.Count);
            _current = binding;
        }
        else
        {
            binding = new Bs6SceneRampBinding(texture, name, _current?.Ramp, _current?.Name, _current?.Texture,
                _current?.RampLocation, true, _order.Count);
        }

        _bound.Add(texture, binding);
        _order.Add(binding);
        return binding;
    }
}
