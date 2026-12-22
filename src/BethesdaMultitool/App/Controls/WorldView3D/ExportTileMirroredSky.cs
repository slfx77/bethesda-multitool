using System.Numerics;

namespace BethesdaMultitool;

/// <summary>
///     The sky one 3D export tile's water mirrors. A parallel view's rays all meet one point of the sky, so the water
///     mirrors what a perspective camera framing the same picture would see in it.
/// </summary>
/// <param name="ViewProj">That camera's view of the sky for the tile, the camera at the origin.</param>
/// <param name="FramingDistance">How far that camera stands from the picture, in world units: the ripples fade with it.</param>
internal readonly record struct ExportTileMirroredSky(Matrix4x4 ViewProj, float FramingDistance);
