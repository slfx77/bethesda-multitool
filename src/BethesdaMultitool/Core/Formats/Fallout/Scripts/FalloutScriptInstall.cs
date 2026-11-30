using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     The scripts of a Fallout (1997) or Fallout 2 (1998) install, read through the layered mount its profile
///     declares, so a loose file shadows <c>patch*.dat</c> shadows <c>master.dat</c> exactly as the game resolves it
///     (Fallout 1 Steam: 925 from MASTER.DAT plus 27 loose; Fallout 2 Steam: 998 from master.dat plus 445 from
///     patch000.dat). THE GAME IS THE INSTALL'S: the locator's profile chooses the opcode table, never the script. It
///     owns the mount and disposes it. Its reads are safe from several threads at once (the Dialogue view reads its
///     scripts in parallel): the mount reads from any thread by its contract, and the two caches, the list and the
///     message files, are filled under locks.
/// </summary>
internal sealed class FalloutScriptInstall : IDisposable
{
    /// <summary>The directory scripts live in.</summary>
    public const string ScriptDirectory = "SCRIPTS";

    /// <summary>The compiled script extension.</summary>
    public const string ScriptExtension = ".INT";

    private readonly IGameFileSystem _files;
    private readonly Dictionary<int, FalloutMessageFile?> _messages = [];
    private readonly Lock _messagesGate = new();
    private readonly Lock _listGate = new();
    private FalloutScriptList? _list;
    private bool _listRead;

    /// <summary>Wraps a mount the caller hands over; the install disposes it.</summary>
    /// <param name="game">Fallout1 or Fallout2 (any other throws before the mount is taken).</param>
    /// <param name="files">The install's mount.</param>
    public FalloutScriptInstall(BethesdaGame game, IGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _ = FalloutScriptOpcodeTable.For(game);
        Game = game;
        _files = files;
    }

    /// <summary>The game: the install's, never the scripts'.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install's <c>SCRIPTS.LST</c>, or null when it does not ship one; read once, under a lock.</summary>
    public FalloutScriptList? List
    {
        get
        {
            lock (_listGate)
            {
                if (!_listRead)
                {
                    _listRead = true;
                    var bytes = _files.TryReadAllBytes(FalloutScriptList.Path);
                    _list = bytes is null ? null : FalloutScriptList.Parse(bytes);
                }

                return _list;
            }
        }
    }

    /// <summary>What a listing of this install's scripts knows: the list and the message files.</summary>
    public FalloutScriptListingContext ListingContext => new() { List = List, Messages = MessagesFor };

