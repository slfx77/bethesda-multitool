using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The talk screen's clips of an install (BS-DIALOGUE-SPRITE): FLC.BSA of its GAMEDATA folder, where sub_1463a
///     sends a <c>.flc</c> name (0x146B7..0x146C8). For a code the game counts the names matching <c>%2stalk0?.flc</c>
///     and <c>%2swait0?.flc</c> (sub_5a6d6, the pattern upper-cased, the find ignoring case), opens
///     <c>%2stalk00.flc</c> first and names each later clip by <c>%02d</c> of a number below its count, so a set must
///     run from 00 with no gap (every retail set does); a set without its first talk clip or with no wait clip is
///     refused, as the game would fail on it (a missing file ends the game; <c>random(0, -1)</c> divides by zero). The
///     guard clips (<c>9n</c>, played only when <c>c:\spire.grd</c> exists) are not offered. The most recent code's set
///     is kept with the clips decoded for it; everything runs under one lock.
/// </summary>
internal sealed class BattlespireTalkScreen : IDisposable
{
    /// <summary>The archive's name in GAMEDATA.</summary>
    public const string ArchiveName = "FLC.BSA";

    /// <summary>The talk clips' word in a name.</summary>
    public const string TalkWord = "TALK";

    /// <summary>The wait clips' word in a name.</summary>
    public const string WaitWord = "WAIT";

    private readonly ArchiveHandle _archive;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _names;
    private BattlespireTalkClipSet? _current;
    private bool _disposed;

    /// <summary>Takes an open FLC.BSA; the screen owns and disposes it.</summary>
    /// <param name="archive">The archive.</param>
    internal BattlespireTalkScreen(ArchiveHandle archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        _archive = archive;
        _names = archive.ListFiles().Select(static entry => entry.FullPath.ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The entry names, upper-cased.</summary>
    public IReadOnlyCollection<string> Names => _names;

    /// <summary>Opens FLC.BSA of a GAMEDATA folder, or null when it holds none.</summary>
    /// <param name="dataRoot">The GAMEDATA folder.</param>
    /// <returns>The screen, or null.</returns>
    public static BattlespireTalkScreen? Open(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        return HostPath.TryResolveExisting(dataRoot, ArchiveName) is { } path && File.Exists(path)
            ? new BattlespireTalkScreen(ArchiveReader.Open(path))
            : null;
    }

    /// <summary>
    ///     How many names match the game's pattern <c>{code}{word}0?.FLC</c>, ignoring case: <c>SKTALK0A.FLC</c>
    ///     counts, <c>SKTALK10.FLC</c> does not.
    /// </summary>
    /// <param name="names">The archive's names.</param>
    /// <param name="code">The two letters.</param>
    /// <param name="word"><see cref="TalkWord" /> or <see cref="WaitWord" />.</param>
    /// <returns>The count.</returns>
    public static int Count(IEnumerable<string> names, string code, string word)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(word);
        var head = code + word + "0";
        return names.Count(name => name.Length == head.Length + 5 &&
                                   name.StartsWith(head, StringComparison.OrdinalIgnoreCase) &&
                                   name.EndsWith(".FLC", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The clip set of a code: its talk and wait clip names, from 00 up.</summary>
    /// <param name="code">The two letters ("SK").</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The archive holds no complete set for the code.</exception>
    public BattlespireTalkClipSet Set(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var upper = code.ToUpperInvariant();
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_current is { } current && current.Code == upper)
            {
                return current;
            }

            _current = new BattlespireTalkClipSet(this, upper, ClipNames(upper, TalkWord), ClipNames(upper, WaitWord));
            return _current;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _current = null;
            _archive.Dispose();
        }
    }

    /// <summary>Decodes one clip of a set (the set keeps it).</summary>
    internal BattlespireTalkClip Decode(string name, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var bytes = _archive.ReadFile(name) ??
                        throw new InvalidDataException($"{ArchiveName} holds no {name}.");
            return BattlespireTalkClip.Decode(bytes, name, cancellationToken);
        }
    }

    /// <summary>The clip names the game asks for: <c>{code}{word}00.FLC</c> up to the count, each present.</summary>
    private List<string> ClipNames(string code, string word)
    {
        var count = Count(Names, code, word);
        if (count == 0)
        {
            throw new InvalidDataException($"{ArchiveName} holds no {code}{word}0?.FLC clip.");
        }

        var names = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            var name = code + word + i.ToString("00", CultureInfo.InvariantCulture) + ".FLC";
            if (!_names.Contains(name))
            {
                throw new InvalidDataException(
                    $"{ArchiveName} counts {count} {code}{word} clips but holds no {name}: the game would ask for it.");
            }

            names.Add(name);
        }

        return names;
    }
}

/// <summary>
///     A code's talk and wait clips (<see cref="BattlespireTalkScreen.Set" />), each decoded on first use and kept. Not
///     shared between threads: a speaker's load uses it under its own lock.
/// </summary>
internal sealed class BattlespireTalkClipSet
{
    private readonly Dictionary<string, BattlespireTalkClip> _decoded = new(StringComparer.Ordinal);
    private readonly BattlespireTalkScreen _screen;

    internal BattlespireTalkClipSet(BattlespireTalkScreen screen, string code, List<string> talk,
        List<string> wait)
    {
        _screen = screen;
        Code = code;
        Talk = talk;
        Wait = wait;
    }

    /// <summary>The two letters, upper-cased.</summary>
    public string Code { get; }

    /// <summary>The talk clips, 00 first (the first clip of every line).</summary>
    public IReadOnlyList<string> Talk { get; }

    /// <summary>The wait clips, 00 first.</summary>
    public IReadOnlyList<string> Wait { get; }

    /// <summary>How many of the clips have been decoded.</summary>
    public int DecodedCount => _decoded.Count;

    /// <summary>A clip of the set, decoded on first use.</summary>
    /// <param name="name">One of <see cref="Talk" /> or <see cref="Wait" />.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The clip.</returns>
    public BattlespireTalkClip Clip(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_decoded.TryGetValue(name, out var clip))
        {
            clip = _screen.Decode(name, cancellationToken);
            _decoded[name] = clip;
        }

        return clip;
    }
}
