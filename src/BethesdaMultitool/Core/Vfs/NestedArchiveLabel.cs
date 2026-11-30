using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     The source label (<see cref="GameFileEntry.Source" />) a file system gives a layer it reads IN PLACE inside a
///     container file: the container's label, which is its full path, then <c>!</c>, then the member as the container
///     lists it. A verified Morrowind installer set names its nested BSAs so
///     (<c>...\data1.hdr!Data Files\Morrowind.bsa</c>, MorrowindInstallerFileSystem.OpenArchive). Such a label names no
///     file on disk: a reader that needs the layer's companions opens the container's own mount
///     (<see cref="GameFileSystem.OpenArchive" /> of <see cref="TryGetContainer" />'s answer), never the label.
/// </summary>
internal static class NestedArchiveLabel
{
    /// <summary>The character between the container and the member.</summary>
    internal const char Separator = '!';

    /// <summary>The label of <paramref name="member" /> read in place inside <paramref name="container" />.</summary>
    /// <param name="container">The container's label (its full path).</param>
    /// <param name="member">The member's path as the container lists it.</param>
    /// <returns>The nested label.</returns>
    internal static string Format(string container, string member)
    {
        ArgumentException.ThrowIfNullOrEmpty(container);
        ArgumentException.ThrowIfNullOrEmpty(member);
        return container + Separator + member;
    }

    /// <summary>
    ///     The container of a nested label: the longest prefix that ends just before a <c>!</c>, is fully qualified and
    ///     is an existing FILE, with a member after it. A folder name may hold a <c>!</c> of its own, so the label is
    ///     cut at the last separator whose prefix is a file, never simply at the first. A plain path (an archive or a
    ///     loose root, which exists as itself), a label whose container has gone, and a prefix that is a directory give
    ///     false.
    /// </summary>
    /// <param name="label">A winning layer's source label.</param>
    /// <param name="container">The container file's path, or null.</param>
    /// <returns>Whether the label names a member read in place inside an existing container file.</returns>
    internal static bool TryGetContainer(string label, [NotNullWhen(true)] out string? container)
    {
        ArgumentNullException.ThrowIfNull(label);
        container = null;
        for (var cut = label.LastIndexOf(Separator); cut > 0; cut = label.LastIndexOf(Separator, cut - 1))
        {
            var prefix = label[..cut];
            if (cut + 1 < label.Length && Path.IsPathFullyQualified(prefix) && File.Exists(prefix))
            {
                container = prefix;
                return true;
            }
        }

        return false;
    }
}
