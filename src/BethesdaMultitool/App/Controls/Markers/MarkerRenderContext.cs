using BethesdaMultitool.Core.Games;
using Microsoft.Graphics.Canvas;

namespace BethesdaMultitool;

/// <summary>
///     Everything the world-map marker draw needs to render markers for the loaded game: the
///     <see cref="Game" /> (so <c>MapMarkerCatalog</c> resolves the right per-type name/glyph/color) and
///     the ready-to-draw <see cref="Icons" /> keyed by raw <c>TNAM</c>. Missing icons use the catalog
///     color and optional glyph.
/// </summary>
internal readonly record struct MarkerRenderContext(
    BethesdaGame Game,
    IReadOnlyDictionary<int, CanvasBitmap>? Icons);
