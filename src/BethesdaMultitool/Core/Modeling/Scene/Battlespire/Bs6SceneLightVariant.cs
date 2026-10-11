using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One lit texture variant of a scene read (<see cref="Bs6SceneLighting" />): one texture drawn through one ramp at one
///     row, produced once per read and shared by every placed document that draws it, so the encoded bytes exist once and
///     the composed scene binds one image row per variant (<see cref="Bs6SceneLightBindings" />).
/// </summary>
/// <param name="Texture">The texture's identity (its BSI entry name and content hash).</param>
/// <param name="Row">The HTBL row, 0..31.</param>
/// <param name="Png">The variant: the texture's own indexed PNG with the row's palette as its PLTE.</param>
/// <param name="Descriptor">The PNG's storage description (the texture's own).</param>
internal sealed record Bs6SceneLightVariant(
    string Texture,
    int Row,
    SceneImagePayload Png,
    SceneTextureDescriptor Descriptor);
