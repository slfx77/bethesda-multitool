// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>An explicit source-bound HKX selection taking precedence over an automatic initial actor pose.</summary>
/// <param name="AnimationPath">Exact virtual animation path in the retained source selection.</param>
/// <param name="SkeletonPath">Exact virtual skeleton path paired with the selected animation.</param>
/// <param name="TimeSeconds">Requested source sample time; admission does not wrap or clamp it.</param>
internal sealed record BethesdaViewerHavokSelection(string AnimationPath, string SkeletonPath, float TimeSeconds);
