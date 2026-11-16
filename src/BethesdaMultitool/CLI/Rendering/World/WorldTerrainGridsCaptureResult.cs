// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>
///     The figures of one perspective frame of Fallout 76's ground grids (<c>render world-terrain --view
///     perspective</c>, FO76-GROUND-CLI design D6), read from the grids' renderer in the frame read back.
/// </summary>
/// <param name="Level0Width">The level-0 width the frame drew, in texels (equal to the width asked for).</param>
/// <param name="DrawnLevelCount">The levels the frame's set drew (hidden and absent levels left out).</param>
/// <param name="LastLiveCut">The live color pass's cut: patches kept per level, written and truncated.</param>
/// <param name="FarPlane">The far plane the pass cut with, world units ("BMT's far plane").</param>
/// <param name="Reach">The farthest drawn patch corner from the camera in the XY plane, world units.</param>
/// <param name="Eye">The camera position, world units.</param>
/// <param name="Target">The point the camera aims at: the square's center at its largest terrain height.</param>
/// <param name="FramesRecorded">The frames recorded, the one read back included.</param>
internal sealed record WorldTerrainGridsCaptureResult(int Level0Width, int DrawnLevelCount,
    TerrainClipmapCutResult LastLiveCut, float FarPlane, float Reach, Vector3 Eye, Vector3 Target,
    int FramesRecorded);
