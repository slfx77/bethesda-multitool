using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     A decoded classic movie, addressable by frame. Implementations hold indexed pixels rather
///     than RGBA so a few hundred frames stay affordable, converting only the frame asked for.
/// </summary>
internal interface IVideoFrameSource
{
    /// <summary>Frame width in pixels.</summary>
    int Width { get; }

    /// <summary>Frame height in pixels.</summary>
    int Height { get; }

    /// <summary>Frames available.</summary>
    int FrameCount { get; }

    /// <summary>Seconds each frame is shown for.</summary>
    double SecondsPerFrame { get; }

    /// <summary>Converts one frame to RGBA.</summary>
    DecodedTexture GetFrame(int index);
}

/// <summary>
///     The classic-games implementation of <see cref="IVideoFrameSource" />, covering Arena's
///     <c>.FLC</c>/<c>.CEL</c> (Autodesk FLIC) and Daggerfall's <c>.VID</c>.
///     <para>
///         ⚠ Frames are MATERIALISED at open, not decoded on demand, and that is forced by the
///         formats rather than chosen for convenience. A Daggerfall VID paints onto ONE persistent
///         canvas — an incremental frame's runs SKIP pixels rather than carrying values — so frame
///         N simply does not exist without replaying every frame before it. Seeking a
///         lazily-decoded VID would either be wrong or quietly restart the decode each time.
///     </para>
///     <para>
///         Indexed storage keeps that affordable: a 320×200 Daggerfall frame is 64 KB indexed
///         against 256 KB as RGBA, and the longest retail movie is a few hundred frames. Each frame
///         also carries its OWN palette, which both formats genuinely vary mid-clip.
///     </para>
/// </summary>
internal sealed class ClassicVideoClip : IVideoFrameSource
{
    private readonly IReadOnlyList<(IndexedBitmap Bitmap, Palette Palette)> _frames;

    private ClassicVideoClip(
        string name, int width, int height, double secondsPerFrame,
        IReadOnlyList<(IndexedBitmap, Palette)> frames)
    {
        Name = name;
        Width = width;
        Height = height;
        SecondsPerFrame = secondsPerFrame;
        _frames = frames;
    }

    /// <summary>Source file name, for display.</summary>
    public string Name { get; }

    public int Width { get; }

    public int Height { get; }

    public int FrameCount => _frames.Count;

    public double SecondsPerFrame { get; }

    public DecodedTexture GetFrame(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _frames.Count);

