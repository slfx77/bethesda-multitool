using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>One zone of an install: its key, the stem as the install spells it, and its <c>.zmp</c> file name, if any.</summary>
/// <param name="Key">The lower-case stem, the zone's identity (<see cref="ShadowkeyWorldIds" />).</param>
/// <param name="Stem">The stem as the install spells it (the <c>.zmp</c>'s, else the <c>.zon</c>'s).</param>
/// <param name="GridFileName">The <c>.zmp</c> file name, or null when the install holds the zone's <c>.zon</c> only.</param>
internal sealed record ShadowkeyWorldZoneFile(string Key, string Stem, string? GridFileName);

/// <summary>
///     The files of a Shadowkey application directory (<c>system\apps\6R51</c>) the world adapter reads: every zone file,
///     the zone's model and sprite lists and the install-wide <c>entities.txt</c>, <c>models.idx</c> and <c>models.huge</c>
///     sit flat in that one directory, where the zone reader's companions (its siblings) find them too. File names match
///     without regard to case, as the install's own tables and the record source treat them.
/// </summary>
/// <remarks>
///     <para>
///         The listing is taken once, when the catalog is built: the source is immutable for its generation, and a host that
///         reopens the install opens a new source.
///     </para>
///     <para>
///         Scripts live in subdirectories (<c>monsters\Goblin.s</c>), so they have their own index
///         (<see cref="ScriptIndex" />): a recursive listing below the directory, taken on first need, keyed by
///         <see cref="ShadowkeyScriptFiles.Normalize" /> through <see cref="ShadowkeyScriptFiles.Index{T}" />, the rule the
///         zone reader uses too (review D-10). The top-level listing and <see cref="Find" /> are unchanged.
///     </para>
/// </remarks>
internal sealed class ShadowkeyWorldInstall
{
    /// <summary>The zone grid extension, the file the zone reader reads a zone from.</summary>
    public const string GridExtension = ".zmp";

    /// <summary>The trigger table extension; the record source keys a zone by it.</summary>
    public const string TriggerExtension = ".zon";

    /// <summary>The install-wide entity table.</summary>
    public const string EntitiesFileName = "entities.txt";

    /// <summary>The model pack's index.</summary>
    public const string PackIndexFileName = "models.idx";

    /// <summary>The model pack.</summary>
    public const string PackFileName = "models.huge";

    /// <summary>The suffix of a zone's model list (<c>&lt;stem&gt;_models.txt</c>, the residency mask over the pack).</summary>
    public const string ModelListSuffix = "_models.txt";

    /// <summary>The suffix of a zone's sprite list (<c>&lt;stem&gt;_sprites.txt</c>, one <c>global.spr</c> slot per line).</summary>
    public const string SpriteListSuffix = "_sprites.txt";

    /// <summary>
    ///     The install-wide sprite pack: the slots a zone's sprite list loads, and the slots a level script's
    ///     Level.CreateEffect names directly.
    /// </summary>
    public const string SpritePackFileName = "global.spr";

    private readonly Dictionary<string, string> _files;
    private Dictionary<string, (string RelativePath, string FullPath)>? _scripts;
    private IReadOnlyList<string> _scriptNotes = [];

    private ShadowkeyWorldInstall(string root, Dictionary<string, string> files)
    {
        Root = root;
        _files = files;
    }

    /// <summary>The application directory.</summary>
    public string Root { get; }

    /// <summary>
    ///     Lists the directory's own files (not its subdirectories, which hold scripts and sounds); on a case-sensitive file
    ///     system two spellings of one name keep the ordinal-first one.
    /// </summary>
    /// <param name="root">The directory's full path.</param>
    /// <returns>The install.</returns>
    public static ShadowkeyWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(root).Order(StringComparer.Ordinal))
        {
            files.TryAdd(Path.GetFileName(path), path);
        }

        return new ShadowkeyWorldInstall(root, files);
    }

    /// <summary>
    ///     Every zone: each stem with a <c>.zmp</c> or a <c>.zon</c>, ordered by key. A <c>.zon</c> without a <c>.zmp</c> is
    ///     a zone the record source lists that no view can show.
    /// </summary>
    /// <returns>The zones.</returns>
    public IReadOnlyList<ShadowkeyWorldZoneFile> ListZones()
    {
        var zones = new Dictionary<string, ShadowkeyWorldZoneFile>(StringComparer.Ordinal);
        foreach (var name in _files.Keys.Order(StringComparer.Ordinal))
        {
            var extension = Path.GetExtension(name);
            if (name.Length == extension.Length)
            {
                continue;
            }

            var stem = Path.GetFileNameWithoutExtension(name);
            var key = ShadowkeyWorldIds.Key(stem);
            if (extension.Equals(GridExtension, StringComparison.OrdinalIgnoreCase))
            {
                zones[key] = new ShadowkeyWorldZoneFile(key, stem, name);
            }
            else if (extension.Equals(TriggerExtension, StringComparison.OrdinalIgnoreCase))
            {
                zones.TryAdd(key, new ShadowkeyWorldZoneFile(key, stem, null));
            }
        }

        return zones.Values.OrderBy(static zone => zone.Key, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    ///     The script files below the directory by normalized relative path (see the type remarks), each with its relative
    ///     path as the install spells it and its full path; taken once.
    /// </summary>
    public IReadOnlyDictionary<string, (string RelativePath, string FullPath)> ScriptIndex
    {
        get
        {
            if (_scripts is { } built)
            {
                return built;
            }

            var entries = Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
                .Select(path => (Path.GetRelativePath(Root, path), (Path.GetRelativePath(Root, path), path)));
            _scripts = ShadowkeyScriptFiles.Index(entries, out var notes);
            _scriptNotes = notes;
            return _scripts;
        }
    }

    /// <summary>The spellings <see cref="ScriptIndex" /> shadowed (empty before it is taken).</summary>
    public IReadOnlyList<string> ScriptNotes => _scriptNotes;

    /// <summary>The full path of the script a field names, or null when it fails the rule or no file has its name.</summary>
    /// <param name="field">The <c>.ent</c> script field.</param>
    /// <returns>The full path, or null.</returns>
    public string? FindScript(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return ShadowkeyScriptFiles.LoadsScript(field) &&
               ScriptIndex.TryGetValue(ShadowkeyScriptFiles.Normalize(field), out var script)
            ? script.FullPath
            : null;
    }

    /// <summary>A file of the directory by name, or null.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>Its full path, or null.</returns>
    public string? Find(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return _files.GetValueOrDefault(fileName);
    }

    /// <summary>Reads a file of the directory, or returns null when the install does not hold it.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? Read(string fileName)
    {
        return Find(fileName) is { } path ? File.ReadAllBytes(path) : null;
    }

    /// <summary>A file's length, or null when the install does not hold it.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>The length in bytes, or null.</returns>
    public long? Length(string fileName)
    {
        return Find(fileName) is { } path ? new FileInfo(path).Length : null;
    }
}
