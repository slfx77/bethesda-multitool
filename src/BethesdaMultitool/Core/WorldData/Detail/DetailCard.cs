using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The world a 3D view has open, for the Performance card's numbers and status line (design PERF-P3B 4.7): its
///     game, its cell size, and the farthest distance the view draws (game units). MaxDrawnUnits is the view's clamp
///     (WorldView3DControl.MaxRenderDistance), not a memory limit: the view's memory policy may draw less, and the 3D
///     view says so itself.
/// </summary>
/// <param name="Game">The open world's game.</param>
/// <param name="CellSize">The open world's exterior cell size in game units (8,192 in Morrowind).</param>
/// <param name="MaxDrawnUnits">The view's clamp in game units (800,000).</param>
internal sealed record DetailWorld(BethesdaGame Game, float CellSize, float MaxDrawnUnits);

/// <summary>A distance row's choice in its list on the Performance card (design PERF-P3B 4.8). Only appended.</summary>
internal enum DetailChoice
{
    /// <summary>No choice: <c>default(DetailChoice)</c>. Never valid.</summary>
    Unset,

    /// <summary>Draw distance: the game's best preset file (<see cref="DetailValue.Best" />).</summary>
    GameBest,

    /// <summary>Draw distance: the game's Low preset file (<see cref="DetailValue.Low" />).</summary>
    GameLow,

    /// <summary>LOD distance: the game's value (<see cref="DetailValue.Game" />).</summary>
    Game,

    /// <summary>Either row: a number of cells (<see cref="DetailValue.Of" />).</summary>
    Custom,

    /// <summary>LOD distance: Never (<see cref="DetailValue.Never" />), full models to the draw distance.</summary>
    Never
}

/// <summary>
///     The grey word after a distance row on the Performance card (design PERF-P3B 4.8 rules; first match wins).
///     <see cref="None" /> shows nothing.
/// </summary>
internal enum DetailRowWord
{
    /// <summary>No word.</summary>
    None,

    /// <summary>"Not drawn": the draw distance changes nothing on screen (R &lt; D and no far models).</summary>
    NotDrawn,

    /// <summary>"Changed": the row differs from its preset.</summary>
    Changed,

    /// <summary>"Full models": the game's read value, where the game draws stand-ins and the app full models.</summary>
    FullModels,

    /// <summary>"Our choice": the app's value.</summary>
    OurChoice,

    /// <summary>"Game value": the game's number, whose use is not read.</summary>
    GameValue
}

/// <summary>What one distance row of the Performance card shows (design PERF-P3B 4.8).</summary>
internal sealed record DetailCardRow
{
    /// <summary>
    ///     <see cref="ViewerDetailPresets.DrawDistanceRow" /> or <see cref="ViewerDetailPresets.LodDistanceRow" />.
    /// </summary>
    public required string Row { get; init; }

    /// <summary>The saved value's choice in the row's list (<see cref="DetailCard.Choices" />).</summary>
    public required DetailChoice Choice { get; init; }

    /// <summary>
    ///     The row's number in cells of the open world, or the Custom number with no world open; null with no world
    ///     (unless Custom), in a world the View rows do not apply to, and for Never.
    /// </summary>
    public required float? Cells { get; init; }

    /// <summary>The grey word after the row.</summary>
    public required DetailRowWord Word { get; init; }

    /// <summary>
    ///     The row's distance passes the farthest the open world's view draws (<see cref="DetailWorld.MaxDrawnUnits" />,
    ///     the view's clamp, never a memory limit).
    /// </summary>
    public required bool PastViewLimit { get; init; }
}

/// <summary>
///     The number on the line under a View row's slider (<see cref="DetailCard.Amount" />; owner, review page,
///     December 8: whole cells). A game's own draw distance is written in game units, not cells, so it is shown as
///     the nearest whole cell with the game's units beside it ("About 31 cells, the game's 125,000 units" for New
///     Vegas's fBlockLoadDistance), while the view still draws the game's exact distance.
/// </summary>
/// <param name="Cells">
///     The cells to show: whole for a whole number and for a game's value (rounded half away from zero); a Custom
///     number with decimals as it is.
/// </param>
/// <param name="GameUnits">
///     The game's own value in game units when the row's number is a game's file value that is not a whole number of
///     cells; null otherwise.
/// </param>
internal sealed record DetailRowAmount(float Cells, float? GameUnits);