        var (bitmap, palette) = _frames[index];
        return bitmap.ToDecodedTexture(palette);
    }

    /// <summary>True for a file extension this class can open.</summary>
    public static bool CanOpen(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return CanOpen(node.Name);
    }

    /// <summary>True for a file name whose extension this class can open: <c>.flc</c>, <c>.cel</c> or <c>.vid</c>.</summary>
    internal static bool CanOpen(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        var extension = Path.GetExtension(fileName);
        return extension.Equals(".flc", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".cel", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".vid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     True for the names whose movies decode on demand rather than at open: Bink and Interplay MVE
    ///     (<c>.bik</c>, <c>.mve</c>) and Smacker (<c>.smk</c>). Pairs with <see cref="TryOpenOnDemand" />.
    /// </summary>
    internal static bool IsOnDemandName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        return BinkVideoClip.CanOpen(fileName) || SmackerVideoClip.CanOpen(fileName);
    }

    /// <summary>
    ///     The content decision for the on-demand formats over bytes already read, shared by
    ///     <see cref="TryOpenAnyVideo" /> and the gallery's poster so both open the same decoder.
    /// </summary>
    /// <param name="bytes">The movie's whole file, retained by the returned clip.</param>
    /// <param name="fileName">The file name whose extension selects the probes.</param>
    /// <returns>A clip that decodes on demand, or null when no probe accepts the bytes.</returns>
    internal static IVideoFrameSource? TryOpenOnDemand(byte[] bytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);

        if (BinkVideoClip.CanOpen(fileName))
        {
            // Two formats share the .mve extension: Van Buren's two Movies\*.mve are Bink under
            // that name, while Fallout's and Fallout 2's ART\CUTS\*.MVE are Interplay's own MVE.
            // Each probe is by content, so the order only decides which is asked first.
            return (IVideoFrameSource?)BinkVideoClip.TryOpen(bytes, fileName)
                   ?? (InterplayMveVideoClip.CanOpen(fileName)
                       ? InterplayMveVideoClip.TryOpen(bytes, fileName)
                       : null);
        }

        return SmackerVideoClip.CanOpen(fileName) ? SmackerVideoClip.TryOpen(bytes, fileName) : null;
    }

    /// <summary>
    ///     Seconds each Daggerfall VID frame is shown for: the header's delay in milliseconds, or 15 fps
    ///     when the header states none. The player's clip and the gallery's poster both time a VID by it.
    /// </summary>
    internal static double VidSecondsPerFrame(DaggerfallVidFile vid)
    {
        ArgumentNullException.ThrowIfNull(vid);

        // The VID header's delay is in the same units the exporter uses for its frame timing.
        return vid.GlobalDelay > 0 ? vid.GlobalDelay / 1000.0 : 1.0 / 15.0;
    }

    /// <summary>
    ///     True for any movie extension this build can play — the classic indexed formats plus Bink
    ///     and Smacker. Pairs with <see cref="TryOpenAnyVideo" />.
    /// </summary>
    public static bool CanOpenAnyVideo(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return CanOpen(node) || BinkVideoClip.CanOpen(node.Name) || SmackerVideoClip.CanOpen(node.Name)
               || InterplayMveVideoClip.CanOpen(node.Name);
    }

    /// <summary>
    ///     Opens any movie this build can play out of the session — the classic indexed formats here
    ///     plus Bink (<c>.bik</c>) and Smacker (<c>.smk</c>: Redguard's cutscenes and the
    ///     Battlespire CD's movies), both of which decode on demand rather than materialising every
    ///     frame. Each is validated up front by its content probe (the container arithmetic, not
    ///     the extension), so a mis-named file returns null instead of a clip that fails mid-play.
    ///     Callers that just want a playable clip should use this rather than <see cref="TryOpen" />.
    /// </summary>
    public static IVideoFrameSource? TryOpenAnyVideo(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (IsOnDemandName(node.Name))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
            return bytes is null ? null : TryOpenOnDemand(bytes, node.Name);
        }

        return TryOpen(session, node, cancellationToken);
    }

    /// <summary>Decodes a movie out of the session, or returns null when it will not open.</summary>
    public static ClassicVideoClip? TryOpen(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (!CanOpen(node))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
            if (bytes is null || bytes.Length == 0)
            {
                return null;
            }

            return TryOpenBytes(bytes, node.Name);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException
                                      or IOException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Preserves the classic content decoder decision over the caller's already-read winning bytes.</summary>
    /// <param name="bytes">Borrowed bytes, stable until this synchronous legacy decode returns.</param>
    /// <param name="name">The selected source label used by existing codec diagnostics.</param>
    /// <returns>Detached classic frames, or null on the same unsupported/malformed-content failures as before.</returns>
    /// <remarks>This is the existing permissive path: its whole-frame materialization and lack of mid-parse cancellation are unchanged.</remarks>
    internal static ClassicVideoClip? TryOpenBytes(byte[] bytes, string name)
    {
        if (bytes.Length == 0) { return null; }
        try
        {
            return FlicFile.IsFlic(bytes)
                ? FromFlic(FlicFile.Parse(bytes, name))
                : FromVid(DaggerfallVidFile.Parse(bytes, name));
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            return null;
        }
    }

    private static ClassicVideoClip FromFlic(FlicFile flic)
    {
        var frames = flic.Frames.Select(f => (f.Image, f.Palette)).ToList();
        return new ClassicVideoClip(flic.Name, flic.Width, flic.Height, flic.SecondsPerFrame, frames);
    }

    private static ClassicVideoClip FromVid(DaggerfallVidFile vid)
    {
        // EnumerateFrames replays the block stream, which is the only way to resolve the
        // incremental frames; the result is retained so playback does not replay per seek.
        var frames = vid.EnumerateFrames().Select(f => (f.Bitmap, f.Palette)).ToList();
        return new ClassicVideoClip(vid.Name, vid.Width, vid.Height, VidSecondsPerFrame(vid), frames);
    }
}
