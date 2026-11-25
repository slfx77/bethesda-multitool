using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     The art a map render needs — <c>COLOR.PAL</c>, the per-type <c>ART\*\*.LST</c> name lists and the
///     <c>.FRM</c> sprites they name — resolved through one file reader and cached. The reader takes a
///     data-root-relative path (<c>ART/TILES/TILES.LST</c>) and returns null for a file that is not there,
///     so a layered install mount, a lone <c>MASTER.DAT</c> and a loose tree all serve.
///     <para>
///         ⚠ Critter art lives in <c>CRITTER.DAT</c>, not <c>MASTER.DAT</c>; a reader over the master
///         alone resolves every tile, wall and scenery sprite and no critter. That is reported, not hidden:
///         <see cref="Missing" /> lists what was asked for and not found.
///     </para>
///     <para>
///         For diagnostics, <see cref="Trace" /> replays one art id's resolution (the list, the line and each file name
///         tried, with what became of it), and <see cref="ParseFailures" /> names the files that were read but did not
///         parse, which <see cref="Missing" /> lists together with the absent ones. Neither changes what is resolved.
///     </para>
/// </summary>
internal sealed class FalloutMapArt
{
    private readonly Func<string, byte[]?> _read;
    private readonly bool _retainSprites;
    private readonly Dictionary<int, FalloutProList?> _lists = new();
    private readonly Dictionary<string, FalloutFrmFile?> _sprites = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _missing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _parseFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, FalloutFrmFile?> _byFid = new();

    /// <summary>Wraps a reader; the palette is loaded up front because nothing draws without it.</summary>
    /// <exception cref="InvalidDataException">When <c>COLOR.PAL</c> is not readable through <paramref name="read" />.</exception>
    public FalloutMapArt(Func<string, byte[]?> read, bool retainSprites = true)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
        _retainSprites = retainSprites;
        var paletteBytes = read(FalloutPalette.FileName)
                           ?? throw new InvalidDataException($"{FalloutPalette.FileName} is not reachable, so no tile can be coloured.");
        Palette = FalloutPalette.Parse(paletteBytes, FalloutPalette.FileName);
    }

    /// <summary>The game palette, index 0 transparent.</summary>
    public Palette Palette { get; }

    /// <summary>Every art file asked for and not found, in the order first missed.</summary>
    public IReadOnlyCollection<string> Missing => _missing;

    /// <summary>
    ///     Every art file that was read but did not parse as a sprite, with the parser's message. Each is also in
    ///     <see cref="Missing" />, which does not tell the two apart.
    /// </summary>
    internal IReadOnlyDictionary<string, string> ParseFailures => _parseFailures;

    /// <summary>The floor or roof tile at a map word's art index, or null when the list or file is absent.</summary>
    public FalloutFrmFile? Tile(int artIndex)
    {
        var list = List(FalloutArtId.TileType);
        if (list is null || artIndex < 0 || artIndex >= list.Count)
        {
            return null;
        }

        return Sprite($"ART/TILES/{list.Names[artIndex]}");
    }

    /// <summary>
    ///     The sprite an art id names: the file <see cref="FalloutArtId.FileNamesFor" /> builds from the list line the id
    ///     names, which for a critter animation that takes its alias is the alias line (<see cref="FalloutArtId.WithAlias" />).
    /// </summary>
    public FalloutFrmFile? Sprite(uint fid)
    {
        if (_byFid.TryGetValue(fid, out var cached))
        {
            return cached;
        }

        FalloutFrmFile? found = null;
        var type = FalloutArtId.Type(fid);
        var list = List(type);
        var directory = FalloutArtId.DirectoryFor(type);
        var named = list is null ? fid : FalloutArtId.WithAlias(fid, list.Names);
        var index = FalloutArtId.Index(named);
        if (list is not null && directory is not null && index < list.Count)
        {
            foreach (var candidate in FalloutArtId.FileNamesFor(named, list.Names[index]))
            {
                found = Sprite($"ART/{directory}/{candidate}");
                if (found is not null)
                {
                    break;
                }
            }
        }

        if (_retainSprites) _byFid[fid] = found;
        return found;
    }

    /// <summary>
    ///     Replays how <see cref="Sprite(uint)" /> resolves an art id, for diagnostics: the same list, line and file names
    ///     in the same order, stopping at the first file that parses, through the same file cache. It reads nothing
    ///     <see cref="Sprite(uint)" /> would not read for the id and leaves its per-id cache alone. An absent list, a line
    ///     past the list and a type past the art table each leave <see cref="FalloutMapArtTrace.Files" /> empty and add no
    ///     sprite path to <see cref="Missing" /> (an absent list adds its own path there). The line and entry it reports are
    ///     the ones the file name is built from: a critter's alias line where <see cref="FalloutArtId.WithAlias" /> takes it.
    /// </summary>
    /// <param name="fid">The art id.</param>
    /// <returns>The resolution, step by step.</returns>
    internal FalloutMapArtTrace Trace(uint fid)
    {
        var type = FalloutArtId.Type(fid);
        var list = List(type);
        var directory = FalloutArtId.DirectoryFor(type);
        var named = list is null ? fid : FalloutArtId.WithAlias(fid, list.Names);
        var index = FalloutArtId.Index(named);
        var files = new List<FalloutMapArtFile>();
        string? entry = null;
        FalloutFrmFile? found = null;
        if (list is not null && directory is not null && index < list.Count)
        {
            entry = list.Names[index];
            foreach (var candidate in FalloutArtId.FileNamesFor(named, entry))
            {
                var path = $"ART/{directory}/{candidate}";
                found = Sprite(path);
                string? error = null;
                FalloutMapArtFileOutcome outcome;
                if (found is not null)
                {
                    outcome = FalloutMapArtFileOutcome.Parsed;
                }
                else if (_parseFailures.TryGetValue(path, out var message))
                {
                    outcome = FalloutMapArtFileOutcome.ParseFailed;
                    error = message;
                }
                else
                {
                    outcome = FalloutMapArtFileOutcome.NotFound;
                }

                files.Add(new FalloutMapArtFile(path, outcome, error));
                if (found is not null)
                {
                    break;
                }
            }
        }

        return new FalloutMapArtTrace(fid, FalloutArtId.ListPathFor(type), list?.Count, index, entry, files, found);
    }

    /// <summary>One type's name list, read once.</summary>
    public FalloutProList? List(int type)
    {
        if (_lists.TryGetValue(type, out var list))
        {
            return list;
        }

        var path = FalloutArtId.ListPathFor(type);
        list = path is not null && _read(path) is { } bytes ? FalloutProList.Parse(bytes, path) : null;
        if (list is null && path is not null)
        {
            _missing.Add(path);
        }

        _lists[type] = list;
        return list;
    }

    private FalloutFrmFile? Sprite(string path)
    {
        if (_sprites.TryGetValue(path, out var sprite))
        {
            return sprite;
        }

        var bytes = _read(path);
        sprite = null;
        if (bytes is not null)
        {
            try
            {
                sprite = FalloutFrmFile.Parse(bytes, path);
            }
            catch (InvalidDataException failure)
            {
                sprite = null;
                _parseFailures[path] = failure.Message;
            }
        }

        if (sprite is null)
        {
            _missing.Add(path);
        }

        if (_retainSprites) _sprites[path] = sprite;
        return sprite;
    }
}

