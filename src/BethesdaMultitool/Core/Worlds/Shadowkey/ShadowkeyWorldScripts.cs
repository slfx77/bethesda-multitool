using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     An install's parsed Simkin scripts, read on first need (the world source holds one, under its gate): each script by
///     its normalized path (<see cref="ShadowkeyWorldInstall.ScriptIndex" />), and the install-wide index of the arrivals
///     the scripts store, by destination zone (docs/formats/shadowkey-6r51-script-state-20261028.md section 3).
/// </summary>
/// <remarks>
///     Retail: 1,535 scripts (1.06 MB of text), of which the zone states read the 508 their placements load and the 21
///     level scripts; the arrival index parses only the 28 scripts whose text holds <c>SetCameraStart</c>, giving 49
///     arrivals into the 21 zones. Not thread-safe: the caller serializes access.
/// </remarks>
internal sealed class ShadowkeyWorldScripts
{
    private static readonly byte[] CameraStartText = Encoding.ASCII.GetBytes(ShadowkeyArrival.CameraStartMethod);

    private readonly ShadowkeyWorldInstall _install;
    private readonly Dictionary<string, ShadowkeySimkinScript?> _parsed = new(StringComparer.Ordinal);
    private readonly List<string> _notes = [];
    private Dictionary<string, List<ShadowkeyArrival>>? _arrivals;

    /// <summary>Wraps an install.</summary>
    /// <param name="install">The install the scripts are read from.</param>
    public ShadowkeyWorldScripts(ShadowkeyWorldInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        _install = install;
    }

    /// <summary>What the reads noted: shadowed spellings, arrivals left out.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>The parsed script of a normalized path, or null when no file has that path.</summary>
    /// <param name="normalizedPath">A <see cref="ShadowkeyScriptFiles.Normalize" />d path.</param>
    /// <returns>The script (possibly unparsed), or null.</returns>
    public ShadowkeySimkinScript? Get(string normalizedPath)
    {
        ArgumentNullException.ThrowIfNull(normalizedPath);
        if (_parsed.TryGetValue(normalizedPath, out var cached))
        {
            return cached;
        }

        ShadowkeySimkinScript? script = null;
        if (_install.ScriptIndex.TryGetValue(normalizedPath, out var file))
        {
            script = Read(normalizedPath, file.FullPath);
        }

        _parsed[normalizedPath] = script;
        return script;
    }

    /// <summary>The install spelling of a normalized path (as <see cref="ShadowkeyWorldInstall.ScriptIndex" /> lists it), or the path.</summary>
    /// <param name="normalizedPath">A normalized path.</param>
    /// <returns>The relative path.</returns>
    public string Spelling(string normalizedPath)
    {
        ArgumentNullException.ThrowIfNull(normalizedPath);
        return _install.ScriptIndex.TryGetValue(normalizedPath, out var file) ? file.RelativePath : normalizedPath;
    }

    /// <summary>Uses the zone's optional sound list to identify calls in the already parsed level script.</summary>
    internal string? Ambient(ShadowkeySimkinScript? script, string stem, string path, CancellationToken cancellationToken)
    {
        if (script is null)
        {
            return null;
        }

        var name = stem + "_sounds.txt";
        ShadowkeySoundList? list = null;
        try
        {
            if (_install.Find(name) is { } file)
            {
                using var stream = File.OpenRead(file);
                if (stream.Length <= ShadowkeyZoneSet.MaximumCompanionBytes)
                {
                    var bytes = ShadowkeyMeshModelReader.ReadBytes(stream, ShadowkeyZoneSet.MaximumCompanionBytes, cancellationToken);
                    list = ShadowkeySoundList.Parse(bytes, name);
                }
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // An optional sound list can fail independently of a valid map or scene.
        }

        return ShadowkeyZoneAmbient.Describe(script, path, list);
    }

    /// <summary>
    ///     The arrivals into a zone: every <c>GetPlayer().SetCameraStart</c> after a load of that zone (its name compared as
    ///     <see cref="ShadowkeyWorldIds.Key" /> folds it), in (source path ordinal, line) order. The index is built once.
    /// </summary>
    /// <param name="zoneKey">The zone's lower-case key.</param>
    /// <param name="cancellationToken">Cancels the first build.</param>
    /// <returns>The arrivals.</returns>
    public IReadOnlyList<ShadowkeyArrival> ArrivalsInto(string zoneKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneKey);
        _arrivals ??= BuildArrivals(cancellationToken);
        if (_arrivals.TryGetValue(zoneKey, out var arrivals))
        {
            return arrivals;
        }

        return [];
    }

    private Dictionary<string, List<ShadowkeyArrival>> BuildArrivals(CancellationToken cancellationToken)
    {
        var index = new Dictionary<string, List<ShadowkeyArrival>>(StringComparer.Ordinal);
        foreach (var (key, file) in _install.ScriptIndex.OrderBy(static pair => pair.Value.RelativePath,
                     StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Mentions(file.FullPath) || Get(key) is not { IsParsed: true } script)
            {
                continue;
            }

            var loads = ShadowkeyArrival.FindLoads(script, file.RelativePath, out var skipped);
            foreach (var load in loads)
            {
                if (load.Arrival is { } arrival && !string.IsNullOrWhiteSpace(arrival.Destination))
                {
                    var destination = ShadowkeyWorldIds.Key(arrival.Destination);
                    if (!index.TryGetValue(destination, out var list))
                    {
                        list = [];
                        index.Add(destination, list);
                    }

                    list.Add(arrival);
                }
            }

            _notes.AddRange(skipped);
        }

        foreach (var arrivals in index.Values)
        {
            arrivals.Sort(static (a, b) =>
            {
                var order = string.CompareOrdinal(a.SourceScript, b.SourceScript);
                return order != 0 ? order : a.Line.CompareTo(b.Line);
            });
        }

        return index;
    }

    /// <summary>Whether a script's text holds <c>SetCameraStart</c> (a file past the reader's budget does not count).</summary>
    private bool Mentions(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > ShadowkeySimkinScript.MaximumBytes)
            {
                return false;
            }

            return File.ReadAllBytes(path).AsSpan().IndexOf(CameraStartText) >= 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _notes.Add(path + ": " + error.Message);
            return false;
        }
    }

    private static ShadowkeySimkinScript Read(string key, string path)
    {
        try
        {
            var length = new FileInfo(path).Length;
            if (length > ShadowkeySimkinScript.MaximumBytes)
            {
                return ShadowkeySimkinScript.Unreadable(key, string.Create(CultureInfo.InvariantCulture,
                    $"the script is {length} bytes, more than the reader's {ShadowkeySimkinScript.MaximumBytes}-byte budget"));
            }

            return ShadowkeySimkinScript.Parse(File.ReadAllBytes(path), key);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ShadowkeySimkinScript.Unreadable(key, error.Message);
        }
    }
}
