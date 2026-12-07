using ImageMagick;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Square, tintable substitutes for New Vegas markers whose game art is unavailable.</summary>
internal static class NewVegasMarkerSymbols
{
    private static readonly Lazy<MapMarkerIconPayload[]> Tiles = new(RenderTiles);

    internal static MapMarkerIconPayload Get(int type) => Tiles.Value[type];

    private static MapMarkerIconPayload[] RenderTiles()
    {
        using var source = typeof(NewVegasMarkerSymbols).Assembly
            .GetManifestResourceStream("BethesdaMultitool.NewVegasMarkerSymbols.png")
            ?? throw new InvalidOperationException("Missing New Vegas marker symbols.");
        // The PNG is rasterized from the adjacent vector sheet. Its cutouts are already
        // transparent, so the map can tint the white pixels exactly as it tints game art.
        using var sheet = new MagickImage(source, MagickFormat.Png);

        var side = sheet.Height;
        var icons = new MapMarkerIconPayload[sheet.Width / side];
        for (var type = 0; type < icons.Length; type++)
        {
            using var tile = sheet.Clone();
            tile.Crop(new MagickGeometry(checked(type * (int)side), 0, side, side));
            tile.ResetPage();
            icons[type] = new MapMarkerIconPayload(tile.ToByteArray(MagickFormat.Png32), MapMarkerIconPayloadFormat.Png);
        }
        return icons;
    }
}
