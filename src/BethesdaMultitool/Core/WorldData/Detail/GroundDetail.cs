namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The Ground detail row's values as the ground renderer and the Performance card use them (FO76-CLIPMAP-DRAW r2
///     5.6, 7.2): the width in texels of level 0, the finest of Fallout 76's five ground grids. The game's width is
///     1,024 texels (Read; about 4 cells of full detail); every other value is our choice beyond the game's value, a
///     whole number of cells at 256 texels a cell: 8 cells is 2,048 texels, 64 cells (the most, D3D12's largest 2D
///     texture side) 16,384. Pure.
/// </summary>
internal static class GroundDetail
{
    /// <summary>
    ///     The game's level-0 width in texels (Read, FO76-CLIPMAP-DRAW r2 2.1); equal to K1's
    ///     <c>TerrainClipmapFrame.GameLevel0Width</c> (pinned by <c>GroundDetailTests</c>).
    /// </summary>
    internal const int GameLevel0Width = 1024;

    /// <summary>
    ///     Texels of level 0 per cell of the row: W0 = cells x 256. The row's cells are the full-detail reach from the
    ///     camera, half the window's side, and a cell is 128 level-0 texels (4,096 units at 32 units a texel).
    /// </summary>
    internal const int TexelsPerCell = 256;

    private static readonly DetailValue[] ChoiceList =
    [
        DetailValue.Game,
        DetailValue.Of(8f),
        DetailValue.Of(16f),
        DetailValue.Of(32f),
        DetailValue.Of(64f)
    ];

    /// <summary>
    ///     The row's values in the card's order: As the game, then 8, 16, 32 and 64 cells. Each is one
    ///     <see cref="DetailRowSpec.GroundDetail" /> takes.
    /// </summary>
    internal static IReadOnlyList<DetailValue> Choices { get; } = Array.AsReadOnly(ChoiceList);

    /// <summary>The level-0 width in texels a Ground detail value draws.</summary>
    /// <param name="value">The value: <see cref="DetailValue.Game" /> or 8, 16, 32 or 64 cells.</param>
    /// <returns>1,024 for the game's width; otherwise the cells x 256 (2,048 to 16,384).</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The value is not one <see cref="DetailRowSpec.GroundDetail" /> takes (Unset, another word, another number).
    /// </exception>
    internal static int Level0Width(DetailValue value)
    {
        if (!DetailRowSpec.GroundDetail.Accepts(value))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value), value, "Ground detail is the game's width or 8, 16, 32 or 64 cells.");
        }

        return value.Kind == DetailValueKind.Game ? GameLevel0Width : (int)value.Number * TexelsPerCell;
    }

    /// <summary>
    ///     The level-0 width in texels the resolved values draw: the game's 1,024 where the row does not apply (every
    ///     game but Fallout 76, and every frame but a perspective one), else <see cref="Level0Width(DetailValue)" /> of
    ///     the resolved value.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The level-0 width in texels.</returns>
    internal static int Level0Width(ResolvedViewerDetail resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        return resolved.GroundDetail.Applies ? Level0Width(resolved.GroundDetail.Value) : GameLevel0Width;
    }

    /// <summary>The index of a value in <see cref="Choices" />: the card's selected item.</summary>
    /// <param name="value">The value.</param>
    /// <returns>0 for As the game, 1 to 4 for 8, 16, 32 and 64 cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="Choices" />.</exception>
    internal static int ChoiceIndex(DetailValue value)
    {
        for (var index = 0; index < Choices.Count; index++)
        {
            if (Choices[index] == value)
            {
                return index;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(value), value, "Not a Ground detail choice.");
    }
}
