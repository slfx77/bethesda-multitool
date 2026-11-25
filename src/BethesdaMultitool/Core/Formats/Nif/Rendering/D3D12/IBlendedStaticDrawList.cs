namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// What the static slot assignment reads of a transparent draw list, by draw index. The renderer's list
/// implements it over its draws; a test implements it over plain arrays, so the assignment runs headless.
/// Implement it on a struct: the assignment is generic over it, so the calls are specialized and inlined.
/// </summary>
internal interface IBlendedStaticDrawList
{
    /// <summary>The number of draws in the list.</summary>
    int Count { get; }

    /// <summary>The identity the slot table keys the draw's slot by.</summary>
    BlendedStaticDrawIdentity Identity(int index);

    /// <summary>Whether the draw is grass; with the submesh object it decides the draw's static class.</summary>
    bool IsGrass(int index);

    /// <summary>
    /// Whether the draw may keep a persistent block. Must be a function of the submesh object and
    /// <see cref="IsGrass" /> alone, which the assignment relies on for a draw the previous list also holds.
    /// </summary>
    bool IsStaticClass(int index);

    /// <summary>The submesh object, which keys the material entry by reference.</summary>
    object Submesh(int index);

    /// <summary>The external emittance form id, the other half of the material entry's key.</summary>
    uint ExternalEmittance(int index);
}
