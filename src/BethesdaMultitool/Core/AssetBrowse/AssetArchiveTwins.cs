using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The PlayStation 3 archive twins an Assets extraction keeps as stored: a <c>.ddx</c> whose 4-byte head is the
///     3PZO mark and whose <c>.dds</c> twin (the same folder and name, extension <c>.dds</c>, case ignored) is extracted
///     by the same run. Converting it would write a second <c>.dds</c> of that name, and the archive's own <c>.dds</c>
///     is a different picture (the New Vegas PS3 archive holds two such stems, <c>pipboyarm01</c> and its <c>_n</c>).
///     It is the old Archive Extractor's rule (<see cref="DdxBatchHelper.WithoutArchiveTwins" />) applied to the
///     selection before anything is written: an Xbox 360 <c>.ddx</c> with a twin, a <c>.ddx</c> without one, and one
///     whose head cannot be read are converted as before. Only a <c>.ddx</c> with a twin has its head read.
/// </summary>
internal static class AssetArchiveTwins
{
    /// <summary>The note a kept <c>.ddx</c>'s result carries: its path, then its twin's.</summary>
    internal const string NoteKey = "AssetExtract_ArchiveTwinKept";

    private const int HeadBytes = 4;

    /// <summary>The selected <c>.ddx</c> files to keep as stored, each with its selected <c>.dds</c> twin.</summary>
    /// <param name="selection">The selected files.</param>
    /// <param name="isPs3Container">Whether a <c>.ddx</c> opens with the 3PZO mark (<see cref="HeadReader" />).</param>
    /// <returns>Each kept <c>.ddx</c> node and its twin, by reference.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyDictionary<AssetNode, AssetNode> Find(IReadOnlyList<AssetNode> selection,
        Func<AssetNode, bool> isPs3Container)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(isPs3Container);
        return Pair<AssetNode>(selection, node => node.VirtualPath, isPs3Container, ReferenceEqualityComparer.Instance);
    }

    /// <summary>The same rule over an expanded archive's member paths.</summary>
    /// <param name="members">The member paths that will be extracted.</param>
    /// <param name="isPs3Container">Whether the <c>.ddx</c> at a path opens with the 3PZO mark.</param>
    /// <returns>Each kept <c>.ddx</c> path and its twin's path, case ignored.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyDictionary<string, string> FindMembers(IEnumerable<string> members,
        Func<string, bool> isPs3Container)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(isPs3Container);
        return Pair<string>(members, path => path, isPs3Container, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Reads a node's 4-byte head through the source's ranged reader; a source without one, or a head that cannot
    ///     be read, answers false, so the file is converted as before.
    /// </summary>
    /// <param name="files">The source the nodes belong to.</param>
    /// <returns>Whether a node opens with the 3PZO mark.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    internal static Func<AssetNode, bool> HeadReader(IGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var byPath = PathHeadReader(files);
        return node => byPath(node.VirtualPath);
    }

    /// <summary>The same read by virtual path.</summary>
    /// <param name="files">The source the paths belong to.</param>
    /// <returns>Whether the file at a path opens with the 3PZO mark.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    internal static Func<string, bool> PathHeadReader(IGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return path =>
        {
            try
            {
                return files.TryReadPrefix(path, HeadBytes) is { } read && Ps3TextureContainer.IsContainer(read.Data);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                              or ArgumentException or NotSupportedException)
            {
                return false;
            }
        };
    }

    /// <summary>Pairs each <c>.ddx</c> with the <c>.dds</c> of its folder and name, then keeps the 3PZO ones.</summary>
    private static Dictionary<T, T> Pair<T>(IEnumerable<T> items, Func<T, string> pathOf, Func<T, bool> isPs3Container,
        IEqualityComparer<T> comparer) where T : notnull
    {
        var list = items as IReadOnlyCollection<T> ?? items.ToArray();
        var dds = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in list)
        {
            if (Stem(pathOf(item), ".dds") is { } stem)
            {
                dds.TryAdd(stem, item);
            }
        }

        var kept = new Dictionary<T, T>(comparer);
        if (dds.Count == 0)
        {
            return kept;
        }

        foreach (var item in list)
        {
            if (Stem(pathOf(item), ".ddx") is { } stem && dds.TryGetValue(stem, out var twin) &&
                !kept.ContainsKey(item) && isPs3Container(item))
            {
                kept.Add(item, twin);
            }
        }

        return kept;
    }

    /// <summary>The path without its extension, with '/' separators, when it has the given extension; else null.</summary>
    private static string? Stem(string path, string extension) =>
        path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            ? path[..^extension.Length].Replace('\\', '/')
            : null;
}
