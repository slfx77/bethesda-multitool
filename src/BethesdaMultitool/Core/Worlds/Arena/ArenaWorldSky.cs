using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Loads an Arena exterior's background for the world viewer: every file ACD.EXE's exterior pass reads for the state
///     (<see cref="ArenaSkyAssets.Read" />), each through the library as the game opens it (<see cref="ArenaLevelLibrary.ReadFile" />:
///     loose first, then GLOBAL.BSA), and the executable's sky tables the generator read
///     (<c>ArenaWorldGenerator.SkyTables</c>). One instance belongs to one world source, which calls it on its loading thread
///     only, under its gate; it keeps every file it read until <see cref="Clear" />.
/// </summary>
/// <remarks>
///     <para>
///         A background the install cannot give is declined with the reason, and the viewer keeps its own clear color (the
///         Inspection panel's Background line says why): no sky tables (no measured executable, or a table that fails its
///         validation), a missing file, or a file that does not decode as the game reads it, including a COL whose header
///         is not 776 bytes and 0xB123 (BMT's check: the game's reader skips the 8-byte header unread; review R-26).
///     </para>
///     <para>
///         Only generated cities and their wilderness windows carry the location the background is drawn from (a wilderness
///         window keeps its city's record, as the wilderness generator reads the record at DGROUP:0A22, Inferred). A map
///         level or wilderness chunk opened by file declines with <see cref="NoLocationReason" /> (owner call O3, recorded
///         as recommended) and an interior with <see cref="InteriorReason" />.
///     </para>
/// </remarks>
internal sealed class ArenaWorldSky
{
    /// <summary>The Inspection panel's property name for the scene's background.</summary>
    public const string PropertyName = "Background";

    /// <summary>Why an exterior opened by file draws no sky.</summary>
    public const string NoLocationReason =
        "a map level or wilderness chunk opened by file carries no location record: ACD.EXE draws an exterior's sky from " +
        "the location it enters (latitude, climate, seed); open the city or its wilderness under World";

    /// <summary>Why an interior draws no sky.</summary>
    public const string InteriorReason = "an interior: ACD.EXE runs no sky pass there; its frame clear was not examined";

    private readonly Dictionary<string, byte[]?> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The background ACD.EXE draws for a state, or why the viewer shows none.</summary>
    /// <param name="library">The install's files.</param>
    /// <param name="tables">The executable's sky tables, or null when there are none.</param>
    /// <param name="tablesReason">Why there are no tables, or null.</param>
    /// <param name="state">The sky state.</param>
    /// <returns>The renderer, or null with the reason.</returns>
    public (ArenaSkyRenderer? Sky, string? Reason) Load(ArenaLevelLibrary library, ArenaSkyTables? tables,
        string? tablesReason, ArenaSkyState state)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(state);
        if (tables is null)
        {
            return (null, "ACD.EXE's sky reads its sine table, star seed and light ramps from the executable, and " +
                          (tablesReason ?? "no measured executable was read"));
        }

        try
        {
            var assets = ArenaSkyAssets.Read(state, tables, name => Read(library, name));
            return (ArenaSkyRenderer.Create(state, tables, assets), null);
        }
        catch (FileNotFoundException missing)
        {
            return (null, "the install holds no " + (missing.FileName ?? "file the sky pass reads"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, error.Message.TrimEnd('.'));
        }
    }

    /// <summary>Forgets every file read.</summary>
    public void Clear()
    {
        _files.Clear();
    }

    /// <summary>The Inspection panel's description of an Arena scene's background.</summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The sky's summary, or why the viewer's clear color shows.</returns>
    public static string Describe(ArenaWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return scene.Sky is { } sky
            ? sky.Summary()
            : "none, the viewer's clear color: " + (scene.SkyReason ?? "no sky was loaded");
    }

    /// <summary>A file's bytes, read once (null when the install holds none).</summary>
    private byte[]? Read(ArenaLevelLibrary library, string name)
    {
        if (_files.TryGetValue(name, out var cached))
        {
            return cached;
        }

        var bytes = library.ReadFile(name, out _);
        _files[name] = bytes;
        return bytes;
    }
}
