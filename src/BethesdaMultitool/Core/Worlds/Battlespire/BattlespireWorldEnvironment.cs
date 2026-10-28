using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     Loads a LEVELS.TXT line's environment for the world viewer, reading each file GAME.EXE reads for it
///     (docs/formats/battlespire-game-exe-sky-water-20261027.md section 7): the sky image GAME.EXE's texture cache finds by
///     the findfirst <c>STEM*.BSI</c> (<see cref="BattlespireBsiLookup.PatternFor" />), the water's <c>WATER2*.BSI</c> and
///     <c>WATER.001</c>, the line's <c>HAZE.nnn</c> and <c>HAZE.666</c>. One instance belongs to one world source, which
///     calls it on its loading thread only, under its gate; it keeps every file it read until <see cref="Clear" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Declines.</b> An element is drawn only when every input GAME.EXE reads for it reads: a missing file, one that
///         does not read (I/O, access, or a malformed BSI) or one of the wrong shape declines that element only, and the
///         renderer's summary names it; when neither the sky nor the water is left the loader returns no background and the
///         reason, and the scene keeps its solid clear. Declining is not a guess at what GAME.EXE draws: those are installs
///         the game was not shipped as.
///     </para>
///     <para>
///         <b>Names.</b> The world source resolves each name through its classic companions
///         (<c>ClassicModelCompanions</c>): a findfirst pattern through BSI.BSA's first match in directory order, the one
///         decision point every Battlespire texture lookup shares, and a loose table in GAMEDATA without regard to case.
///     </para>
/// </remarks>
internal sealed class BattlespireWorldEnvironment
{
    /// <summary>The under-water haze table, loaded on every line that can go under water.</summary>
    public static readonly string UnderWaterHazeName = BattlespireHaze.UnderWater.FileName;

