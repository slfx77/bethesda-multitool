using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The text <c>classic text</c> prints for a Fallout (1997) or Fallout 2 (1998) install (F12-TEXT): every message
///     file of a folder under <c>TEXT\ENGLISH</c> (<c>DIALOG</c> and <c>GAME</c> in the shipped builds), the winning copy
///     of each through the install's layered mount, so a loose file shadows <c>patch*.dat</c> shadows the master archive
///     as the game resolves it. The files are the ones the message-file records list (the rule of
///     <see cref="FalloutMessageRecordSource" />: a path of exactly four parts under <c>TEXT\ENGLISH</c> whose name ends
///     in <c>.MSG</c>, ignoring case; a file one folder deeper and any other name are not message files), in path order
///     ignoring case, then ordinal. Each entry is a <see cref="FalloutMessageLine" />, in file order, every copy of a
///     repeated number included.
///     <para>
///         Measured with a read-only Python reading of the installs, written for this package
///         (TestOutput/matrix-plan-20261116/F12-TEXT/measure/m1_msg_census.py, its own DAT readers): DIALOG 621 files and
///         23,126 entries on the Fallout CD and on Steam, 802 files and 49,883 entries on the Fallout 2 CD, 49,886 on
///         Steam; GAME 27 files and 13,064 entries, 28 and 13,281, 31 and 19,236, 32 and 19,328.
///     </para>
/// </summary>
internal static class FalloutTextDump
{
    /// <summary>
    ///     The message files of an install, in path order, each read when the enumeration reaches it (a reader that
    ///     stops early reads no more).
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="cancellationToken">Cancels the listing and the reading.</param>
    /// <returns>The files; one no layer reads has no lines.</returns>
    public static IEnumerable<FalloutTextDumpFile> Files(FalloutScriptInstall install,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        return Read(install, Paths(install, cancellationToken), cancellationToken);
    }

    /// <summary>The message files' paths and winning layers, in path order; nothing is read.</summary>
    /// <param name="install">The install.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>Each file's path as the mount spells it, and the name of the layer it comes from.</returns>
    public static IReadOnlyList<(string Path, string Layer)> Paths(FalloutScriptInstall install,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var extension = FalloutMessageRecordSource.Extension;
        var files = new List<(string Path, string Layer)>();
        foreach (var entry in install.EnumerateFiles(FalloutMessageRecordSource.TextDirectory + "\\"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parts = entry.Path.Split('\\');
            if (parts.Length == 4 && parts[3].Length > extension.Length &&
                parts[3].EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parts[0] + "\\" + parts[1], FalloutMessageRecordSource.TextDirectory,
                    StringComparison.OrdinalIgnoreCase))
            {
                files.Add((entry.Path, FalloutScriptRecordSource.LayerName(entry.Source)));
            }
        }

        return
        [
            .. files.OrderBy(static file => file.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static file => file.Path, StringComparer.Ordinal)
        ];
    }

    private static IEnumerable<FalloutTextDumpFile> Read(FalloutScriptInstall install,
        IReadOnlyList<(string Path, string Layer)> paths, CancellationToken cancellationToken)
    {
        foreach (var (path, layer) in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = install.Read(path);
            yield return new FalloutTextDumpFile(path, layer,
                bytes is null ? null : FalloutMessageLine.Of(FalloutMessageFile.ReadEntries(bytes)));
        }
    }
}

/// <summary>One message file of a Fallout install, as <c>classic text</c> prints it (<see cref="FalloutTextDump" />).</summary>
/// <param name="Path">The file's data-relative path, as the mount spells it.</param>
/// <param name="Layer">The name of the layer its winning copy comes from (a DAT archive, or the loose data folder).</param>
/// <param name="Lines">Its entries in file order, or null when no layer holds a readable copy.</param>
internal sealed record FalloutTextDumpFile(string Path, string Layer, IReadOnlyList<FalloutMessageLine>? Lines)
{
    /// <summary>Whether the file's path holds the filter, ignoring case: then every line of it is printed.</summary>
    /// <param name="filter">The filter, or null for none.</param>
    /// <returns>True when a filter is given and the path holds it.</returns>
    public bool PathMatches(string? filter)
    {
        return !string.IsNullOrEmpty(filter) && Path.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }
}
