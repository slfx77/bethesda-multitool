namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The Assets extraction's destination folder as the workflow settings keep it, beside the gallery's Include
///     subfolders choice (<see cref="AssetGalleryRecursion" />): the folder last chosen, so a later extraction asks for
///     none. A stored value that is not a full path, or a folder that no longer exists, reads as none: the folder is
///     then asked for when the extraction starts.
/// </summary>
internal static class AssetExtractionDestination
{
    /// <summary>The workflow-settings key.</summary>
    internal const string SettingsKey = "assets.extraction.destination";

    /// <summary>Reads the kept folder.</summary>
    /// <param name="values">The workflow settings as stored; unknown keys are ignored.</param>
    /// <returns>The folder, or null when none is kept or it is no usable folder now.</returns>
    /// <exception cref="ArgumentNullException">The values are null.</exception>
    internal static string? Parse(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.TryGetValue(SettingsKey, out var folder) ? Usable(folder) : null;
    }

    /// <summary>A folder as an extraction can write to it now: a full path to a folder that exists.</summary>
    /// <param name="folder">The folder, or null.</param>
    /// <returns>The folder unchanged, or null.</returns>
    internal static string? Usable(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder) && Directory.Exists(folder)
            ? folder
            : null;

    /// <summary>The one setting the folder persists.</summary>
    /// <param name="folder">The folder, or null to remove the setting.</param>
    /// <returns>The key and its value; a null value removes the key (WorkflowSettingsStore.Set).</returns>
    internal static KeyValuePair<string, string?> ToSetting(string? folder) => new(SettingsKey, folder);
}
