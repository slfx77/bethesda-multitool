using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Encoding of one marker-icon payload before it is materialized by the UI.</summary>
internal enum MapMarkerIconPayloadFormat
{
    Dds,
    Png
}

/// <summary>Encoded marker bytes from an installed game archive.</summary>
internal sealed record MapMarkerIconPayload(byte[] Bytes, MapMarkerIconPayloadFormat Format);

/// <summary>
///     The shipped container and source artwork for one game's map markers. A source path containing
///     <c>{iconKey}</c> denotes directly loadable DDS data. The other plans name the installed marker movies.
/// </summary>
internal sealed record MapMarkerArchiveAssetPlan(
    string ArchiveFileName,
    IReadOnlyList<string> SourceAssetPaths,
    bool HasDirectPerIconAssets);

/// <summary>
///     Exact, installed-game archive locations for authentic map marker art. The mapping is intentionally
///     pure: archive discovery and provider tests can lock the paths without depending on a local game install.
/// </summary>
internal static class MapMarkerArchiveAssetCatalog
{
    private const string FalloutIconPattern = @"textures\interface\icons\world map\{iconKey}.dds";

    private static readonly IReadOnlyDictionary<BethesdaGame, MapMarkerArchiveAssetPlan> Plans =
        new Dictionary<BethesdaGame, MapMarkerArchiveAssetPlan>
        {
            [BethesdaGame.Fallout3] = new(
                "Fallout - Textures.bsa", [FalloutIconPattern], true),
            [BethesdaGame.FalloutNewVegas] = new(
                "Fallout - Textures2.bsa", [FalloutIconPattern], true),
            [BethesdaGame.Oblivion] = new(
                "Oblivion - Textures - Compressed.bsa",
                [@"textures\menus\map\world\world_map_*.dds"],
                true),
            [BethesdaGame.Skyrim] = new(
                "Skyrim - Interface.bsa", [@"interface\map.swf"], false),
            [BethesdaGame.Fallout4] = new(
                "Fallout4 - Interface.ba2",
                [@"Interface\Pipboy_MapPage.swf", @"Interface\MapMarkers.swf"],
                false),
            [BethesdaGame.Fallout76] = new(
                "SeventySix - Interface.ba2",
                [@"interface\mapmarkerslibrary.swf"],
                false)
        };

    private static readonly Dictionary<int, string> OblivionIconPaths =
        new()
        {
            [1] = @"textures\menus\map\world\world_map_icon_camp.dds",
            [2] = @"textures\menus\map\world\world_map_icon_cave.dds",
            [3] = @"textures\menus\map\world\world_map_city_icon.dds",
            [4] = @"textures\menus\map\world\world_map_icon_elven_ruin.dds",
            [5] = @"textures\menus\map\world\world_map_icon_fort_ruin.dds",
            [6] = @"textures\menus\map\world\world_map_icon_mine.dds",
            [7] = @"textures\menus\map\world\world_map_icon_mountain_peak.dds",
            [8] = @"textures\menus\map\world\world_map_icon_tavern.dds",
            [9] = @"textures\menus\map\world\world_map_icon_settlement.dds",
            // Bethesda's names are misleading: these two were verified by visual content.
            [10] = @"textures\menus\map\world\world_map_daedric_shrine_icon.dds",
            [11] = @"textures\menus\map\world\world_map_icon_daedric_shrine.dds"
        };

    internal static MapMarkerArchiveAssetPlan? For(BethesdaGame game)
    {
        return Plans.GetValueOrDefault(game);
    }

    /// <summary>Returns a directly decodable DDS path for this catalog entry, or null for SWF-only art.</summary>
    internal static string? DirectIconPath(BethesdaGame game, MapMarkerEntry entry)
    {
        return game switch
        {
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
                when entry.IconKey.StartsWith("icon_map_", StringComparison.OrdinalIgnoreCase) =>
                $@"textures\interface\icons\world map\{entry.IconKey}.dds",
            BethesdaGame.Oblivion when OblivionIconPaths.TryGetValue(entry.RawValue, out var path) => path,
            _ => null
        };
    }

