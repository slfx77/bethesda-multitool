using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Opens a movie's bytes for its gallery poster, with the contract of
///     <see cref="AssetVideoPosterSource.TryOpen(byte[], string, FlicPlayback, SmackerPlayback, CancellationToken, out string)" />:
///     the opened movie, or null with the strict decoder's reason when it declines the movie, or null with no reason when
///     the bytes are not a movie of the format the name selects. <see cref="VideoPosterProducer" /> uses that method itself;
///     a test passes a wrapper that counts the openings, which is how a cache hit is shown to open nothing.
/// </summary>
/// <param name="bytes">The whole file.</param>
/// <param name="fileName">The node's name; its extension and the content select the decoder.</param>
/// <param name="flicPlayback">Whose drawing a FLIC's frames reproduce, chosen from the movie's source.</param>
/// <param name="smackerPlayback">Whose player shows a Smacker movie's rows, chosen from the movie's source.</param>
/// <param name="cancellationToken">Cancels the decoder's preparation.</param>
/// <param name="declineReason">The strict decoder's reason for declining the movie, or null.</param>
/// <returns>The opened movie, which the caller disposes, or null.</returns>
internal delegate AssetVideoPosterSource? VideoPosterOpener(byte[] bytes, string fileName, FlicPlayback flicPlayback,
    SmackerPlayback smackerPlayback, CancellationToken cancellationToken, out string? declineReason);