/// <summary>
///     The Performance card's choices, words and lines (design PERF-P3B 4.7, 4.8), from Core types only, so the card's
///     logic runs headless. The WinUI controls stay in PerformanceSettingsCard. The card shows the saved settings and
///     the distances they request; it never reads the distance a 3D view draws.
/// </summary>
internal static class DetailCard
{
    private const string ChangedOneKey = "Performance_ChangedOne";
    private const string ChangedManyKey = "Performance_ChangedMany";
    private const string StatusViewLiveKey = "Performance_StatusViewLive";
    private const string StatusViewNoChangeKey = "Performance_StatusViewNoChange";
    private const string NumbersForKey = "Performance_NumbersFor";
    private const string NumbersNoneKey = "Performance_NumbersNone";
    private const string NumbersNoRowsKey = "Performance_NumbersNoRows";
    private const string HelpNeverKey = "Performance_HelpNever";
    private const string ViewStopsKey = "Performance_ViewStops";

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    private static readonly string[] CardRowNames =
    [
        ViewerDetailPresets.MergedModelsRow,
        ViewerDetailPresets.DrawDistanceRow,
        ViewerDetailPresets.LodDistanceRow,
        ViewerDetailPresets.GroundDetailRow
    ];

    private static readonly DetailChoice[] DrawDistanceChoiceList =
    [
        DetailChoice.GameBest,
        DetailChoice.GameLow,
        DetailChoice.Custom
    ];

    private static readonly DetailChoice[] LodDistanceChoiceList =
    [
        DetailChoice.Game,
        DetailChoice.Custom,
        DetailChoice.Never
    ];

    private static readonly IReadOnlyList<DetailChoice> DrawDistanceChoices = Array.AsReadOnly(DrawDistanceChoiceList);
    private static readonly IReadOnlyList<DetailChoice> LodDistanceChoices = Array.AsReadOnly(LodDistanceChoiceList);

    /// <summary>
    ///     The rows the card shows, in row order: MergedModels, DrawDistance, LodDistance, GroundDetail
    ///     (FO76-CLIPMAP-DRAW addendum C2).
    /// </summary>
    internal static IReadOnlyList<string> CardRows { get; } = Array.AsReadOnly(CardRowNames);

    /// <summary>
    ///     The changed line's count: the rows of <see cref="ViewerDetailPresets.ChangedRows(ViewerDetailSettings)" />
    ///     that the card shows (<see cref="CardRows" />), applying or not; Cell LODs has no row and is not counted.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <returns>0 to 4.</returns>
    internal static int ChangedRowCount(ViewerDetailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ViewerDetailPresets.ChangedRows(settings)
            .Count(row => CardRowNames.Contains(row, StringComparer.Ordinal));
    }

    /// <summary>
    ///     The changed line's catalog key: null when no row is changed, Performance_ChangedOne for 1, else
    ///     Performance_ChangedMany. The count is <see cref="ChangedRowCount" />: the rows of
    ///     <see cref="ViewerDetailPresets.ChangedRows(ViewerDetailSettings)" /> that the card shows
    ///     (<see cref="CardRows" />: MergedModels, DrawDistance, LodDistance, GroundDetail), applying or not; Cell LODs
    ///     has no row and is not counted.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <returns>The key, or null.</returns>
    internal static string? ChangedLineKey(ViewerDetailSettings settings)
    {
        return ChangedRowCount(settings) switch
        {
            0 => null,
            1 => ChangedOneKey,
            _ => ChangedManyKey
        };
    }

    /// <summary>Performance_PresetNameFaithful, ...Performance, ...Quality.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The catalog key of the preset's name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="preset" /> is not a member of <see cref="DetailPreset" />.
    /// </exception>
    internal static string PresetNameKey(DetailPreset preset)
    {
        return preset switch
        {
            DetailPreset.Faithful => "Performance_PresetNameFaithful",
            DetailPreset.Performance => "Performance_PresetNamePerformance",
            DetailPreset.Quality => "Performance_PresetNameQuality",
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown detail preset.")
        };
    }