    /// <summary>
    ///     Builds one exact archive candidate beside each primary/load-order data file. No directory glob
    ///     is involved, so icon initialization probes at most one path per distinct data directory.
    /// </summary>
    internal static IReadOnlyList<string> BuildArchiveCandidates(
        BethesdaGame game,
        IEnumerable<string?> dataSourcePaths)
    {
        var plan = For(game);
        if (plan is null)
        {
            return [];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sourcePath in dataSourcePaths)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                continue;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(sourcePath);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            var candidate = string.Equals(
                Path.GetFileName(fullPath),
                plan.ArchiveFileName,
                StringComparison.OrdinalIgnoreCase)
                ? fullPath
                : Path.Combine(Path.GetDirectoryName(fullPath) ?? string.Empty, plan.ArchiveFileName);
            if (seen.Add(candidate))
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    internal static string? FindExistingArchive(
        BethesdaGame game,
        IEnumerable<string?> dataSourcePaths,
        Func<string, bool> fileExists)
    {
        return BuildArchiveCandidates(game, dataSourcePaths).FirstOrDefault(fileExists);
    }
}

/// <summary>
///     Reads each type's installed DDS or named interface sprite once. An unavailable type uses its map glyph.
/// </summary>
internal sealed class ArchiveFirstMapMarkerIconProvider : IDisposable
{
    private sealed class Source(Func<string, byte[]?> read, MapMarkerMovieArt? movie)
    {
        internal readonly Dictionary<int, MapMarkerIconPayload?> Cache = [];
        internal readonly Func<string, byte[]?> Read = read;
        internal readonly MapMarkerMovieArt? Movie = movie;
    }

    private readonly BethesdaGame game;
    private readonly List<ArchiveFileSystem> archives = [];
    private readonly List<Source> sources = [];
    private float? sharedHalfSpan;

    private float MeasureSharedHalfSpan()
    {
        // Retail first-frame bounds in twips. Skyrim's quadratic controls extend past its rounded ShapeBounds.
        var span = game switch
        {
            BethesdaGame.Skyrim => 521f,
            BethesdaGame.Fallout4 => 321f,
            BethesdaGame.Fallout76 => 327f,
            _ => 1f
        };
        foreach (var entry in MapMarkerCatalog.For(game))
        {
            if (entry.MovieSymbol is not { } symbol) continue;
            foreach (var source in sources)
            {
                if (source.Movie is not { } movie) continue;
                var extent = movie.RegisteredHalfSpan(symbol);
                if (extent <= 0) continue;
                span = MathF.Max(span, extent);
                break;
            }
        }
        return span;
    }

    internal ArchiveFirstMapMarkerIconProvider(BethesdaGame game, IEnumerable<string?> dataSourcePaths)
    {
        this.game = game;
        var candidates = MapMarkerArchiveAssetCatalog.BuildArchiveCandidates(game, dataSourcePaths);
        foreach (var path in candidates.Where(File.Exists))
        {
            var archive = ArchiveFileSystem.CreateLazy(path, ArchiveHandleRegistry.Shared);
            archives.Add(archive);
            AddSource(name => archive.TryReadAllBytesBounded(name, MarkerFlashMovie.MaximumBytes)?.Data);
        }
        ArchivePath = archives.Count == 0 ? null : string.Join(", ", archives.Select(a => a.Label));
    }

    internal ArchiveFirstMapMarkerIconProvider(BethesdaGame game, params Func<string, byte[]?>[] readSources)
    {
        this.game = game;
        foreach (var read in readSources) AddSource(read);
    }

    private void AddSource(Func<string, byte[]?> read)
    {
        var movies = MapMarkerArchiveAssetCatalog.For(game) is { HasDirectPerIconAssets: false } plan
            ? new MapMarkerMovieArt(plan.SourceAssetPaths, read)
            : null;
        sources.Add(new Source(read, movies));
    }

    internal string? ArchivePath { get; }

    public void Dispose()
    {
        foreach (var archive in archives) archive.Dispose();
        archives.Clear();
        sources.Clear();
    }