/// <summary>What became of one file name an art id was resolved through (<see cref="FalloutMapArt.Trace" />).</summary>
internal enum FalloutMapArtFileOutcome
{
    /// <summary>The file was read and parsed: the art id resolves to it.</summary>
    Parsed,

    /// <summary>
    ///     The reader returned nothing for the path: no layer holds it, or (a layered mount) every layer that lists it
    ///     failed to extract it, which the archive layer logs.
    /// </summary>
    NotFound,

    /// <summary>The file was read and did not parse as a sprite (<see cref="FalloutMapArtFile.Error" /> says why).</summary>
    ParseFailed
}

/// <summary>One file name tried for an art id (<see cref="FalloutMapArt.Trace" />).</summary>
/// <param name="Path">The data-root-relative path asked of the reader.</param>
/// <param name="Outcome">What became of it.</param>
/// <param name="Error">The parser's message for <see cref="FalloutMapArtFileOutcome.ParseFailed" />, else null.</param>
internal sealed record FalloutMapArtFile(string Path, FalloutMapArtFileOutcome Outcome, string? Error);

/// <summary>How one art id resolved (<see cref="FalloutMapArt.Trace" />).</summary>
/// <param name="FrameId">The art id.</param>
/// <param name="ListPath">The type's <c>.LST</c>, or null for a type past the art table.</param>
/// <param name="ListCount">The list's line count, or null when the list is absent.</param>
/// <param name="Index">The 0-based line the id names (a critter's alias line where the game takes it).</param>
/// <param name="ListEntry">That line, or null when the list is absent or shorter.</param>
/// <param name="Files">Each file name tried, in order, up to and including the first that parsed.</param>
/// <param name="Sprite">The sprite the id resolves to, or null (what <see cref="FalloutMapArt.Sprite(uint)" /> returns).</param>
internal sealed record FalloutMapArtTrace(
    uint FrameId,
    string? ListPath,
    int? ListCount,
    int Index,
    string? ListEntry,
    IReadOnlyList<FalloutMapArtFile> Files,
    FalloutFrmFile? Sprite);
