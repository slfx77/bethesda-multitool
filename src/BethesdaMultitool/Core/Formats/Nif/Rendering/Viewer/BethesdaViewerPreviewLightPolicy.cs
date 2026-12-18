// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The standalone viewer's light, ours and not any game's: a standalone model has no cell or weather.
///     Raw NIFs (Explore > Assets, Model Tools, model tiles, render model) take one brighter rig for every
///     game, keyed from the camera's north-north-west side so that every face the default views see shows a
///     mid texel at or above its own value. Key 0.7 and ambient 0.84 show a mid texel on the top, north and west faces
///     as 180, 151 and 133 under the plain clamp, where key 0.6 and ambient 0.7 showed 180, 153 and 132 under GammaAces
///     until the owner ruling of December 17, 2026 (fitted so the reviewed look stays; under the clamp the old values
///     showed 152, 127 and 111). Qualified actors keep their studio rig; every other purpose keeps the earlier neutral
///     rig.
/// </summary>
internal static class BethesdaViewerPreviewLightPolicy
{
    /// <summary>Raw-NIF key, toward the light: above, north-north-west of the model.</summary>
    internal static readonly Vector3 ModelKeyDirection = Vector3.Normalize(new Vector3(-0.35f, 0.6f, 1f));

    internal const float ModelKeyStrength = 0.7f;
    internal const float ModelAmbientStrength = 0.84f;

    /// <summary>The model rig as the model tile rule spells it; change it with the three values above.</summary>
    internal const string ModelRigToken = "preview-light/v3:key(-0.35,0.6,1)x0.7+ambient0.84";

    /// <summary>The earlier neutral key, kept for creatures, world references and classic meshes.</summary>
    internal static readonly Vector3 NeutralKeyDirection = Vector3.Normalize(new Vector3(0.5f, 0.5f, 1f));

    internal const float NeutralKeyStrength = 0.6f;
    internal const float NeutralAmbientStrength = 0.4f;

    /// <summary>Selects the rig for one scene.</summary>
    /// <param name="purpose">The scene's purpose.</param>
    /// <param name="qualifiedActor">Whether the scene carries a qualified actor portrait binding.</param>
    internal static BethesdaViewerPreviewLightRig Resolve(BethesdaViewerScenePurpose purpose, bool qualifiedActor)
    {
        if (qualifiedActor)
        {
            return new(BethesdaActorPortraitPolicy.StudioKeyDirection, BethesdaActorPortraitPolicy.StudioKeyStrength,
                BethesdaActorPortraitPolicy.StudioAmbientStrength);
        }
        return purpose is BethesdaViewerScenePurpose.RawNif or BethesdaViewerScenePurpose.StandaloneGeometry
            ? new(ModelKeyDirection, ModelKeyStrength, ModelAmbientStrength)
            : new(NeutralKeyDirection, NeutralKeyStrength, NeutralAmbientStrength);
    }
}
