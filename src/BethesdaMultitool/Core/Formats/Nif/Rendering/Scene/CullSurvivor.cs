namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     A placement the cull kept, named where its cell stores it instead of copied (a placement is about 150
///     bytes). A cell's placement array is never written after it is built, and a rebuilt cell installs a new
///     array, so the entry stays the placement the cull tested for as long as a survivor list holds it.
/// </summary>
internal readonly struct CullSurvivor
{
    private readonly RenderableReference[] _placements;
    private readonly int _index;

    /// <summary>Names the placement at <paramref name="index" /> of a cell's placement array.</summary>
    /// <param name="placements">The cell's placement array.</param>
    /// <param name="index">The placement's position in it.</param>
    internal CullSurvivor(RenderableReference[] placements, int index)
    {
        _placements = placements;
        _index = index;
    }

    /// <summary>The placement, read in place.</summary>
    internal ref readonly RenderableReference Reference => ref _placements[_index];
}
