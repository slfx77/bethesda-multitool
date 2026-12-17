namespace BethesdaMultitool.Core.Formats.Avi;

/// <summary>An AVI file's video stream.</summary>
/// <param name="Width">The picture width.</param>
/// <param name="Height">The picture height.</param>
/// <param name="Compression">The bitmap header's compression code, such as <c>IV32</c> or <c>cvid</c>.</param>
/// <param name="Handler">The stream header's handler code.</param>
/// <param name="Rate">The frame rate's numerator: frames per second times <paramref name="Scale" />.</param>
/// <param name="Scale">The frame rate's denominator.</param>
internal sealed record AviVideoStream(int Width, int Height, string Compression, string Handler, int Rate, int Scale);
