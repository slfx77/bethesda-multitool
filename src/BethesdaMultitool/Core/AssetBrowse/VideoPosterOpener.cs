namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Opens a movie's bytes for its gallery poster, with <see cref="AssetVideoPosterSource.TryOpen" />'s contract:
///     the opened movie, or null with the strict decoder's reason when it declines the movie, or null with no reason when
///     the bytes are not a movie of the format the name selects. <see cref="VideoPosterProducer" /> uses
///     <see cref="AssetVideoPosterSource.TryOpen" /> itself; a test passes a wrapper that counts the openings, which is
///     how a cache hit is shown to open nothing.
/// </summary>
/// <param name="bytes">The whole file.</param>
/// <param name="fileName">The node's name; its extension and the content select the decoder.</param>
/// <param name="cancellationToken">Cancels the decoder's preparation.</param>
/// <param name="declineReason">The strict decoder's reason for declining the movie, or null.</param>
/// <returns>The opened movie, which the caller disposes, or null.</returns>
internal delegate AssetVideoPosterSource? VideoPosterOpener(byte[] bytes, string fileName,
    CancellationToken cancellationToken, out string? declineReason);
