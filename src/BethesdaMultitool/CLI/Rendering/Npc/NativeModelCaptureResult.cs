// SPDX-License-Identifier: 0BSD
#if WINDOWS_GUI
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>One retired native capture: pixels, texture reads, profile admission, backdrop mode.</summary>
/// <param name="Sprite">Detached RGBA pixels after native retirement.</param>
/// <param name="TextureReads">Native texture reads, or null when they were not captured or were incomplete.</param>
/// <param name="ProfileAdmitted">Whether the effective capture profile admits disk persistence.</param>
/// <param name="StatedBackdrop">True when the model was drawn opaque over the stated backdrop.</param>
internal readonly record struct NativeModelCaptureResult(SpriteResult Sprite,
    IReadOnlyList<AssetSelectionReceipt>? TextureReads, bool ProfileAdmitted, bool StatedBackdrop);
#endif
