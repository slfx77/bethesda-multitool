namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What a ground record became in the collision layer (<see cref="BosLevelSceneGround" />).</summary>
internal enum BosLevelSceneGroundRecordKind
{
    /// <summary>A node placing its patch's terraced mesh.</summary>
    Drawn = 0,

    /// <summary>Its patch holds no sample (width or height 0): no geometry, and the point query never matches it.</summary>
    EmptyPatch,

    /// <summary>Flag bit 1: the point query skips it (no retail record).</summary>
    Disabled,

    /// <summary>Its cosine and sine are both 0, so its local frame has no inverse (no retail record).</summary>
    DegenerateFrame,

    /// <summary>Its patch's mesh would pass the level's vertex budget.</summary>
    OverBudget
}