    /// <summary>
    ///     The status line after a save from the card: no status with no world open;
    ///     Performance_StatusViewLive when full detail R or an applying Merged models value differs between the two
    ///     settings for the open world (resolved Saved, Perspective, no environment: no row reads it, P3A 4.6 rule 7);
    ///     Performance_StatusViewNoChange otherwise. R is the distance the view requests: DetailDistances.For's full
    ///     detail, clamped as the view's funnel clamps it, to one cell and <see cref="DetailWorld.MaxDrawnUnits" />,
    ///     so a change past the view's limit changes nothing; a world the View rows do not apply to keeps its default
    ///     either way. R is the requested distance; the view's memory policy may hold the drawn distance shorter, which
    ///     the 3D view says. Performance_StatusViewLive also when an applying Ground detail value differs (Fallout 76;
    ///     FO76-CLIPMAP-DRAW addendum C2): the requested width, which the view's ground memory step may hold narrower.
    /// </summary>
    /// <param name="before">The settings before the save.</param>
    /// <param name="after">The settings the save stores.</param>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The status line's catalog key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The world's cell size is not finite and above zero, or its MaxDrawnUnits is not finite or below one cell; or
    ///     a preset is not a member of <see cref="DetailPreset" />.
    /// </exception>
    /// <exception cref="ArgumentException">A View row's value is not one its row takes.</exception>
    internal static string? StatusKey(ViewerDetailSettings before, ViewerDetailSettings after, DetailWorld? world)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (world is null)
        {
            return null;
        }

