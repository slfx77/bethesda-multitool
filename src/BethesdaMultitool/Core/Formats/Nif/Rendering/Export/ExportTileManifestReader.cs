using System.Text.Json;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Reads the manifest a tiled World-tab 3D export writes beside its tiles (<c>{name}_manifest.json</c>, written by
///     <c>WorldView3DControl.RunProjectionExportAsync</c>): the grid size and one entry per SAVED tile. A tile that drew
///     nothing but the transparent clear is not saved, so it is not listed. Reads members by name through
///     <see cref="JsonDocument" />, so it needs no reflection.
/// </summary>
internal static class ExportTileManifestReader
{
    /// <summary>The saved tiles, in manifest order (row-major).</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    /// <exception cref="FormatException">
    ///     A member is missing or has the wrong type, a tile lies outside the grid or appears twice, a size is not
    ///     positive, or a file name is not a plain name in the manifest's own directory.
    /// </exception>
    internal static IReadOnlyList<ExportTileManifestEntry> ReadTiles(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("The export manifest is not a JSON object.");
        }

        var columns = RequiredInt(root, "tilesWide");
        var rows = RequiredInt(root, "tilesTall");
        if (columns <= 0 || rows <= 0)
        {
            throw new FormatException("The export manifest's grid must have at least one row and one column.");
        }

        if (!root.TryGetProperty("tiles", out var tiles) || tiles.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("The export manifest has no 'tiles' array.");
        }

        var entries = new List<ExportTileManifestEntry>(tiles.GetArrayLength());
        var seen = new HashSet<(int Row, int Column)>();
        foreach (var tile in tiles.EnumerateArray())
        {
            if (tile.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("An export manifest tile is not a JSON object.");
            }

            var row = RequiredInt(tile, "row");
            var column = RequiredInt(tile, "col");
            var fileName = RequiredString(tile, "file");
            var width = RequiredInt(tile, "imageW");
            var height = RequiredInt(tile, "imageH");
            if (row < 0 || row >= rows || column < 0 || column >= columns)
            {
                throw new FormatException(
                    $"Export manifest tile r{row} c{column} lies outside the {columns} x {rows} grid.");
            }

            if (!seen.Add((row, column)))
            {
                throw new FormatException($"Export manifest tile r{row} c{column} is listed twice.");
            }

            if (width <= 0 || height <= 0)
            {
                throw new FormatException($"Export manifest tile r{row} c{column} has a non-positive size.");
            }

            if (!IsPlainFileName(fileName))
            {
                throw new FormatException(
                    $"Export manifest tile r{row} c{column} names '{fileName}', which is not a plain file name.");
            }

            entries.Add(new ExportTileManifestEntry(row, column, fileName, width, height));
        }

        return entries;
    }

    private static int RequiredInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out var number))
        {
            throw new FormatException($"The export manifest has no integer '{name}'.");
        }

        return number;
    }

    private static string RequiredString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"The export manifest has no string '{name}'.");
        }

        return value.GetString()!;
    }

    // The tiles sit beside the manifest. Separators, a drive or a dot name would point a reader elsewhere.
    private static bool IsPlainFileName(string fileName)
    {
        return fileName.Length > 0 &&
               fileName is not ("." or "..") &&
               !fileName.Contains('/') &&
               !fileName.Contains('\\') &&
               !fileName.Contains(':') &&
               string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal);
    }
}
