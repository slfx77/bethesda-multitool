// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>A prepared composed-preview context or an explicit reason its required inputs are unavailable.</summary>
/// <param name="Context">Qualified context, or null when preparation cannot be completed.</param>
/// <param name="UnavailableReason">Why no context was admitted; null on success.</param>
internal sealed record OriginalSkyrimPreviewContextResult(
    OriginalSkyrimPreviewContext? Context, string? UnavailableReason);
