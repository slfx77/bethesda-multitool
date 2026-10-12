using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The renderer state one World-tab render body inherits from the body that ran before it, as R1A-MAP lists it:
///     per-call state on the shared reference and water renderers and on the control that a body reads without
///     setting (or sets without restoring). A value copy, compared field by field, so the live frame can trace only
///     the frames where it changes. Bindless indices use <see cref="InheritedStateTrace.NoBindlessIndex" /> for
///     "none", as the renderers do; persistent SRV slots are null until allocated.
/// </summary>
/// <param name="HasReferences">The reference renderer exists.</param>
/// <param name="LeafBillboardRight">SpeedTree leaf-card right axis; W carries the leaf-lighting strength.</param>
/// <param name="LeafBillboardUp">SpeedTree leaf-card up axis.</param>
/// <param name="Visibility">The reference renderer's non-spatial visibility key, hidden categories included.</param>
/// <param name="TransparencyStreamActive">The transparency-routing flag batches are built under.</param>
/// <param name="ShadowCaptureArmed">The reference renderer is recording sun-shadow casters.</param>
/// <param name="CaptureWindActive">The pinned capture wind rig, rather than the live one, drives animation.</param>
/// <param name="AnimationClockSeconds">The reference animation clock.</param>
/// <param name="ReferenceSceneDepthIndex">Scene-depth SRV of the deferred blended pass.</param>
/// <param name="ReferenceSceneDepthSampleCount">Sample count of that SRV (0 when none).</param>
/// <param name="ShadowParams0">b3 sun-shadow parameters, cascade 0, as last bound.</param>
/// <param name="ShadowParams1">b3 sun-shadow parameters, cascade 1.</param>
/// <param name="ShadowParams2">b3 sun-shadow parameters, cascade 2.</param>
/// <param name="ShadowParams3">b3 sun-shadow parameters, cascade 3.</param>
/// <param name="ShadowMatricesHash">FNV-1a of the four bound b3 shadow matrices (<see cref="InheritedStateTrace.HashMatrices" />).</param>
/// <param name="HasWater">The water renderer exists.</param>
/// <param name="WaterSceneDepthIndex">Scene-depth SRV the water samples.</param>
/// <param name="WaterSceneDepthSampleCount">Sample count of that SRV.</param>
/// <param name="WaterReflectionIndex">Planar reflection SRV the water samples.</param>
/// <param name="WaterReflectionSceneWidth">Scene width the reflection lookup normalizes by.</param>
/// <param name="WaterReflectionSceneHeight">Scene height the reflection lookup normalizes by.</param>
/// <param name="WaterReflectionIsScene">The reflection holds mirrored scene content rather than sky only.</param>
/// <param name="ShowLighting">The control's lighting gate, read by the atmosphere binding.</param>
/// <param name="ShowFog">The control's fog gate.</param>
/// <param name="ShowSky">The control's sky gate.</param>
/// <param name="DepthSrvIndex">Persistent slot of the live scene-depth SRV.</param>
/// <param name="CaptureDepthSrvIndex">Persistent slot of the capture's scene-depth SRV.</param>
/// <param name="CaptureWaterOpaqueSnapshotSrvIndex">Persistent slot of the capture's water opaque-scene snapshot.</param>
/// <param name="OpaqueDepthSnapshotSrvIndex">Persistent slot of the live post-opaque depth snapshot.</param>
/// <param name="WaterOpaqueSnapshotSrvIndex">Persistent slot of the live water opaque-scene snapshot.</param>
/// <param name="WaterReflectionSrvIndex">Persistent slot of the live water reflection target.</param>
internal readonly record struct InheritedStateSnapshot(
    bool HasReferences,
    Vector4 LeafBillboardRight,
    Vector4 LeafBillboardUp,
    ReferenceVisibilityKey Visibility,
    bool TransparencyStreamActive,
    bool ShadowCaptureArmed,
    bool CaptureWindActive,
    double AnimationClockSeconds,
    uint ReferenceSceneDepthIndex,
    int ReferenceSceneDepthSampleCount,
    Vector4 ShadowParams0,
    Vector4 ShadowParams1,
    Vector4 ShadowParams2,
    Vector4 ShadowParams3,
    ulong ShadowMatricesHash,
    bool HasWater,
    uint WaterSceneDepthIndex,
    int WaterSceneDepthSampleCount,
    uint WaterReflectionIndex,
    uint WaterReflectionSceneWidth,
    uint WaterReflectionSceneHeight,
    bool WaterReflectionIsScene,
    bool ShowLighting,
    bool ShowFog,
    bool ShowSky,
    uint? DepthSrvIndex,
    uint? CaptureDepthSrvIndex,
    uint? CaptureWaterOpaqueSnapshotSrvIndex,
    uint? OpaqueDepthSnapshotSrvIndex,
    uint? WaterOpaqueSnapshotSrvIndex,
    uint? WaterReflectionSrvIndex);