        if (!float.IsFinite(world.CellSize) || world.CellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(world), world.CellSize,
                "The cell size must be finite and above zero.");
        }

        var minimumUnits = RenderDistanceScale.MinCells * world.CellSize;
        if (!float.IsFinite(world.MaxDrawnUnits) || world.MaxDrawnUnits < minimumUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(world), world.MaxDrawnUnits,
                "The view's limit must be finite and at least one cell.");
        }

        var was = Resolve(before, world.Game);
        var now = Resolve(after, world.Game);
        if (now.MergedModels.Applies && was.MergedModels.Value != now.MergedModels.Value)
        {
            return StatusViewLiveKey;
        }

        if (now.GroundDetail.Applies && was.GroundDetail.Value != now.GroundDetail.Value)
        {
            return StatusViewLiveKey;
        }

        return Nullable.Equals(RequestedUnits(was, world, minimumUnits), RequestedUnits(now, world, minimumUnits))
            ? StatusViewNoChangeKey
            : StatusViewLiveKey;
    }

    /// <summary>
    ///     The View group's numbers line (addendum of November 15, S4-1; the line names no game, since Core has no
    ///     game display-name source): Performance_NumbersNone with no world open; Performance_NumbersNoRows for a world
    ///     the View rows do not apply to (<see cref="ViewerDetailResolver.ViewRowsApply" /> under Perspective false: a
    ///     classic game, Unknown); else Performance_NumbersFor.
    /// </summary>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The line's catalog key.</returns>
    internal static string NumbersKey(DetailWorld? world)
    {
        if (world is null)
        {
            return NumbersNoneKey;
        }

        return ViewerDetailResolver.ViewRowsApply(world.Game, DetailView.Perspective)
            ? NumbersForKey
            : NumbersNoRowsKey;
    }

    /// <summary>
    ///     A distance row's list, in order: Draw distance GameBest, GameLow, Custom; LOD distance Game, Custom, Never.
    ///     The card's ComboBox items stand in this order.
    /// </summary>
    /// <param name="row">
    ///     <see cref="ViewerDetailPresets.DrawDistanceRow" /> or <see cref="ViewerDetailPresets.LodDistanceRow" />.
    /// </param>
    /// <returns>The row's choices.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="row" /> is not one of the two distance rows.
    /// </exception>
    internal static IReadOnlyList<DetailChoice> Choices(string row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row switch
        {
            ViewerDetailPresets.DrawDistanceRow => DrawDistanceChoices,
            ViewerDetailPresets.LodDistanceRow => LodDistanceChoices,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row,
                "The card's distance rows are DrawDistance and LodDistance.")
        };
    }

    /// <summary>
    ///     A value's choice: Low to GameLow, Best to GameBest, Game to Game, Never to Never, a Number to Custom.
    /// </summary>
    /// <param name="value">The row's value.</param>
    /// <returns>The choice.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is Unset.</exception>
    internal static DetailChoice ChoiceOf(DetailValue value)
    {
        return value.Kind switch
        {
            DetailValueKind.GameLow => DetailChoice.GameLow,
            DetailValueKind.GameBest => DetailChoice.GameBest,
            DetailValueKind.Game => DetailChoice.Game,
            DetailValueKind.Never => DetailChoice.Never,
            DetailValueKind.Number => DetailChoice.Custom,
            _ => throw new ArgumentOutOfRangeException(nameof(value), value.Kind, "A row's value is never Unset.")
        };
    }

    /// <summary>
    ///     The value of a choice: GameBest Best, GameLow Low, Game Game, Never Never; Custom is
    ///     <see cref="DetailValue.Of" /> of <paramref name="cells" /> rounded to whole cells (half away from zero) and
    ///     clamped to 1 to 200 cells (<see cref="RenderDistanceScale" />), so the store takes it and a Custom saved
    ///     from the card is whole cells (owner, review page, December 8; Page Up and Page Down step in whole cells too,
    ///     <see cref="WindowDetailView.PageStep" />): Custom picked from New Vegas's 30.52 cells starts at 31.
    ///     <paramref name="cells" /> is read for Custom only.
    /// </summary>
    /// <param name="choice">The choice.</param>
    /// <param name="cells">The number of cells, for Custom.</param>
    /// <returns>The row's value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="choice" /> is Unset or not a member; or Custom with <paramref name="cells" /> not finite.
    /// </exception>
    internal static DetailValue ValueOf(DetailChoice choice, double cells)
    {
        return choice switch
        {
            DetailChoice.GameBest => DetailValue.Best,
            DetailChoice.GameLow => DetailValue.Low,
            DetailChoice.Game => DetailValue.Game,
            DetailChoice.Never => DetailValue.Never,
            DetailChoice.Custom when double.IsFinite(cells) => DetailValue.Of((float)Math.Clamp(
                Math.Round(cells, MidpointRounding.AwayFromZero), RenderDistanceScale.MinCells,
                RenderDistanceScale.MaxCells)),
            DetailChoice.Custom => throw new ArgumentOutOfRangeException(nameof(cells), cells,
                "A custom number of cells must be finite."),
            _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "Not a distance row's choice.")
        };
    }

    /// <summary>
    ///     The Draw distance row (design PERF-P3B 4.8). With a world the View rows apply to: Cells is D / CellSize;
    ///     the word, first match: Not drawn (R &lt; D and no far models), Changed (a saved row), Our choice (a number,
    ///     or a game word with no game value: Morrowind, Starfield), Full models (a Read value and R &gt;= D:
    ///     Fallout 4), Game value (an Inferred or ValueOnly value), else None; PastViewLimit when D passes
    ///     <see cref="DetailWorld.MaxDrawnUnits" />. In a world the rows do not apply to: Cells only for Custom (its
    ///     own number), Word None. With no world: Cells only for Custom, Word Changed for a changed row, else None.
    ///     The settings are resolved as
    ///     the 3D view resolves them (Saved, Perspective, no environment); the distance a memory limit lets the view
    ///     draw is never read.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The world's cell size is not finite and above zero, or its MaxDrawnUnits is not finite or below one cell.
    /// </exception>
    internal static DetailCardRow DrawDistance(ViewerDetailSettings settings, DetailWorld? world)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var choice = ChoiceOf(settings.DrawDistance);
        if (world is null)
        {
            return RowWithoutWorld(settings, ViewerDetailPresets.DrawDistanceRow, settings.DrawDistance, choice);
        }

        RequireUsableWorld(world);
        var resolved = Resolve(settings, world.Game);
        if (DetailDistances.For(resolved, world.CellSize) is not { } distances)
        {
            return RowWithoutNumbers(ViewerDetailPresets.DrawDistanceRow, settings.DrawDistance, choice);
        }

        return new DetailCardRow
        {
            Row = ViewerDetailPresets.DrawDistanceRow,
            Choice = choice,
            Cells = distances.DrawDistanceUnits / world.CellSize,
            Word = DrawDistanceWord(resolved, distances),
            PastViewLimit = distances.DrawDistanceUnits > world.MaxDrawnUnits
        };
    }

    /// <summary>
    ///     The LOD distance row (design PERF-P3B 4.8). With a world the View rows apply to: Cells is L / CellSize
    ///     (<see cref="DetailDistances.LodDistanceUnits" />), null for Never; the word Changed for a saved row, None
    ///     for Never, else Our choice (Game is ours: 16 cells, or D where the game has no draw distance value);
    ///     PastViewLimit when L passes <see cref="DetailWorld.MaxDrawnUnits" /> (never for Never). Otherwise as
    ///     <see cref="DrawDistance" />.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="DrawDistance" />.</exception>
    internal static DetailCardRow LodDistance(ViewerDetailSettings settings, DetailWorld? world)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var choice = ChoiceOf(settings.LodDistance);
        if (world is null)
        {
            return RowWithoutWorld(settings, ViewerDetailPresets.LodDistanceRow, settings.LodDistance, choice);
        }

        RequireUsableWorld(world);
        var resolved = Resolve(settings, world.Game);
        if (DetailDistances.For(resolved, world.CellSize) is not { } distances)
        {
            return RowWithoutNumbers(ViewerDetailPresets.LodDistanceRow, settings.LodDistance, choice);
        }

        var lodDistance = resolved.LodDistance;
        DetailRowWord word;
        if (lodDistance.Source == DetailSource.Saved)
        {
            word = DetailRowWord.Changed;
        }
        else
        {
            word = lodDistance.Value.Kind == DetailValueKind.Never ? DetailRowWord.None : DetailRowWord.OurChoice;
        }

        return new DetailCardRow
        {
            Row = ViewerDetailPresets.LodDistanceRow,
            Choice = choice,
            Cells = distances.LodDistanceUnits / world.CellSize,
            Word = word,
            PastViewLimit = distances.LodDistanceUnits > world.MaxDrawnUnits
        };
    }

    /// <summary>
    ///     The word's catalog key: Performance_LabelNotDrawn, ...Changed, ...FullModels, ...Ours, ...GameValue; null for
    ///     None.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The key, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="word" /> is not a member.</exception>
    internal static string? WordKey(DetailRowWord word)
    {
        return word switch
        {
            DetailRowWord.None => null,
            DetailRowWord.NotDrawn => "Performance_LabelNotDrawn",
            DetailRowWord.Changed => "Performance_LabelChanged",
            DetailRowWord.FullModels => "Performance_LabelFullModels",
            DetailRowWord.OurChoice => "Performance_LabelOurs",
            DetailRowWord.GameValue => "Performance_LabelGameValue",
            _ => throw new ArgumentOutOfRangeException(nameof(word), word, "Unknown row word.")
        };
    }

    /// <summary>
    ///     The help text's catalog key for Narrator (design PERF-P3B 5.4), formatted with the row's number as the line
    ///     under its slider shows it (<see cref="Amount" />: "16 cells", or "About 31 cells, the game's 125,000
    ///     units"): Performance_HelpNever for the Never choice; null for a row with no number (not Custom, with no
    ///     world open or in a world the rows do not apply to); else by the word (Performance_HelpNotDrawn, ...Changed,
    ///     ...FullModels, ...Ours, ...GameValue). None with a number (Custom in a world the rows do not apply to) gives
    ///     null: no "as the game" text exists.
    /// </summary>
    /// <param name="row">The row (<see cref="Choices" /> names its choices).</param>
    /// <param name="choice">The row's choice.</param>
    /// <param name="word">The row's word.</param>
    /// <param name="cells">The row's cells, or null.</param>
    /// <returns>The key, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="row" /> is not a distance row, <paramref name="choice" /> is not one of its choices, or
    ///     <paramref name="word" /> is not a member.
    /// </exception>
    internal static string? HelpKey(string row, DetailChoice choice, DetailRowWord word, float? cells)
    {
        if (!Choices(row).Contains(choice))
        {
            throw new ArgumentOutOfRangeException(nameof(choice), choice, "Not one of the row's choices.");
        }

        if (choice == DetailChoice.Never)
        {
            return HelpNeverKey;
        }

        if (cells is null)
        {
            return null;
        }

        return word switch
        {
            DetailRowWord.None => null,
            DetailRowWord.NotDrawn => "Performance_HelpNotDrawn",
            DetailRowWord.Changed => "Performance_HelpChanged",
            DetailRowWord.FullModels => "Performance_HelpFullModels",
            DetailRowWord.OurChoice => "Performance_HelpOurs",
            DetailRowWord.GameValue => "Performance_HelpGameValue",
            _ => throw new ArgumentOutOfRangeException(nameof(word), word, "Unknown row word.")
        };
    }

    /// <summary>
    ///     Performance_ViewStops ("The view stops at about {0} cells ({1} units).", which the card formats with
    ///     <see cref="SliderMaximum" />, the sliders' whole right end, and MaxDrawnUnits) when either row has
    ///     <see cref="DetailCardRow.PastViewLimit" />, else null. The limit is the view's clamp, never a memory limit
    ///     (addendum of November 15, S4-3).
    /// </summary>
    /// <param name="drawDistance">The Draw distance row.</param>
    /// <param name="lodDistance">The LOD distance row.</param>
    /// <returns>The key, or null.</returns>
    internal static string? ViewLimitKey(DetailCardRow drawDistance, DetailCardRow lodDistance)
    {
        ArgumentNullException.ThrowIfNull(drawDistance);
        ArgumentNullException.ThrowIfNull(lodDistance);
        return drawDistance.PastViewLimit || lodDistance.PastViewLimit ? ViewStopsKey : null;
    }

    /// <summary>
    ///     The number on the line under a View row's slider (owner, review page, December 8: whole cells), or null when
    ///     the row has none (<see cref="DetailCardRow.Cells" /> null). A number that shows as whole cells is shown
    ///     whole. A game's own file value that is not a whole number of cells (Game best or Game low in a world with
    ///     <see cref="GameDetailValues.DrawDistance" />: Fallout 3 and New Vegas fBlockLoadDistance 125,000 units,
    ///     30.52 cells; Skyrim, Fallout 4 and Fallout 76 fBlockMaximumDistance 75,000 to 250,000 units) is shown as the
    ///     nearest whole cell with the game's units, which the view draws exactly. Any other number is shown as it is:
    ///     a Custom value with decimals can only be one saved before the card and Page Up and Page Down saved whole
    ///     cells (owner, review page, December 8), and the view draws it as saved.
    /// </summary>
    /// <param name="row">The row (<see cref="DrawDistance" /> or <see cref="LodDistance" />).</param>
    /// <param name="world">The open world the row was made for, or null.</param>
    /// <returns>The number to show, or null.</returns>
    internal static DetailRowAmount? Amount(DetailCardRow row, DetailWorld? world)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Cells is not { } cells)
        {
            return null;
        }

        var whole = MathF.Round(cells, MidpointRounding.AwayFromZero);
        if (MathF.Round(cells, 2, MidpointRounding.AwayFromZero).Equals(whole))
        {
            return new DetailRowAmount(whole, null);
        }

        var level = row.Choice switch
        {
            DetailChoice.GameBest => DetailValueKind.GameBest,
            DetailChoice.GameLow => DetailValueKind.GameLow,
            _ => DetailValueKind.Unset
        };
        if (world is null || level == DetailValueKind.Unset ||
            GameDetailValues.DrawDistance(world.Game, level) is not { } gameValue)
        {
            return new DetailRowAmount(cells, null);
        }

        return new DetailRowAmount(whole, gameValue.Units);
    }

    /// <summary>
    ///     The right end of a View row's slider in whole cells (owner, review page, December 8): the view's limit
    ///     (<see cref="DetailWorld.MaxDrawnUnits" />) in cells, rounded down so the last whole step stays inside it
    ///     (195 cells of 4,096 units, 97 of Morrowind's 8,192), within 1 to 200 cells
    ///     (<see cref="RenderDistanceScale" />); 200 with no world open.
    /// </summary>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The slider's maximum, a whole number of cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The world's cell size is not finite and above zero, or its MaxDrawnUnits is not finite or below one cell.
    /// </exception>
    internal static double SliderMaximum(DetailWorld? world)
    {
        if (world is null)
        {
            return RenderDistanceScale.MaxCells;
        }

        RequireUsableWorld(world);
        return Math.Clamp(Math.Floor((double)world.MaxDrawnUnits / world.CellSize), RenderDistanceScale.MinCells,
            RenderDistanceScale.MaxCells);
    }

    /// <summary>
    ///     The Ground detail row's grey word (FO76-CLIPMAP-DRAW addendum C2; its catalog key is <see cref="WordKey" />'s).
    ///     With a Fallout 76 world open: Changed for a saved row (it differs from its preset), Our choice for a value
    ///     above the game's width (design 7.2's "Our choice beyond the game's value": Quality's 64 cells), None at the
    ///     game's width. In a world the row does not apply to (every game but Fallout 76): None. With no world open:
    ///     Changed for a changed row, else None, as the distance rows. The row has no number and no view limit.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    /// <param name="world">The open world for this document, or null.</param>
    /// <returns>The word.</returns>
    internal static DetailRowWord GroundDetailWord(ViewerDetailSettings settings, DetailWorld? world)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (world is null)
        {
            return ViewerDetailPresets.ChangedRows(settings).Contains(ViewerDetailPresets.GroundDetailRow,
                StringComparer.Ordinal)
                ? DetailRowWord.Changed
                : DetailRowWord.None;
        }

        var groundDetail = Resolve(settings, world.Game).GroundDetail;
        if (!groundDetail.Applies)
        {
            return DetailRowWord.None;
        }

        if (groundDetail.Source == DetailSource.Saved)
        {
            return DetailRowWord.Changed;
        }

        return groundDetail.Value.Kind == DetailValueKind.Game ? DetailRowWord.None : DetailRowWord.OurChoice;
    }

    /// <summary>The Draw distance word, first match (design PERF-P3B 4.8 rules 1 to 6).</summary>
    private static DetailRowWord DrawDistanceWord(ResolvedViewerDetail resolved, DetailDistances distances)
    {
        if (!distances.DrawDistanceShown)
        {
            return DetailRowWord.NotDrawn;
        }

        var drawDistance = resolved.DrawDistance;
        if (drawDistance.Source == DetailSource.Saved)
        {
            return DetailRowWord.Changed;
        }

        var value = drawDistance.Value;
        if (value.Kind == DetailValueKind.Number ||
            GameDetailValues.DrawDistance(resolved.Game, value.Kind) is not { } gameValue)
        {
            return DetailRowWord.OurChoice;
        }

        return gameValue.Label switch
        {
            GameValueLabel.Read when distances.FullDetailUnits >= distances.DrawDistanceUnits =>
                DetailRowWord.FullModels,
            GameValueLabel.Inferred or GameValueLabel.ValueOnly => DetailRowWord.GameValue,
            _ => DetailRowWord.None
        };
    }

    /// <summary>
    ///     A row with no world open: Cells only for Custom; Changed when the settings' row differs from its preset's.
    /// </summary>
    private static DetailCardRow RowWithoutWorld(
        ViewerDetailSettings settings, string row, DetailValue value, DetailChoice choice)
    {
        return new DetailCardRow
        {
            Row = row,
            Choice = choice,
            Cells = choice == DetailChoice.Custom ? value.Number : null,
            Word = ViewerDetailPresets.ChangedRows(settings).Contains(row, StringComparer.Ordinal)
                ? DetailRowWord.Changed
                : DetailRowWord.None,
            PastViewLimit = false
        };
    }

    /// <summary>
    ///     A row in a world the View rows do not apply to: no word, and no number but a Custom row's own (as with no
    ///     world open), so its number box keeps the saved value (fix pass of November 15, B3).
    /// </summary>
    private static DetailCardRow RowWithoutNumbers(string row, DetailValue value, DetailChoice choice)
    {
        return new DetailCardRow
        {
            Row = row,
            Choice = choice,
            Cells = choice == DetailChoice.Custom ? value.Number : null,
            Word = DetailRowWord.None,
            PastViewLimit = false
        };
    }

    /// <summary>
    ///     The checks of <see cref="StatusKey" /> on a world: a usable cell size and a limit of at least one cell.
    /// </summary>
    private static void RequireUsableWorld(DetailWorld world)
    {
        if (!float.IsFinite(world.CellSize) || world.CellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(world), world.CellSize,
                "The cell size must be finite and above zero.");
        }

        if (!float.IsFinite(world.MaxDrawnUnits) || world.MaxDrawnUnits < RenderDistanceScale.MinCells * world.CellSize)
        {
            throw new ArgumentOutOfRangeException(nameof(world), world.MaxDrawnUnits,
                "The view's limit must be finite and at least one cell.");
        }
    }

    /// <summary>The settings resolved for the 3D view's frame: Saved, Perspective, no environment.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, DetailMode.Saved, game, NoEnvironment, DetailView.Perspective);
    }

    /// <summary>
    ///     Full detail R as the view's funnel requests it, clamped to [one cell, the view's limit]; null where the View
    ///     rows do not apply (the view keeps its default, the same for both settings).
    /// </summary>
    private static float? RequestedUnits(ResolvedViewerDetail resolved, DetailWorld world, float minimumUnits)
    {
        return DetailDistances.For(resolved, world.CellSize) is { } distances
            ? Math.Clamp(distances.FullDetailUnits, minimumUnits, world.MaxDrawnUnits)
            : null;
    }
}
