namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the thumbnail loader has published for one made tile and the Details sort reads: the decoded size and frame
///     count, and a movie's running time. A row whose tile was never made has neither (every other value of a made
///     tile equals what a new tile reports, <see cref="AssetGalleryUnloadedValues" />), so an ordering request carries
///     these two values for the made tiles only.
/// </summary>
/// <param name="Image">The decoded size and frame count, or null before or without one.</param>
/// <param name="Duration">The running time, or null before or without one.</param>
internal readonly record struct AssetGalleryLoadedValues(AssetImageInfo? Image, TimeSpan? Duration);
