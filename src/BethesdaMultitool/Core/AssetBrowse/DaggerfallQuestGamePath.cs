namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The names a Daggerfall quest page shows for a file it read: the folder or archive the read came from, named by its
///     own last name (<c>ARENA2</c>, <c>PACKED.DAT</c>), then the entry's path inside it as the source lists it. Nothing
///     above the source's last name is shown, so a page never prints a drive or a user folder.
/// </summary>
/// <remarks>
///     A component's <see cref="DaggerfallQuestComponent.ActualSource" /> is a location on this computer (the mount's
///     folder or archive file); <see cref="DaggerfallQuestComponent.ActualPath" /> and
///     <see cref="DaggerfallQuestComponent.VirtualPath" /> are paths inside the opened source. The separator is the
///     backslash FALL.EXE's own paths use. Both separators are split on, so a source written either way gives the same
///     names on every platform.
/// </remarks>
internal static class DaggerfallQuestGamePath
{
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    ///     The file's path as the page shows it: the source's last name, then the entry's path, for example
    ///     <c>ARENA2\COUNT.DAT</c>.
    /// </summary>
    /// <param name="component">A component read from the source.</param>
    /// <returns>The path; the entry's path alone when the component names no source.</returns>
    /// <exception cref="ArgumentNullException">The component is null.</exception>
    internal static string Of(DaggerfallQuestComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return Join(LastName(component.ActualSource), Segments(component.ActualPath ?? component.VirtualPath));
    }

    /// <summary>
    ///     The folder or archive the file was read from, as the page shows it: the source's last name, then the folders of
    ///     the entry's path, for example <c>ARENA2</c>.
    /// </summary>
    /// <param name="component">A component read from the source.</param>
    /// <returns>The name; <see cref="Of" /> when neither the source nor the entry's path names a folder.</returns>
    /// <exception cref="ArgumentNullException">The component is null.</exception>
    internal static string FolderOf(DaggerfallQuestComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var entry = Segments(component.ActualPath ?? component.VirtualPath);
        var folder = Join(LastName(component.ActualSource), entry.Length > 0 ? entry[..^1] : entry);
        return folder.Length > 0 ? folder : Of(component);
    }

    /// <summary>The last name of a location on this computer, or null for none.</summary>
    private static string? LastName(string? location)
    {
        if (location is null)
        {
            return null;
        }

        var segments = Segments(location);
        return segments.Length > 0 ? segments[^1] : null;
    }

    private static string[] Segments(string? path)
    {
        return path is null ? [] : path.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Join(string? first, string[] rest)
    {
        return string.Join('\\', first is null ? rest : rest.Prepend(first));
    }
}
