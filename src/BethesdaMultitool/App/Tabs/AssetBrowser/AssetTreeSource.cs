using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>
///     The opened source's fixed asset tree as Shared's tree pane reads it (<see cref="IBrowserTreeSource{TNode}" />):
///     the nodes the type filter admits, the source's export checks and its archives.
/// </summary>
/// <remarks>
///     A thin view over state <see cref="AssetBrowserTab" /> owns. The filter and the listed folder change while the
///     source stays bound, so they are read through getters each time the pane asks. Use on the UI thread.
/// </remarks>
internal sealed class AssetTreeSource : IBrowserTreeSource<AssetNode>
{
    private readonly Func<AssetNode, bool> _canOpen;
    private readonly Func<AssetNode, bool> _isCurrent;
    private readonly Func<AssetNode?> _listedLevel;
    private readonly AssetTreeSelection _selection;
    private readonly Func<AssetTreeVisibility?> _visibility;

    /// <summary>Views one prepared source.</summary>
    /// <param name="selection">The source's prepared checks and indices.</param>
    /// <param name="startsExpanded">Whether the root's folders show at once.</param>
    /// <param name="visibility">What the type filter admits, or null while it hides nothing.</param>
    /// <param name="listedLevel">The folder the gallery lists, or null before it lists one.</param>
    /// <param name="isCurrent">Whether a node still belongs to the attached source.</param>
    /// <param name="canOpen">Whether a node opens as a container now.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetTreeSource(AssetTreeSelection selection, bool startsExpanded, Func<AssetTreeVisibility?> visibility,
        Func<AssetNode?> listedLevel, Func<AssetNode, bool> isCurrent, Func<AssetNode, bool> canOpen)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(visibility);
        ArgumentNullException.ThrowIfNull(listedLevel);
        ArgumentNullException.ThrowIfNull(isCurrent);
        ArgumentNullException.ThrowIfNull(canOpen);
        _selection = selection;
        StartsExpanded = startsExpanded;
        _visibility = visibility;
        _listedLevel = listedLevel;
        _isCurrent = isCurrent;
        _canOpen = canOpen;
    }

    /// <inheritdoc />
    public AssetNode Root => _selection.Session.Root;

    /// <inheritdoc />
    public bool StartsExpanded { get; }

    /// <inheritdoc />
    public string SourceLabel => _selection.Session.SourceLabel;

    /// <inheritdoc />
    public int FileCount => _visibility()?.TotalFileCount ?? _selection.FileCount;

    /// <inheritdoc />
    public int ShownFileCount => _visibility()?.VisibleFileCount ?? _selection.FileCount;

    /// <inheritdoc />
    public AssetCheckSelection<AssetNode>? Checks => _selection.Checks;

    /// <inheritdoc />
    public AssetNode? ListedLevel => _listedLevel();

    /// <inheritdoc />
    public bool Contains(AssetNode node) => _isCurrent(node);

    /// <inheritdoc />
    public IReadOnlyList<AssetNode> Children(AssetNode node) => _visibility()?.VisibleChildren(node) ?? node.Children;

    /// <inheritdoc />
    public bool HasChildren(AssetNode node) => Children(node).Count > 0;

    /// <inheritdoc />
    public AssetNode? Parent(AssetNode node) => node.Parent;

    /// <inheritdoc />
    public string Name(AssetNode node) => node.Name;

    /// <inheritdoc />
    public string? Glyph(AssetNode node) => node.DisplayGlyph;

    /// <inheritdoc />
    public bool IsLevel(AssetNode node) => node.Kind == AssetNodeKind.Folder;

    /// <inheritdoc />
    public bool CanCheck(AssetNode node) => node.IsCheckable;

    /// <inheritdoc />
    public bool CanOpen(AssetNode node) => _canOpen(node);
}
