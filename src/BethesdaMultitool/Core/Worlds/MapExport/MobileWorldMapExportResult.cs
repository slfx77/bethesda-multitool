namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>One rendered mobile world map and the description of its output.</summary>
/// <param name="Path">The PNG file published by the export.</param>
/// <param name="Layer">The rendered layer's display label.</param>
/// <param name="Width">The image width in pixels.</param>
/// <param name="Height">The image height in pixels.</param>
/// <param name="Report">The layer selection and drawing scale.</param>
internal sealed record MobileWorldMapExportResult(string Path, string Layer, int Width, int Height, string Report);
