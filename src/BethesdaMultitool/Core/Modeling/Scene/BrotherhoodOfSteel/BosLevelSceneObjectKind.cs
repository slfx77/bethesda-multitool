namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     What the scene made of one placement of a drawn-class record (class 0, 1, 2, 3 or 13), BoS level plan slices S9 and
///     S9b.
/// </summary>
internal enum BosLevelSceneObjectKind
{
    /// <summary>Placed: its object document is composed at the placement's transform.</summary>
    Placed,

    /// <summary>The record's <c>+0x30</c> mesh tag is 0: the engine draws nothing (0x001813E4); skipped without a warning.</summary>
    Meshless,

    /// <summary>A class-3 record whose <c>+0xC0</c> is not 0: the class-3 slot table does not apply (spec 15.1).</summary>
    ItemTypeNotZero,

    /// <summary>The record is shorter than the fields the rule reads.</summary>
    RecordTooShort,

    /// <summary>The mesh tag is in no resident clump.</summary>
    MeshUnresolved,

    /// <summary>The mesh section does not read as the console's object mesh, or is past the section bound.</summary>
    MeshRefused,

    /// <summary>The mesh's default-visible submeshes keep no triangle.</summary>
    NoVisibleTriangle,

    /// <summary>The document would pass the level's vertex budget.</summary>
    OverBudget
}
