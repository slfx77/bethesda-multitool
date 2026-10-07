namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Where a mesh name a Redguard map places was found (<see cref="RedguardSceneMeshes" />).</summary>
internal enum RedguardSceneMeshOrigin
{
    /// <summary>Not found: no ROB, no segment of the name, an unsafe name, or a placeholder whose loose file is missing.</summary>
    Absent,

    /// <summary>A nonempty segment of the map's own ROB, read as a cut-1c XnGine <c>.3D</c>.</summary>
    Inline,

    /// <summary>An empty ROB segment, resolved through the loose <c>3dart</c> <c>.3DC</c> of its name.</summary>
    Placeholder
}
