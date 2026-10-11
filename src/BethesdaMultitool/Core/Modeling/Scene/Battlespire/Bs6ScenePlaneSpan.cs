using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One drawn plane of an XnGine mesh primitive as the reader lays it out (<see cref="Bs6ScenePlaneLayout" />): the
///     plane's ordinal, its header byte at +1 (the byte GAME.EXE lights the face by), its contiguous vertex range, and the
///     sphere and normal GAME.EXE registers point lights against.
/// </summary>
/// <param name="Plane">The plane's ordinal in the record's plane list.</param>
/// <param name="LightByte">The plane header byte at +1.</param>
/// <param name="FirstVertex">The primitive vertex of the plane's corner 0.</param>
/// <param name="VertexCount">The plane's corner count, one vertex each.</param>
/// <param name="Sphere">The plane's bounding sphere and normal in the mesh's frame, in BS6 units.</param>
internal readonly record struct Bs6ScenePlaneSpan(
    int Plane,
    byte LightByte,
    int FirstVertex,
    int VertexCount,
    BattlespireFaceSphere Sphere);
