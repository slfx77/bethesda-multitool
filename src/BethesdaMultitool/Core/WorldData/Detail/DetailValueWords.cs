using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The words of a View row value, one source for the store (the keys it writes and reads) and the receipt (the
///     fields it prints): low, best, game, never, or the number of cells with up to two decimals in the invariant
///     culture. Pure.
///     <para>
///         <see cref="ViewerDetailSettingsStore" /> writes and reads these words in <c>workflows.json</c>, and
///         <see cref="DetailReceipt" /> prints them as the <c>value</c> of <c>detail.drawDistance</c> and
///         <c>detail.lodDistance</c> (design PERF-P3B 4.1). They are a stored format: a word is never renamed, and a
///         later step appends its kind's word (step P11: <c>medium</c>, <c>high</c>).
///     </para>
/// </summary>
internal static class DetailValueWords
{
    /// <summary>The word of <see cref="DetailValueKind.GameLow" />.</summary>
    internal const string Low = "low";

    /// <summary>The word of <see cref="DetailValueKind.GameBest" />.</summary>
    internal const string Best = "best";

    /// <summary>The word of <see cref="DetailValueKind.Game" />.</summary>
    internal const string Game = "game";

    /// <summary>The word of <see cref="DetailValueKind.Never" />.</summary>
    internal const string Never = "never";

    /// <summary>The format of a number of cells: up to two decimals.</summary>
    internal const string CellsFormat = "0.##";

    /// <summary>The value's word, or its cells as <see cref="Cells" /> writes them.</summary>
    /// <param name="value">The value.</param>
    /// <returns><c>low</c>, <c>best</c>, <c>game</c>, <c>never</c>, or the cells (<c>40</c>, <c>39.06</c>).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is Unset (default).</exception>
    internal static string Text(DetailValue value)
    {
        return value.Kind == DetailValueKind.Number ? Cells(value.Number) : KindWord(value.Kind);
    }

    /// <summary>The word of a kind other than Number.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><c>low</c>, <c>best</c>, <c>game</c> or <c>never</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unset or Number.</exception>
    internal static string KindWord(DetailValueKind kind)
    {
        return kind switch
        {
            DetailValueKind.GameLow => Low,
            DetailValueKind.GameBest => Best,
            DetailValueKind.Game => Game,
            DetailValueKind.Never => Never,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind has no stored word.")
        };
    }

    /// <summary>A number of cells: <c>40</c>, <c>22.5</c>, <c>39.06</c>, invariant culture.</summary>
    /// <param name="cells">The number of cells.</param>
    /// <returns>The number with up to two decimals (<see cref="CellsFormat" />).</returns>
    internal static string Cells(float cells)
    {
        return cells.ToString(CellsFormat, CultureInfo.InvariantCulture);
    }
}
