// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>One preview light of ours: a key toward <paramref name="KeyDirection" />, a flat fill.</summary>
/// <param name="KeyDirection">Unit vector from the surface toward the light (+Z up, +Y north).</param>
/// <param name="KeyStrength">Key color on all three channels.</param>
/// <param name="AmbientStrength">Ambient color on all three channels.</param>
internal readonly record struct BethesdaViewerPreviewLightRig(Vector3 KeyDirection, float KeyStrength,
    float AmbientStrength);
