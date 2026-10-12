namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>One saved tile of a tiled 3D export, as the export's manifest lists it.</summary>
/// <param name="Row">Tile row, 0 at the top of the image.</param>
/// <param name="Column">Tile column, 0 at the left of the image.</param>
/// <param name="FileName">The tile's PNG, a plain file name beside the manifest.</param>
/// <param name="Width">Tile width in pixels.</param>
/// <param name="Height">Tile height in pixels.</param>
internal sealed record ExportTileManifestEntry(int Row, int Column, string FileName, int Width, int Height);
