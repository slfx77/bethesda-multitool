using System.Globalization;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One script file below a Shadowkey application directory: its key (<see cref="ShadowkeyScriptFiles.Normalize" /> of
///     the relative path), the relative path as the install spells it (the ordinal-first spelling of the key), the virtual
///     path to read it by, its listed size, and the later spellings of the same key in ordinal order (they are not read).
/// </summary>
/// <param name="Key">The normalized relative path, for example <c>monsters\goblin.s</c>.</param>
/// <param name="RelativePath">The kept spelling, relative to the application directory.</param>
/// <param name="VirtualPath">The path the mounted install lists the file under.</param>
/// <param name="Size">The size the install lists.</param>
/// <param name="OtherSpellings">The other relative paths of the same key, in ordinal order; usually none.</param>
internal sealed record ShadowkeyScriptFile(
    string Key, string RelativePath, string VirtualPath, long Size, IReadOnlyList<string> OtherSpellings);

/// <summary>
///     The script files of a Shadowkey (2004, N-Gage) application directory, listed by the one rule every BMT path uses
///     (<see cref="ShadowkeyScriptFiles" />): a path below the directory counts when its character two before the end is
///     <c>'.'</c> (<see cref="ShadowkeyScriptFiles.LoadsScript" />), and two spellings of one key keep the ordinal-first
///     (<see cref="ShadowkeyScriptFiles.Index{T}" />). The scripts are byte text; the install's binary files are
///     LITTLE-endian (the N-Gage's ARM), which nothing here reads. Every file system lists a separator-normalized path
///     (backslashes), so the relative part is the listed path less the directory and one backslash.
///     <para>
///         Bounds: at most <see cref="MaximumScriptFiles" /> script files (retail 1,535, measured 2026-11-17); past it
///         the listing is refused rather than cut. <see cref="MaximumScriptBytes" /> is the most bytes a reader of one
///         script keeps (retail largest 21,784).
///     </para>
/// </summary>
internal static class ShadowkeyScriptInventory
{
    /// <summary>The most script files listed below one application directory.</summary>
    public const int MaximumScriptFiles = 65_536;

    /// <summary>The most bytes of one script file a reader keeps (1 MiB).</summary>
    public const int MaximumScriptBytes = 1024 * 1024;

    /// <summary>The script files below <paramref name="root" />, in ordinal order of their keys.</summary>
    /// <param name="install">The mounted install.</param>
    /// <param name="root">The application directory's virtual path (empty for the file system's root).</param>
    /// <param name="cancellationToken">Checked before each listed entry.</param>
    /// <returns>The files.</returns>
    /// <exception cref="InvalidDataException">More than <see cref="MaximumScriptFiles" /> script files.</exception>
    public static IReadOnlyList<ShadowkeyScriptFile> List(
        IGameFileSystem install, string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(root);
        return FromEntries(install.EnumerateFiles(), root, MaximumScriptFiles, cancellationToken);
    }

    /// <summary>The script files among <paramref name="entries" />, with the file bound given (tests reach it).</summary>
    /// <param name="entries">The install's listed entries.</param>
    /// <param name="root">The application directory's virtual path (empty for the file system's root).</param>
    /// <param name="maximumFiles">The most script files taken.</param>
    /// <param name="cancellationToken">Checked before each entry.</param>
    /// <returns>The files, in ordinal order of their keys.</returns>
    /// <exception cref="InvalidDataException">More than <paramref name="maximumFiles" /> script files.</exception>
    internal static IReadOnlyList<ShadowkeyScriptFile> FromEntries(
        IEnumerable<GameFileEntry> entries, string root, int maximumFiles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumFiles);
        cancellationToken.ThrowIfCancellationRequested();

        var prefix = root.Length == 0 ? string.Empty : root + "\\";
        var candidates = new List<(string RelativePath, GameFileEntry Entry)>();
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!entry.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = entry.Path[prefix.Length..];
            if (!ShadowkeyScriptFiles.LoadsScript(relative))
            {
                continue;
            }

            if (candidates.Count == maximumFiles)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"Shadowkey scripts: the application directory holds more than the {maximumFiles} script files the records take; refused rather than cut."));
            }

            candidates.Add((relative, entry));
        }

        var kept = ShadowkeyScriptFiles.Index(candidates.Select(static candidate => (candidate.RelativePath, candidate)),
            out _);

        var spellings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (relative, _) in candidates)
        {
            var key = ShadowkeyScriptFiles.Normalize(relative);
            if (!spellings.TryGetValue(key, out var list))
            {
                list = [];
                spellings.Add(key, list);
            }

            list.Add(relative);
        }

        var files = new List<ShadowkeyScriptFile>(kept.Count);
        foreach (var pair in kept.OrderBy(static item => item.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (relative, entry) = pair.Value;
            var others = spellings[pair.Key]
                .Where(spelling => !string.Equals(spelling, relative, StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            files.Add(new ShadowkeyScriptFile(pair.Key, relative, entry.Path, entry.Size, others));
        }

        return [.. files];
    }
}
