using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     A classic movie's decoded-media adapter (FLC/CEL, Daggerfall VID, Smacker, Bink or Interplay MVE), which also
///     states how many display frames its video track holds, a count Shared's description does not carry.
/// </summary>
/// <remarks>
///     The browser's player and the gallery's poster both open these adapters through
///     <see cref="BethesdaMultitool.Core.AssetBrowse.ClassicDecodedMediaDecoders" />, so a poster's caption counts the
///     frames the player steps through.
/// </remarks>
internal interface IClassicMovieDecoder : IDecodedMediaDecoder
{
    /// <summary>The video track's display frames: the frames a read from the origin returns before its end.</summary>
    int FrameCount { get; }
}
