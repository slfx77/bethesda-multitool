namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     What a distance row's value is (design PERF-P3A 4.1). Unset (zero) is never valid: the resolver, the store's
///     encoder and <see cref="ViewerDetailSettingsStore.SaveAsync" /> refuse it. GameLow and GameBest name a game's
///     preset file (best: Ultra; VeryHigh in Skyrim, Fallout 3 and New Vegas); Game is the game's one value where no
///     preset changes it. Members are only appended (step P11 appends GameMedium and GameHigh). Never stored as a
///     number: the store writes words.
/// </summary>
internal enum DetailValueKind
{
    /// <summary>No value: <c>default(DetailValue)</c>. Never valid.</summary>
    Unset,

    /// <summary>The game's value in its Low preset file.</summary>
    GameLow,

    /// <summary>The game's value in its best preset file (Ultra; VeryHigh in Skyrim, Fallout 3, New Vegas).</summary>
    GameBest,

    /// <summary>The game's one value, where no preset file changes it.</summary>
    Game,

    /// <summary>A number of cells (<see cref="DetailValue.Number" />).</summary>
    Number,

    /// <summary>Never: the row's limit is not used (LOD distance: full models out to the draw distance).</summary>
    Never
}

/// <summary>
///     A distance row's chosen value (design PERF-P3A 4.1). Built only through the members below, so
///     <see cref="DetailValue.Number" /> is 0 for every kind but <see cref="DetailValueKind.Number" />, and a Number is
///     finite and rounded to two decimals, as the store writes it. <c>default(DetailValue)</c> is
///     <see cref="DetailValueKind.Unset" />. Equality is the kind and the number.
/// </summary>
internal readonly record struct DetailValue
{
    private DetailValue(DetailValueKind kind, float number)
    {
        Kind = kind;
        Number = number;
    }

    /// <summary>The game's value in its Low preset file.</summary>
    public static DetailValue Low { get; } = new(DetailValueKind.GameLow, 0f);

    /// <summary>The game's value in its best preset file.</summary>
    public static DetailValue Best { get; } = new(DetailValueKind.GameBest, 0f);

    /// <summary>The game's one value.</summary>
    public static DetailValue Game { get; } = new(DetailValueKind.Game, 0f);

    /// <summary>Never (LOD distance: full models out to the draw distance).</summary>
    public static DetailValue Never { get; } = new(DetailValueKind.Never, 0f);

    /// <summary>What the value is.</summary>
    public DetailValueKind Kind { get; }

    /// <summary>Cells, for <see cref="DetailValueKind.Number" />; 0 otherwise.</summary>
    public float Number { get; }

    /// <summary>A number of cells, rounded to two decimals (39.0625 is held as 39.06).</summary>
    /// <param name="cells">The number of cells.</param>
    /// <returns>The value, of kind <see cref="DetailValueKind.Number" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells" /> is NaN or an infinity.</exception>
    public static DetailValue Of(float cells)
    {
        return float.IsFinite(cells)
            ? new DetailValue(DetailValueKind.Number, MathF.Round(cells, 2, MidpointRounding.AwayFromZero))
            : throw new ArgumentOutOfRangeException(nameof(cells), cells, "A row's number must be finite.");
    }
}

/// <summary>
///     Which values a distance row takes (design PERF-P3A 4.1). One instance per row; the store and the resolver both
///     ask it.
/// </summary>
internal sealed class DetailRowSpec
{
    private DetailRowSpec(DetailValueKind[] kinds, float minCells, float maxCells, float[]? numbers = null)
    {
        Kinds = Array.AsReadOnly(kinds);
        MinCells = minCells;
        MaxCells = maxCells;
        Numbers = numbers is null ? null : Array.AsReadOnly(numbers);
    }

    /// <summary>Draw distance: the game's Low or Best file value, or 1 to 200 cells.</summary>
    internal static DetailRowSpec DrawDistance { get; } =
        new([DetailValueKind.GameLow, DetailValueKind.GameBest, DetailValueKind.Number],
            RenderDistanceScale.MinCells, RenderDistanceScale.MaxCells);

    /// <summary>
    ///     LOD distance: the game's value, 1 to 200 cells, or Never (full models out to the draw distance).
    /// </summary>
    internal static DetailRowSpec LodDistance { get; } =
        new([DetailValueKind.Game, DetailValueKind.Number, DetailValueKind.Never],
            RenderDistanceScale.MinCells, RenderDistanceScale.MaxCells);

    /// <summary>
    ///     Ground detail (Fallout 76; FO76-CLIPMAP-DRAW r2 5.6, 7.2): the game's width (about 4 cells of full detail,
    ///     Read), or 8, 16, 32 or 64 cells of full detail (level 0 of 2,048 to 16,384 texels, our choice beyond the
    ///     game's value). Only those four numbers: a level 0 is a power of two texels wide.
    /// </summary>
    internal static DetailRowSpec GroundDetail { get; } =
        new([DetailValueKind.Game, DetailValueKind.Number], 8f, 64f, [8f, 16f, 32f, 64f]);

    /// <summary>The kinds the row takes, in the order the store's warning lists their words.</summary>
    internal IReadOnlyList<DetailValueKind> Kinds { get; }

    /// <summary>
    ///     The smallest number of cells the row takes (<see cref="RenderDistanceScale.MinCells" /> for the distance
    ///     rows; 8 for Ground detail).
    /// </summary>
    internal float MinCells { get; }

    /// <summary>
    ///     The largest number of cells the row takes (<see cref="RenderDistanceScale.MaxCells" /> for the distance
    ///     rows; 64 for Ground detail).
    /// </summary>
    internal float MaxCells { get; }

    /// <summary>
    ///     The exact numbers of cells the row takes, in ascending order, all inside [<see cref="MinCells" />,
    ///     <see cref="MaxCells" />]; null when every number in that range is taken (the distance rows).
    /// </summary>
    internal IReadOnlyList<float>? Numbers { get; }

    /// <summary>
    ///     True when the value's kind is one of <see cref="Kinds" /> and, for a Number, the number lies in
    ///     [<see cref="MinCells" />, <see cref="MaxCells" />] and, where the row has <see cref="Numbers" />, is one of
    ///     them. <c>default(DetailValue)</c> (Unset) is never accepted.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether the row takes the value.</returns>
    internal bool Accepts(DetailValue value)
    {
        if (!Kinds.Contains(value.Kind))
        {
            return false;
        }

        if (value.Kind != DetailValueKind.Number)
        {
            return true;
        }

        return value.Number >= MinCells && value.Number <= MaxCells &&
               (Numbers is null || Numbers.Contains(value.Number));
    }
}
