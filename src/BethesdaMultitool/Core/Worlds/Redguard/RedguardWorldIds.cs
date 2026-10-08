using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The stable identities of the Redguard world catalog, each derived from a name the install itself keys on, never from
///     enumeration order: a map's upper-case file stem (the identity <c>RedguardMapRecordSource</c> hashes into its RMAP
///     FormID; WORLD.INI registers ISLAND three times and HIDEOUT never, so no world index can key a map) and a WORLD.INI
///     world's bracketed index (the key the registry itself uses; retail skips 9, 10 and 16 and then uses 99).
/// </summary>
/// <remarks>
///     <para>
///         Entries: <c>redguard/map/ISLAND</c> (a map file; it opens the map under its first registering world, the world
///         the scene reader's companion plan takes) and <c>redguard/world/27</c> (one WORLD.INI world: a child of its map
///         when the map is registered more than once, or a listing when its map is missing).
///     </para>
///     <para>
///         Documents: <c>redguard/map/ISLAND</c> (the map under its plan world, or unregistered) and
///         <c>redguard/map/ISLAND/world/27</c> (the map under another world that registers it). Every document of one map
///         shares one frame, whose world identity is the map's identity (<see cref="RedguardWorldFrame.Coordinates" />),
///         and one model key, the map's identity, because the scene reader composes a map the same way whichever world
///         registers it.
///     </para>
/// </remarks>
internal static class RedguardWorldIds
{
    /// <summary>The prefix of map entries, map documents, frames and model keys.</summary>
    public const string MapPrefix = "redguard/map/";

    /// <summary>The prefix of WORLD.INI world entries.</summary>
    public const string WorldPrefix = "redguard/world/";

    /// <summary>The one root group: every map file and every world.</summary>
    public const string MapsGroup = "redguard.maps";

    private const string WorldInfix = "/world/";

    /// <summary>The entry, plan document, frame and model key of a map.</summary>
    /// <param name="stem">The map's file stem (any case).</param>
    /// <returns>The identity.</returns>
    public static string Map(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return MapPrefix + stem.ToUpperInvariant();
    }

    /// <summary>The document of a map under a WORLD.INI world other than its plan world.</summary>
    /// <param name="stem">The map's file stem.</param>
    /// <param name="world">The world's index.</param>
    /// <returns>The identity.</returns>
    public static string MapWorld(string stem, int world)
    {
        return Map(stem) + WorldInfix + world.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The entry of a WORLD.INI world.</summary>
    /// <param name="index">The world's bracketed index.</param>
    /// <returns>The identity.</returns>
    public static string World(int index)
    {
        return WorldPrefix + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The upper-case stem of a map file name, the map's identity.</summary>
    /// <param name="fileName">A file name without directories.</param>
    /// <returns>The stem.</returns>
    public static string Stem(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
    }

    /// <summary>The stem a model key names, or false for a key that is not a map's identity.</summary>
    /// <param name="key">A model key.</param>
    /// <param name="stem">The upper-case stem on success.</param>
    /// <returns>True for <c>redguard/map/STEM</c>.</returns>
    public static bool TryParseMap(string key, [NotNullWhen(true)] out string? stem)
    {
        ArgumentNullException.ThrowIfNull(key);
        stem = null;
        if (!key.StartsWith(MapPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = key[MapPrefix.Length..];
        if (rest.Length == 0 || rest.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        stem = rest;
        return true;
    }
}
