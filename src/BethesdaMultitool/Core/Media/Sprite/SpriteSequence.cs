namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     One sequence: decoded frame indices in play order, and its own rate where the file stores one per sequence.
/// </summary>
/// <param name="Key">Where the sequence comes from in its file.</param>
/// <param name="Frames">Indices into the decode's flattened frame list, in play order.</param>
/// <param name="Rate">
///     The sequence's own rate (a Daggerfall record's or a Battlespire image's stored period), or null to take the
///     animation's (<see cref="SpriteAnimation.RateOf" />).
/// </param>
internal sealed record SpriteSequence(SpriteSequenceKey Key, IReadOnlyList<int> Frames, SpriteFrameRate? Rate = null);
