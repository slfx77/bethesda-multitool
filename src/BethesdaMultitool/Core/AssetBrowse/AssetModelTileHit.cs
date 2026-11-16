// SPDX-License-Identifier: 0BSD
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One verified stored model tile and whether it was drawn over the stated backdrop.</summary>
/// <param name="Image">The stored pixels, verified against their dependencies.</param>
/// <param name="StatedBackdrop">True when the tile was drawn opaque over the stated backdrop.</param>
internal readonly record struct AssetModelTileHit(DecodedImage Image, bool StatedBackdrop);
