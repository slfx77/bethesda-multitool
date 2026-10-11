using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The light ramp one texture draws through, as <see cref="Bs6SceneRampInheritance" /> bound it in the scene's load
///     order: its own HTBL, the HTBL of the texture loaded before it (when it carries none), or none.
/// </summary>
/// <param name="Texture">The texture's identity: its BSI entry name and content hash.</param>
/// <param name="Name">The texture's name (the BSI entry's stem).</param>
/// <param name="Ramp">The ramp it draws through, or null when it carries none and no texture with one was loaded before it.</param>
/// <param name="RampSource">The name of the texture whose HTBL <paramref name="Ramp" /> is, or null.</param>
/// <param name="RampIdentity">The identity of that texture, or null.</param>
/// <param name="RampLocation">Where that HTBL lies in its BSI entry, or null when unknown.</param>
/// <param name="Inherited">True when the texture carries no HTBL of its own.</param>
/// <param name="LoadOrdinal">The texture's position in the load order, 0-based.</param>
internal sealed record Bs6SceneRampBinding(
    string Texture,
    string Name,
    BsiLightRamp? Ramp,
    string? RampSource,
    string? RampIdentity,
    SceneSourceLocation? RampLocation,
    bool Inherited,
    int LoadOrdinal);
