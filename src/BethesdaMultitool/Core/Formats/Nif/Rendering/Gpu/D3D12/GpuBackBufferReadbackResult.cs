#if WINDOWS_GUI
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The pixels of one presented live frame (<see cref="GpuBackBufferReadback12" />): tightly packed B8G8R8A8 rows,
///     top to bottom, exactly as the swap chain held them. Alpha is whatever the frame wrote; the swap chain is
///     created with <c>AlphaMode.Ignore</c>, so the panel never shows it.
/// </summary>
/// <param name="Bgra">Width times height times 4 bytes, without row padding.</param>
/// <param name="Width">Back-buffer width in physical pixels.</param>
/// <param name="Height">Back-buffer height in physical pixels.</param>
/// <param name="FrameNumber">The host's number for the frame read back.</param>
/// <param name="FenceValue">The frame-fence value of that frame's submission.</param>
/// <param name="Annotations">Host facts about the frame, recorded with it; may be null.</param>
internal sealed record GpuBackBufferReadbackResult(
    byte[] Bgra,
    int Width,
    int Height,
    long FrameNumber,
    ulong FenceValue,
    IReadOnlyDictionary<string, object?>? Annotations);
#endif
