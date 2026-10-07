using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Source-derived companion requests only. A candidate name does not establish that a file exists or was decoded.
///     Resolution must keep root precedence and ambiguity through the operation's owned companion source.
/// </summary>
/// <param name="ArchiveName">This map's own ROB, under the selected root's 3dart directory.</param>
/// <param name="WorldIndex">First registering WORLD.INI index, or null for an unregistered map.</param>
/// <param name="PaletteCandidates">Palette names in fallback order; later candidates are used only when earlier ones are absent.</param>
/// <param name="TerrainCandidate">Authored or unregistered same-stem WLD candidate, looked up under maps.</param>
/// <param name="TerrainIsOptional">True only for the unregistered same-stem fallback, not for an authored missing terrain.</param>
internal sealed record RedguardSceneCompanionPlan(string ArchiveName, int? WorldIndex,
    IReadOnlyList<string> PaletteCandidates, string? TerrainCandidate, bool TerrainIsOptional)
{
    /// <summary>Bounds WORLD.INI before its legacy text parser allocates lines and keys.</summary>
    internal const int MaximumRegistryBytes = 256 * 1024;

    /// <summary>The default palette every Redguard plan falls back to, as the retail 3dart folder spells it.</summary>
    internal const string DefaultPaletteName = "art_pal.COL";

    /// <summary>Owned original WORLD.INI bytes, retained even for declarations this plan does not interpret.</summary>
    internal ReadOnlyMemory<byte> RegistryBytes { get; init; }

    /// <summary>
    ///     Reads a borrowed registry and uses the legacy first-index registration policy. No arbitrary filesystem path is
    ///     opened, and no missing texture, terrain or animation is silently promoted to successful scene content.
    /// </summary>
    /// <param name="registry">The borrowed WORLD.INI; it stays open.</param>
    /// <param name="mapName">The map's RGM basename (for example <c>ISLAND.RGM</c>).</param>
    /// <param name="token">Cancels the bounded read and the parse.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidDataException">The name is not an RGM basename, or the registry is oversized or malformed.</exception>
    internal static RedguardSceneCompanionPlan Read(Stream registry, string mapName, CancellationToken token)
    {
        var stem = Stem(mapName);
        var bytes = RedguardSceneBytes.Read(registry, MaximumRegistryBytes, token);
        RedguardWorldIni worlds;
        try
        {
            worlds = RedguardWorldIni.Parse(Encoding.Latin1.GetString(bytes));
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            throw new InvalidDataException("WORLD.INI holds a world index that does not parse: " + error.Message, error);
        }

        token.ThrowIfCancellationRequested();
        var world = worlds.Worlds.FirstOrDefault(value => value.MapPath is { } path &&
            Basename(path).Equals(stem + ".RGM", StringComparison.OrdinalIgnoreCase));
        if (world is null)
        {
            return Unregistered(stem) with { RegistryBytes = bytes };
        }

        var palettes = new List<string>();
        if (world.PalettePath is { } palette)
        {
            palettes.Add(Basename(palette));
        }

        palettes.Add(stem + ".COL");
        palettes.Add(DefaultPaletteName);
        return new RedguardSceneCompanionPlan(stem + ".ROB", world.Index,
            palettes.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            world.TerrainPath is { } terrain ? Basename(terrain) : null, false) { RegistryBytes = bytes };
    }

    /// <summary>
    ///     The plan of a map no WORLD.INI registers (or whose install holds no readable WORLD.INI): the same-stem palette,
    ///     then the default, and an optional same-stem WLD, as the legacy loader falls back.
    /// </summary>
    /// <param name="mapName">The map's RGM basename (for example <c>HIDEOUT.RGM</c>).</param>
    /// <returns>The plan, with no registry bytes.</returns>
    /// <exception cref="InvalidDataException">The name is not an RGM basename.</exception>
    internal static RedguardSceneCompanionPlan WithoutRegistry(string mapName)
    {
        return Unregistered(Stem(mapName));
    }

    private static RedguardSceneCompanionPlan Unregistered(string stem)
    {
        return new RedguardSceneCompanionPlan(stem + ".ROB", null, [stem + ".COL", DefaultPaletteName],
            stem + ".WLD", true);
    }

    private static string Stem(string mapName)
    {
        var stem = Basename(mapName);
        if (!stem.EndsWith(".RGM", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("A Redguard companion plan requires the source RGM basename.");
        }

        stem = stem[..^4];
        if (stem.Length == 0)
        {
            throw new InvalidDataException("The RGM basename is empty.");
        }

        return stem;
    }

    private static string Basename(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalized = path.Replace('\\', '/');
        var name = normalized[(normalized.LastIndexOf('/') + 1)..];
        if (name.Length == 0 || name is "." or ".." ||
            name.Any(static value => value < 0x20 || value is ':' or '*' or '?' or '\0'))
        {
            throw new InvalidDataException("A Redguard companion name has no safe basename.");
        }

        return name;
    }
}
