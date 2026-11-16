namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>Where a sequence comes from in its file.</summary>
/// <param name="Kind">The grouping.</param>
/// <param name="Index">Direction, record, image or animation index; 0 for a whole run.</param>
/// <param name="Direction">
///     A Tactics animation's direction, or an FRM run's direction (equal to its index); 0 otherwise.
/// </param>
/// <param name="Name">A Tactics animation's name; null otherwise.</param>
internal readonly record struct SpriteSequenceKey(SpriteSequenceKind Kind, int Index, int Direction, string? Name);
