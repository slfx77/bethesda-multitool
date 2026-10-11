namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     What lighting did to one lit document of a scene (<see cref="Bs6SceneLighting" />), counted once per document; the
///     scene adds it once for every placement of the document. A plane is a drawn source plane of a mesh (one that keeps a
///     triangle), and a flat sprite's quad counts as one plane. The rows every placement draws are counted per placement
///     (<see cref="Bs6SceneLightCensus" />), because placements that share a document can register different lights.
/// </summary>
internal sealed class Bs6SceneLightTally
{
    /// <summary>Whether the document is a flat sprite's quad.</summary>
    public bool IsSprite { get; init; }

    /// <summary>Planes drawn through a lit texture variant.</summary>
    public int LitPlanes { get; set; }

    /// <summary>Planes on solid colour keys, which keep their colour (the fill writer is not settled per row).</summary>
    public int SolidPlanes { get; set; }

    /// <summary>Planes whose key binds no image (a stem no entry matches, an image that did not decode).</summary>
    public int UnboundPlanes { get; set; }

    /// <summary>Planes whose texture has no usable ramp: no HTBL and none loaded before it, or a malformed HTBL.</summary>
    public int NoRampPlanes { get; set; }

    /// <summary>Planes of a document drawn as it was read because its layout did not check (<see cref="Unlit" />).</summary>
    public int UnlitPlanes { get; set; }

    /// <summary>Planes drawn through an inherited ramp, by the texture that carries no HTBL.</summary>
    public SortedDictionary<string, int> InheritedPlanes { get; } = new(StringComparer.Ordinal);

    /// <summary>Why the whole document is drawn as it was read, or null.</summary>
    public string? Unlit { get; set; }
}