    /// <summary>Opens an install root the classic locator identified.</summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="root">The install root (the directory holding MASTER.DAT).</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static FalloutScriptInstall Open(BethesdaGame game, string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _ = FalloutScriptOpcodeTable.For(game);
        return new FalloutScriptInstall(game,
            GameFileSystem.OpenGameRoot(GameProfiles.For(game), Path.GetFullPath(root)));
    }

    /// <summary>
    ///     Finds the Fallout install a path belongs to: an install root, its loose data directory (<c>DATA</c>), or
    ///     a file inside the install (a DAT archive, a loose <c>.MAP</c>), climbing at most as far as the locator does.
    /// </summary>
    /// <param name="path">A directory or a file.</param>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="root">The install root.</param>
    /// <returns>True when the path belongs to a Fallout or Fallout 2 install.</returns>
    public static bool TryLocate(string path, out BethesdaGame game, [NotNullWhen(true)] out string? root)
    {
        game = default;
        root = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var full = Path.GetFullPath(path);
        if (Directory.Exists(full))
        {
            if (IsFallout(ClassicGameLocator.DetectFromDirectory(full), out game))
            {
                root = full;
                return true;
            }

            // The loose data directory beside the DATs: DATA (Fallout) or data (Fallout 2).
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(full));
            if (parent is not null && ClassicGameLocator.DetectFromDirectory(parent) is { } profile
                                   && IsFallout(profile, out game)
                                   && string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(full)),
                                       profile.ClassicLooseRoot, StringComparison.OrdinalIgnoreCase))
            {
                root = parent;
                return true;
            }

            return false;
        }

        if (File.Exists(full) && ClassicGameLocator.DetectRootForFile(full) is { } found
                              && IsFallout(found.Profile, out game))
        {
            root = found.Root;
            return true;
        }

        return false;
    }

    /// <summary>The scripts the install resolves: <c>SCRIPTS\*.INT</c>, the winning copy of each, by stem.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The script files in ordinal stem order, ignoring case.</returns>
    public IReadOnlyList<FalloutScriptSourceFile> ListScripts(CancellationToken cancellationToken = default)
    {
        var scripts = new List<FalloutScriptSourceFile>();
        foreach (var entry in _files.EnumerateFiles(ScriptDirectory + "\\"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = EnginePath.DirectoryName(entry.Path);
            if (!string.Equals(directory, ScriptDirectory, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetExtension(entry.Path), ScriptExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = EnginePath.FileName(entry.Path);
            var stem = name[..^ScriptExtension.Length];
            if (stem.Length > 0)
            {
                scripts.Add(new FalloutScriptSourceFile(entry.Path, stem, entry.Source));
            }
        }

        return scripts.OrderBy(static script => script.Stem, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static script => script.Path, StringComparer.Ordinal).ToList();
    }

    /// <summary>Reads a script (or any file) through the mount.</summary>
    /// <param name="path">A data-relative path.</param>
    /// <returns>The bytes, or null when no layer holds a readable copy.</returns>
    public byte[]? Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _files.TryReadAllBytes(path);
    }

    /// <summary>
    ///     The files the mount resolves under a data-relative prefix, the winning copy of each (the message files'
    ///     records list <c>TEXT\ENGLISH</c> through it).
    /// </summary>
    /// <param name="prefix">A data-relative directory prefix (<c>TEXT\ENGLISH\</c>).</param>
    /// <returns>The entries, in the mount's order.</returns>
    public IEnumerable<GameFileEntry> EnumerateFiles(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        return _files.EnumerateFiles(prefix);
    }

    /// <summary>Reads and parses one script with the install's game.</summary>
    /// <param name="script">A script the install lists.</param>
    /// <param name="file">The script.</param>
    /// <param name="error">Why it could not be read.</param>
    /// <param name="walkStacks">
    ///     Passed to <see cref="FalloutScriptFile" />'s TryParse: false skips the stack walk
    ///     (<see cref="FalloutScriptStackWalk" />), so the script holds none of its conditions and no leaked result.
    ///     The Dialogue view passes false; every caller that leaves the default (true) reads exactly as before.
    /// </param>
    /// <returns>True when it was read.</returns>
    public bool TryReadScript(
        FalloutScriptSourceFile script, out FalloutScriptFile file, out string error, bool walkStacks = true)
    {
        ArgumentNullException.ThrowIfNull(script);
        var bytes = _files.TryReadAllBytes(script.Path);
        if (bytes is null)
        {
            file = null!;
            error = script.Path + ": no layer holds a readable copy.";
            return false;
        }

        return FalloutScriptFile.TryParse(bytes, EnginePath.FileName(script.Path), Game, out file, out error,
            walkStacks);
    }

    /// <summary>
    ///     The message file of a list number by the list rule (line n - 1), cached; null when none. Each list's file is
    ///     read once, under a lock (the list is taken first, under its own).
    /// </summary>
    /// <param name="listNumber">A message list number, 1-based.</param>
    /// <returns>The file, or null when no line stands for the list or its file is not shipped.</returns>
    public FalloutMessageFile? MessagesFor(int listNumber)
    {
        var list = List;
        lock (_messagesGate)
        {
            if (_messages.TryGetValue(listNumber, out var cached))
            {
                return cached;
            }

            var path = list?.MessageFileFor(listNumber);
            var bytes = path is null ? null : _files.TryReadAllBytes(path);
            var messages = bytes is null ? null : FalloutMessageFile.Parse(bytes, path!);
            _messages[listNumber] = messages;
            return messages;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _files.Dispose();
    }

    private static bool IsFallout(GameProfile? profile, out BethesdaGame game)
    {
        game = profile?.Game ?? default;
        return profile?.Game is BethesdaGame.Fallout1 or BethesdaGame.Fallout2;
    }
}
