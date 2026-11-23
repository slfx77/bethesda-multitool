// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The standalone viewer's light, ours and not any game's: a standalone model has no cell or weather.
///     Raw NIFs (Explore > Assets, Model Tools, model tiles, render model) take one brighter rig for every
///     game, keyed from the camera's north-north-west side so that every face the default views see shows a
///     mid texel at or above its own value. Qualified actors keep their studio rig; every other purpose keeps
///     the earlier neutral rig.
/// </summary>
internal static class BethesdaViewerPreviewLightPolicy
{
    /// <summary>Raw-NIF key, toward the light: above, north-north-west of the model.</summary>
    internal static readonly Vector3 ModelKeyDirection = Vector3.Normalize(new Vector3(-0.35f, 0.6f, 1f));

    internal const float ModelKeyStrength = 0.6f;
    internal const float ModelAmbientStrength = 0.7f;

    /// <summary>The model rig as the model tile rule spells it; change it with the three values above.</summary>
    internal const string ModelRigToken = "preview-light/v2:key(-0.35,0.6,1)x0.6+ambient0.7";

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
