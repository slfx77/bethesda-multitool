namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The gallery's "Include subfolders" choice as the workflow settings keep it, beside the view mode and the
///     Details sort: on unless the store says exactly "false". It is written only when the user changes it.
/// </summary>
internal static class AssetGalleryRecursion
{
    /// <summary>The workflow-settings key, beside <c>Browser.Assets.Images.ViewMode</c>.</summary>
    internal const string SettingsKey = "Browser.Assets.Images.Recursive";

    private const string OffText = "false";
    private const string OnText = "true";

    /// <summary>Reads the stored choice; absent, malformed or any other spelling is on.</summary>
    /// <param name="values">The workflow settings as stored; unknown keys are ignored.</param>
    /// <returns>Whether the gallery includes subfolders.</returns>
    internal static bool Parse(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return !(values.TryGetValue(SettingsKey, out var text) &&
                 string.Equals(text, OffText, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Whether the choice changes what a scope lists, so the box is shown: a scope with a folder child. A folder
    ///     (or a source's root, an opened archive's included) without one lists the same either way, and a plugin
    ///     whose actors are listed holds no folder (actors are not its children), so the box is hidden there; its
    ///     value is kept and applies again at the next scope with a subfolder.
    /// </summary>
    /// <param name="scope">The gallery's scope (AssetGalleryProjection.Folder), or null before one is shown.</param>
    /// <returns>True when the scope has a folder child.</returns>
    internal static bool AppliesTo(AssetNode? scope)
    {
        if (scope is null)
        {
            return false;
        }

        foreach (var child in scope.Children)
        {
            if (child.Kind == AssetNodeKind.Folder)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The one setting the choice persists: <c>true</c> or <c>false</c>.</summary>
    /// <param name="recursive">Whether the gallery includes subfolders.</param>
    /// <returns>The key and its value.</returns>
    internal static KeyValuePair<string, string> ToSetting(bool recursive) =>
        new(SettingsKey, recursive ? OnText : OffText);
}