    private readonly Dictionary<string, (BsiFile? File, string? Name, string? Reason)> _images =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, (BattlespireColorTables? Table, string? Reason)> _tables =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The environment a line draws, or why it draws only its clear.</summary>
    /// <param name="settings">The line's settings.</param>
    /// <param name="readFile">
    ///     Reads one file by its name or findfirst pattern: its bytes and the name it resolved to, or a reason.
    /// </param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The background, or null and the reason (null and null when the line turns on no sky or water).</returns>
    public async ValueTask<(BattlespireEnvironmentBackground? Background, string? Reason)> LoadAsync(
        BattlespireEnvironmentSettings settings,
        Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> readFile,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(readFile);
        if (!settings.HasEnvironment)
        {
            return (null, null);
        }

        var reasons = new List<string>();
        var (lineHaze, lineReason) = await TableAsync(settings.Haze.FileName, readFile, cancellationToken)
            .ConfigureAwait(false);
        AddReason(reasons, "the line's haze", lineReason);
        var (underWaterHaze, underReason) = await TableAsync(UnderWaterHazeName, readFile, cancellationToken)
            .ConfigureAwait(false);
        AddReason(reasons, "under water", underReason);
        BattlespireSkyTexture? sky = null;
        if (settings.Sky is { } sheet)
        {
            var (file, name, reason) = await ImageAsync(BattlespireBsiLookup.PatternFor(sheet.Stem), readFile,
                cancellationToken).ConfigureAwait(false);
            if (file is not null)
            {
                (sky, reason) = BattlespireSkyTexture.From(file, name!);
            }

            AddReason(reasons, "the sky sheet", reason);
        }

        BattlespireWaterTexture? water = null;
        BattlespireColorTables? tint = null;
        if (settings.Water is not null)
        {
            var stem = BattlespireSkySheet.Stem(BattlespireWaterPlane.ImageName).Stem!;
            var (file, name, reason) = await ImageAsync(BattlespireBsiLookup.PatternFor(stem), readFile,
                cancellationToken).ConfigureAwait(false);
            if (file is not null)
            {
                (water, reason) = BattlespireWaterTexture.From(file, name!);
            }

            AddReason(reasons, "the water plane", reason);
            string? tintReason;
            (tint, tintReason) = await TableAsync(BattlespireWaterPlane.TintTableName, readFile, cancellationToken)
                .ConfigureAwait(false);
            AddReason(reasons, "the water plane", tintReason);
        }

        var renderer = BattlespireEnvironmentRenderer.Create(settings, sky, water, lineHaze, underWaterHaze, tint,
            reasons);
        if (!renderer.IsAnimated)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"LEVELS.TXT line {settings.Line} turns on a sky sheet or water plane GAME.EXE draws from files this install " +
                $"does not give: {string.Join("; ", renderer.Reasons)}"));
        }

        return (new BattlespireEnvironmentBackground(renderer), null);
    }

    /// <summary>
    ///     A haze table by name (<c>HAZE.nnn</c>), read once per source through the same cache the environment uses, or why it
    ///     does not read: the tables the geometry's palette light programs haze through (the line's and
    ///     <see cref="UnderWaterHazeName" />), on every lit line, whether or not the line turns on a sky or water.
    /// </summary>
    /// <param name="name">The table's file name.</param>
    /// <param name="readFile">Reads one file by name (see <see cref="LoadAsync" />).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The table, or null and the reason.</returns>
    public ValueTask<(BattlespireColorTables? Table, string? Reason)> HazeTableAsync(string name,
        Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> readFile,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(readFile);
        return TableAsync(name, readFile, cancellationToken);
    }

    /// <summary>Forgets every file read.</summary>
    public void Clear()
    {
        _images.Clear();
        _tables.Clear();
    }

    private static void AddReason(List<string> reasons, string element, string? reason)
    {
        if (reason is not null)
        {
            reasons.Add(element + ": " + reason);
        }
    }

    /// <summary>A BSI file by name or pattern, read and parsed once.</summary>
    private async ValueTask<(BsiFile? File, string? Name, string? Reason)> ImageAsync(string request,
        Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> readFile,
        CancellationToken cancellationToken)
    {
        if (_images.TryGetValue(request, out var cached))
        {
            return cached;
        }

        var (bytes, name, reason) = await ReadAsync(request, readFile, cancellationToken).ConfigureAwait(false);
        (BsiFile?, string?, string?) result;
        if (bytes is null)
        {
            result = (null, null, reason ?? request + " does not read");
        }
        else
        {
            var resolved = name ?? request;
            try
            {
                result = (BsiFile.Parse(bytes, resolved), resolved, null);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                result = (null, resolved, resolved + " does not read: " + error.Message);
            }
        }

        _images[request] = result;
        return result;
    }

    /// <summary>A color table by name, read once: exactly 12,288 bytes, else declined with the length.</summary>
    private async ValueTask<(BattlespireColorTables? Table, string? Reason)> TableAsync(string name,
        Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> readFile,
        CancellationToken cancellationToken)
    {
        if (_tables.TryGetValue(name, out var cached))
        {
            return cached;
        }

        var (bytes, resolved, reason) = await ReadAsync(name, readFile, cancellationToken).ConfigureAwait(false);
        (BattlespireColorTables?, string?) result;
        if (bytes is null)
        {
            result = (null, reason ?? name + " does not read");
        }
        else
        {
            var table = BattlespireColorTables.TryRead(bytes);
            result = table is null
                ? (null, string.Create(CultureInfo.InvariantCulture,
                    $"{resolved ?? name} is {bytes.Length:N0} bytes; GAME.EXE reads a {BattlespireColorTables.Length:N0}-byte table"))
                : (table, null);
        }

        _tables[name] = result;
        return result;
    }

    /// <summary>Reads one name through the caller's delegate, turning an I/O, access or format failure into a reason.</summary>
    private static async ValueTask<(byte[]? Bytes, string? Name, string? Reason)> ReadAsync(string request,
        Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> readFile,
        CancellationToken cancellationToken)
    {
        try
        {
            return await readFile(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                          or NotSupportedException)
        {
            return (null, null, request + " does not read: " + error.Message);
        }
    }
}
