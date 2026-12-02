using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Microsoft.Graphics.Canvas;

namespace BethesdaMultitool;

/// <summary>
///     Resolves marker art from the primary source directory, then load-order paths, then configured
///     asset directories in their listed order. Each marker with missing art uses its catalog fallback.
/// </summary>
internal static class MapMarkerIconSetFactory
{
    public static IMapMarkerIconSet Create(WorldViewData? data, ICanvasResourceCreator resourceCreator)
    {
        var game = data?.Game ?? BethesdaGame.Unknown;
        return GameProfiles.For(game).MarkerArt switch
        {
            MarkerArtStrategy.EmbeddedTinted or MarkerArtStrategy.EmbeddedColored =>
                new ArchiveFirstMarkerIconSet(game, resourceCreator, EnumerateSourcePaths(data)),
            _ => new GlyphOnlyMarkerIconSet(game)
        };

        static IEnumerable<string?> EnumerateSourcePaths(WorldViewData? worldData)
        {
            if (worldData is null)
            {
                yield break;
            }

            yield return worldData.SourceFilePath;
            if (worldData.AdditionalDataPaths is not null)
            {
                foreach (var path in worldData.AdditionalDataPaths)
                {
                    yield return path;
                }
            }
            if (MapMarkerArchiveAssetCatalog.For(worldData.Game) is { } plan)
            {
                foreach (var directory in worldData.AssetDataDirectories)
                    yield return Path.Combine(directory, plan.ArchiveFileName);
            }

        }
    }
}
