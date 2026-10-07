namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Decides what an asset's context menu can copy, in menu order, without touching the clipboard or any
///     WinUI type, so the menu's contents are testable while the menu itself stays in the GUI.
/// </summary>
internal static class AssetCopyCommands
{
    /// <summary>The resource key of "Copy file name".</summary>
    internal const string CopyNameKey = "AssetGallery_CopyName";

    /// <summary>The resource key of "Copy relative path".</summary>
    internal const string CopyPathKey = "AssetGallery_CopyPath";

    /// <summary>
    ///     The file name, then the path relative to the opened source (the path the gallery's tooltip shows). The
    ///     source root has no relative path, so it offers its name only.
    /// </summary>
    /// <param name="node">The asset the menu was opened on.</param>
    /// <returns>The copy actions in menu order.</returns>
    internal static IReadOnlyList<AssetCopyCommand> For(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var commands = new List<AssetCopyCommand>(2) { new(CopyNameKey, node.Name) };
        if (node.VirtualPath.Length > 0)
        {
            commands.Add(new AssetCopyCommand(CopyPathKey, node.VirtualPath));
        }

        return commands.AsReadOnly();
    }
}
