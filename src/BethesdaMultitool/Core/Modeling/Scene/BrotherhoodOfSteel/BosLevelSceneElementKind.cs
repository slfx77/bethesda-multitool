namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What the world document made of one world element (<see cref="BosLevelSceneElementOutcome" />).</summary>
internal enum BosLevelSceneElementKind
{
    /// <summary>A drawable element drawn with its texture.</summary>
    Textured,

    /// <summary>A drawable element drawn with the untextured material (cell 0, or a descriptor that does not resolve).</summary>
    Untextured,

    /// <summary>A water element drawn as a flat quad.</summary>
    Water,

    /// <summary>An element not drawn: its packet does not decode, it keeps no triangle, or its water square is empty.</summary>
    Refused
}
