namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The class of a patch sample by its two low flag bits (spec 12), each drawn as its own primitive and material:
///     the point query answers all three alike.
/// </summary>
internal enum BosLevelSceneGroundClass
{
    /// <summary>Bits 0 and 1 clear.</summary>
    Walkable = 0,

    /// <summary>Bit 0 set (bit 1 either way): an obstruction, which blocks a move within its radius (0x001A9C20).</summary>
    Obstruction = 1,

    /// <summary>Bit 1 set, bit 0 clear: skipped by the radius floor search 0x001A98A0, not an obstruction.</summary>
    FloorSearchSkip = 2
}
