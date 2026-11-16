using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>Where a resolved value came from (design PERF-SECTION 3.3). Members are only appended.</summary>
internal enum DetailSource
{
    /// <summary>
    ///     The active preset's value (Faithful's where the row does not apply): the row is not changed from the preset,
    ///     or the mode is a preset's and ignores the saved file.
    /// </summary>
    Default,

    /// <summary>A row changed from the preset: the saved value differs from the active preset's value.</summary>
    Saved
}

/// <summary>
///     One resolved row (design PERF-SECTION 3.1).
/// </summary>
/// <typeparam name="T">The row's value type.</typeparam>
/// <param name="Value">The value the renderer uses. Where <paramref name="Applies" /> is false it is the default.</param>
/// <param name="Source">Where <paramref name="Value" /> came from.</param>
/// <param name="Applies">False where the game has no such feature: then nothing reads the value.</param>
/// <param name="GameRead">
///     True where the row applies and its default, Faithful's value, is the game's own value as read from its
///     executable; false where Faithful's value is BMT's choice or the row does not apply. Independent of the preset: it
///     tells whether the game's value is known, never whether <paramref name="Value" /> equals it
///     (<see cref="ViewerDetailPresets.UnlikeTheGame(ResolvedViewerDetail)" /> does).
/// </param>
internal sealed record ResolvedDetailValue<T>(T Value, DetailSource Source, bool Applies, bool GameRead);

/// <summary>
///     The resolved Performance values for one game and one detail mode (design PERF-SECTION 3.1), built only by
///     <see cref="ViewerDetailResolver" />. Each row is an init property, so a later step adds its row as a new
///     property without changing these.
/// </summary>
internal sealed record ResolvedViewerDetail
{
    /// <summary>The game the values were resolved for.</summary>
    public required BethesdaGame Game { get; init; }

    /// <summary>The mode the values were resolved with.</summary>
    public required DetailMode Mode { get; init; }

    /// <summary>
    ///     The preset the values were resolved from: the saved settings' preset under <see cref="DetailMode.Saved" />,
    ///     Faithful under <see cref="DetailMode.Defaults" />, else the mode's own preset.
    /// </summary>
    public required DetailPreset Preset { get; init; }

    /// <summary>
    ///     Merged models: applies to Fallout 4 alone (<c>WorldRenderCache.UseCombinedObjects</c> is read for Fallout 4
    ///     only). Its Faithful value is the game's (bUseCombinedObjects, FO4-PRECOMBINE H5).
    /// </summary>
    public required ResolvedDetailValue<bool> MergedModels { get; init; }

    /// <summary>
    ///     Draw distance (design PERF-P3A 4.6): the chosen value (a game word or cells). Applies in Morrowind to
    ///     Starfield under a perspective view (<see cref="ViewerDetailResolver.ViewRowsApply" />); game units come from
    ///     <see cref="DetailDistances.For" />.
    /// </summary>
    public required ResolvedDetailValue<DetailValue> DrawDistance { get; init; }

    /// <summary>LOD distance: the chosen value, as <see cref="DrawDistance" />.</summary>
    public required ResolvedDetailValue<DetailValue> LodDistance { get; init; }

    /// <summary>
    ///     Cell LODs: applies where <see cref="GameDetailValues.DrawsGameFarModels" /> (no game in step P3a) under a
    ///     perspective view.
    /// </summary>
    public required ResolvedDetailValue<bool> CellLods { get; init; }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW r2 7.2): applies to Fallout 76 alone under a perspective view
    ///     (<see cref="ViewerDetailResolver.GroundDetailApplies" />). Its Faithful value is the game's level-0 width of
    ///     1,024 texels (Read), so its GameRead is true wherever it applies.
    /// </summary>
    public required ResolvedDetailValue<DetailValue> GroundDetail { get; init; }
}
