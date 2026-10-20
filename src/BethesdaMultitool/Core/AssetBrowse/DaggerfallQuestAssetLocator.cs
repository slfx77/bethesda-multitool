using System.Buffers;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The quest leaf a DQST record names in an Explore tree: <see cref="Node" />, or <see cref="Ambiguous" /> when
///     several folders hold a quest of that name and nothing says which one the record was built from.
/// </summary>
/// <param name="Node">The leaf, or null when there is none or the match is ambiguous.</param>
/// <param name="Ambiguous">Whether more than one folder holds the quest.</param>
internal sealed record DaggerfallQuestNodeMatch(AssetNode? Node, bool Ambiguous)
{
    /// <summary>No folder holds the quest.</summary>
    internal static DaggerfallQuestNodeMatch None { get; } = new(null, false);
}

/// <summary>
///     Finds quest leaves and the files beside them in a source opening's fixed Explore tree, by name alone: no byte is
///     read, and the tree's own first-hit identity is kept (the builder drops later duplicates of a virtual path,
///     <see cref="AssetTreeBuilder.Build" />).
/// </summary>
/// <remarks>
///     Names compare ordinally without case (<see cref="VfsPath.Comparer" />). A file name that is not one plain
///     segment (a separator, a drive or stream colon, <c>.</c> or <c>..</c>) finds nothing, so a link can never reach
///     outside the quest's own folder.
/// </remarks>
internal static class DaggerfallQuestAssetLocator
{
    private static readonly char[] Separators = ['\\'];

    /// <summary>The characters a plain name never holds: backslash, slash, colon, NUL, star, question mark, the angle
    ///     brackets, pipe and the double quote.</summary>
    private static readonly SearchValues<char> Unsafe = SearchValues.Create("\\/:\0*?<>|\"");

    /// <summary>
    ///     The quest name of a DQST record (its editor id, the quest's name with letters and digits kept,
    ///     <c>DaggerfallRecordSource.BuildQuestRecord</c>), or null for any other object.
    /// </summary>
    /// <param name="record">A Data &gt; Records tree node's data object.</param>
    /// <returns>The quest name, or null.</returns>
    internal static string? QuestNameOf(object? record) =>
        record is GenericEsmRecord
        {
            RecordType: DaggerfallRecordSource.QuestRecordType, EditorId: { Length: > 0 } name
        }
            ? name
            : null;

    /// <summary>
    ///     The quest leaf a DQST record names: in the tree's root first (<c>name.QBN</c>, else <c>name.QRC</c>), where
    ///     a Daggerfall game-root opening puts ARENA2; else the one folder that holds the quest (its QBN, else its
    ///     QRC). A quest held by more than one folder is ambiguous and finds no leaf: the page never guesses between
    ///     them.
    /// </summary>
    /// <param name="root">The opening's tree root.</param>
    /// <param name="questName">The quest's name, without an extension.</param>
    /// <returns>The match.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static DaggerfallQuestNodeMatch FindQuest(AssetNode root, string questName)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(questName);
        if (!IsPlainName(questName) || questName.Contains('.', StringComparison.Ordinal))
            return DaggerfallQuestNodeMatch.None;
        var program = questName + ".QBN";
        var text = questName + ".QRC";
        if ((Child(root, program, folder: false) ?? Child(root, text, folder: false)) is { } atRoot)
            return new DaggerfallQuestNodeMatch(atRoot, false);

        // One iterative walk of the immutable tree; a second folder holding the quest settles it as ambiguous.
        AssetNode? found = null;
        var pending = new Stack<AssetNode>();
        PushFolders(pending, root);
        while (pending.TryPop(out var folder))
        {
            if ((Child(folder, program, folder: false) ?? Child(folder, text, folder: false)) is { } hit)
            {
                if (found is not null)
                    return new DaggerfallQuestNodeMatch(null, true);
                found = hit;
            }

            PushFolders(pending, folder);
        }

        return found is null ? DaggerfallQuestNodeMatch.None : new DaggerfallQuestNodeMatch(found, false);
    }

    /// <summary>
    ///     The leaf at a virtual path: every segment but the last a folder, the last a file (a folder or an actor finds
    ///     nothing).
    /// </summary>
    /// <param name="root">The opening's tree root.</param>
    /// <param name="virtualPath">The leaf's virtual path (either separator).</param>
    /// <returns>The leaf, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static AssetNode? FindLeaf(AssetNode root, string virtualPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(virtualPath);
        var segments = VfsPath.Normalize(virtualPath).Split(Separators);
        var cursor = root;
        for (var index = 0; index < segments.Length; index++)
        {
            if (segments[index].Length == 0 ||
                Child(cursor, segments[index], folder: index < segments.Length - 1) is not { } next)
                return null;
            cursor = next;
        }

        return cursor;
    }

    /// <summary>
    ///     A file beside a quest: <paramref name="fileName" /> in the quest leaf's own folder, as the fixed tree lists
    ///     it.
    /// </summary>
    /// <param name="root">The opening's tree root.</param>
    /// <param name="questPath">The quest leaf's virtual path.</param>
    /// <param name="fileName">One plain file name (<c>ANIM0007.VID</c>).</param>
    /// <returns>The leaf, or null when the folder does not list it or the name is not one plain segment.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static AssetNode? FindSibling(AssetNode root, string questPath, string fileName)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(questPath);
        ArgumentNullException.ThrowIfNull(fileName);
        if (!IsPlainName(fileName))
            return null;
        var parent = DaggerfallQuestPreviewIndex.ParentOf(VfsPath.Normalize(questPath));
        return FindLeaf(root, Join(parent, fileName));
    }

    /// <summary>
    ///     A direct child by name: a folder, or a file (never an actor, which the fixed tree does not hold).
    /// </summary>
    private static AssetNode? Child(AssetNode parent, string name, bool folder)
    {
        foreach (var child in parent.Children)
        {
            if (child.Kind != AssetNodeKind.Actor && (child.Kind == AssetNodeKind.Folder) == folder &&
                VfsPath.Comparer.Equals(child.Name, name))
                return child;
        }

        return null;
    }

    private static void PushFolders(Stack<AssetNode> pending, AssetNode parent)
    {
        foreach (var child in parent.Children)
        {
            if (child.Kind == AssetNodeKind.Folder)
                pending.Push(child);
        }
    }

    private static bool IsPlainName(string name) =>
        name.Length > 0 && name is not ("." or "..") && name.AsSpan().IndexOfAny(Unsafe) < 0 && !name.Any(char.IsControl);

    /// <summary>A name below a folder's virtual path; the root's children carry no prefix.</summary>
    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "\\" + name;
}