    /// <summary>Tries this marker in declared order, including the next source if its predecessor cannot decode.</summary>
    internal TResult? Resolve<TResult>(MapMarkerEntry entry, Func<MapMarkerIconPayload, TResult?> materialize)
        where TResult : class
    {
        foreach (var source in sources)
        {
            if (!source.Cache.TryGetValue(entry.RawValue, out var candidate))
            {
                candidate = null;
                if (MapMarkerArchiveAssetCatalog.DirectIconPath(game, entry) is { } path &&
                    source.Read(path) is { Length: > 0 } dds)
                    candidate = new MapMarkerIconPayload(dds, MapMarkerIconPayloadFormat.Dds);
                else if (entry.MovieSymbol is { } symbol && source.Movie?.Render(symbol, sharedHalfSpan ??= MeasureSharedHalfSpan()) is { } png)
                    candidate = new MapMarkerIconPayload(png, MapMarkerIconPayloadFormat.Png);
                source.Cache.Add(entry.RawValue, candidate);
            }
            if (candidate is not null && materialize(candidate) is { } ready) return ready;
        }
        return null;
    }

}

/// <summary>Pixel helpers shared by the archive materializer and pure tests.</summary>
internal static class MapMarkerIconPixels
{
    /// <summary>
    ///     Crops straight (non-premultiplied) RGBA to the bounding box of its non-transparent texels.
    ///     <para>
    ///         Retail FO3/FNV ship each map marker as a 64×64 DDS whose ink occupies only a centred
    ///         35×35 box. Normalizing the drawn height over all 64 texels would reduce the visible
    ///         glyph to about 55% of its intended height.
    ///     </para>
    ///     <para>
    ///         The engine crops rather than scales: FNV's <c>MapMarkerTemplate</c> in
    ///         <c>menus\main\map_menu.xml</c> sets <c>zoom = width/34*100</c> and
    ///         <c>cropx = cropy = zoom/100*14</c>, i.e. 14 texels off each edge of the 64×64 to display
    ///         the centred 34×34 window. Deriving the box from the art rather than hard-coding 14 keeps
    ///         this correct for mods that ship differently-padded icons.
    ///     </para>
    ///     <para>
    ///         Returns the source array REFERENCE-EQUAL when the ink already touches every edge or when
    ///         nothing clears <paramref name="alphaThreshold" />, so callers can cheaply detect a no-op
    ///         and so a fully transparent icon is never cropped to zero.
    ///     </para>
    /// </summary>
    /// <param name="alphaThreshold">
    ///     Minimum alpha counted as ink. 8 mirrors the hard-transparent cutoff the texture decoder
    ///     already uses for cutout detection, so a DXT1 punch-through fringe does not defeat the trim.
    /// </param>
    internal static (byte[] Pixels, int Width, int Height) CropToOpaqueBounds(
        byte[] straightRgba, int width, int height, byte alphaThreshold = 8)
    {
        if (width <= 0 || height <= 0 || straightRgba.Length < width * height * 4)
        {
            return (straightRgba, width, height);
        }

        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var y = 0; y < height; y++)
        {
            var row = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                if (straightRgba[row + x * 4 + 3] < alphaThreshold) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        // Fully transparent, or already tight against all four edges — nothing to do either way.
        if (maxX < 0 || (minX == 0 && minY == 0 && maxX == width - 1 && maxY == height - 1))
        {
            return (straightRgba, width, height);
        }

        var croppedWidth = maxX - minX + 1;
        var croppedHeight = maxY - minY + 1;
        var cropped = new byte[croppedWidth * croppedHeight * 4];
        for (var y = 0; y < croppedHeight; y++)
        {
            Buffer.BlockCopy(
                straightRgba,
                ((minY + y) * width + minX) * 4,
                cropped,
                y * croppedWidth * 4,
                croppedWidth * 4);
        }

        return (cropped, croppedWidth, croppedHeight);
    }

    /// <summary>Returns a premultiplied RGBA copy suitable for Win2D's default alpha mode.</summary>
    internal static byte[] PremultiplyRgba(byte[] straightRgba)
    {
        var result = (byte[])straightRgba.Clone();
        for (var i = 0; i + 3 < result.Length; i += 4)
        {
            var alpha = result[i + 3];
            if (alpha == byte.MaxValue)
            {
                continue;
            }

            result[i] = (byte)((result[i] * alpha + 127) / 255);
            result[i + 1] = (byte)((result[i + 1] * alpha + 127) / 255);
            result[i + 2] = (byte)((result[i + 2] * alpha + 127) / 255);
        }

        return result;
    }
}
