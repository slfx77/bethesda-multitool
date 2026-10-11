using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One mesh of a lit level read, prepared once when the mesh is read (<see cref="Bs6SceneLighting.PrepareMesh" />):
///     its placement shape as read, the plane layout restated from its record, and the lit documents built so far, one
///     per distinct set of rows its placements draw (placements that draw the same rows share one document, so the
///     composer shares its meshes, materials and images).
/// </summary>
internal sealed class Bs6SceneLitMesh
{
    /// <summary>Prepares one mesh.</summary>
    /// <param name="shape">The mesh's placement shape as the XnGine reader built it.</param>
    /// <param name="layout">The plane layout, or null when the record does not parse again.</param>
    /// <param name="unlit">Why every placement of the mesh is drawn as read, or null.</param>
    public Bs6SceneLitMesh(ModelDocument shape, Bs6ScenePlaneLayout? layout, string? unlit)
    {
        ArgumentNullException.ThrowIfNull(shape);
        Shape = shape;
        Layout = layout;
        Unlit = unlit;
    }

    /// <summary>The placement shape as read.</summary>
    public ModelDocument Shape { get; }

    /// <summary>The plane layout, or null when the record does not parse again.</summary>
    public Bs6ScenePlaneLayout? Layout { get; }

    /// <summary>Why every placement of the mesh is drawn as read (no layout, or one that does not check), or null.</summary>
    public string? Unlit { get; }

    /// <summary>The lit documents built so far, by the rows they draw (<see cref="Bs6SceneLighting.Signature" />).</summary>
    public Dictionary<string, ModelDocument> Documents { get; } = new(StringComparer.Ordinal);
}
