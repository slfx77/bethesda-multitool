namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     How a sequence's frames are placed on its canvas (<c>SpriteSequenceCanvas.For</c>). Owner decision O2: a
///     Fallout FRM is bottom-centered, ours; the other answer (the per-frame offsets accumulated as the fodev format
///     documentation describes them) would be one more value here and one more branch there.
/// </summary>
internal enum SpriteFramePlacement
{
    /// <summary>At their stored offsets, on the union of their rectangles.</summary>
    StoredOffsets,

    /// <summary>Bottom-centered, the stored offsets not applied (ours).</summary>
    BottomCenter
}
