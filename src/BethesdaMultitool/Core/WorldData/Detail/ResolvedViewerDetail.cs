using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>Where a resolved value came from (design PERF-SECTION 3.3). Members are only appended.</summary>
internal enum DetailSource
{
    /// <summary>The row's default: nothing saved differs from it, the mode is Defaults, or the row does not apply.</summary>
    Default,

    /// <summary>A saved value that differs from the default.</summary>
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
///     True where the row applies and its default is the game's own value as read from its executable; false where the
///     default is BMT's choice or the row does not apply.
/// </param>
internal sealed record ResolvedDetailValue<T>(T Value, DetailSource Source, bool Applies, bool GameRead);

/// <summary>
///     The resolved Performance values for one game and one detail mode (design PERF-SECTION 3.1), built only by
///     <see cref="ViewerDetailResolver.Resolve" />. Each row is an init property, so a later step adds its row as a new
///     property without changing these.
/// </summary>
internal sealed record ResolvedViewerDetail
{
    /// <summary>The game the values were resolved for.</summary>
    public required BethesdaGame Game { get; init; }

    /// <summary>The mode the values were resolved with.</summary>
    public required DetailMode Mode { get; init; }

    /// <summary>
    ///     Merged models: applies to Fallout 4 alone (<c>WorldRenderCache.UseCombinedObjects</c> is read for Fallout 4
    ///     only). Its default, true, is the game's (bUseCombinedObjects, FO4-PRECOMBINE H5).
    /// </summary>
    public required ResolvedDetailValue<bool> MergedModels { get; init; }
}
