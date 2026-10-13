namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One terraced rectangle of a ground patch (<see cref="BosLevelSceneGround.Terraces" />): the samples of columns
///     <paramref name="Column0" /> to <paramref name="Column1" /> and rows <paramref name="Row0" /> to
///     <paramref name="Row1" /> (inclusive, patch-relative), which share one height and one sample class.
/// </summary>
/// <param name="Column0">The first sample column.</param>
/// <param name="Row0">The first sample row.</param>
/// <param name="Column1">The last sample column.</param>
/// <param name="Row1">The last sample row.</param>
/// <param name="Height">The samples' height, sample &gt;&gt; 4 (the record's base not added).</param>
/// <param name="Class">The samples' class.</param>
internal readonly record struct BosLevelSceneGroundRectangle(int Column0, int Row0, int Column1, int Row1, int Height,
    BosLevelSceneGroundClass Class)
{
    /// <summary>The samples the rectangle covers.</summary>
    public int Samples => (Column1 - Column0 + 1) * (Row1 - Row0 + 1);
}
