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
}
