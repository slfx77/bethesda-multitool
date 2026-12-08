namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>
///     The plugins the Dialogue audio box's Plugins list offers and which of them are checked: Find audio searches
///     the voice folders of the checked ones (<see cref="DialogueAudioSearch" />). Every plugin starts checked. A check
///     the user clears stays cleared while the list stays the same (another response of the same load order); a
///     different list starts all checked again. Immutable: each change returns a new value.
/// </summary>
internal sealed class DialogueAudioPluginChecks
{
    private readonly HashSet<string> _unchecked;

    private DialogueAudioPluginChecks(IReadOnlyList<string> plugins, HashSet<string> uncheckedPlugins)
    {
        Plugins = plugins;
        _unchecked = uncheckedPlugins;
    }

    /// <summary>No plugin offered.</summary>
    internal static DialogueAudioPluginChecks None { get; } =
        new([], new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The plugins offered, in the list's order.</summary>
    internal IReadOnlyList<string> Plugins { get; }

    /// <summary>The checked plugins, in the list's order.</summary>
    internal IReadOnlyList<string> Checked => Plugins.Where(plugin => !_unchecked.Contains(plugin)).ToArray();

    /// <summary>Whether the list offers <paramref name="plugin" /> and it is checked.</summary>
    internal bool IsChecked(string plugin) =>
        Plugins.Contains(plugin, StringComparer.OrdinalIgnoreCase) && !_unchecked.Contains(plugin);

    /// <summary>
    ///     These checks for <paramref name="plugins" />: this same value when the list is the same (case ignored),
    ///     else the new list with every plugin checked.
    /// </summary>
    internal DialogueAudioPluginChecks For(IReadOnlyList<string> plugins)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        return Plugins.SequenceEqual(plugins, StringComparer.OrdinalIgnoreCase)
            ? this
            : new DialogueAudioPluginChecks(plugins.ToArray(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>These checks with <paramref name="plugin" /> checked or cleared; a plugin not offered changes nothing.</summary>
    internal DialogueAudioPluginChecks With(string plugin, bool isChecked)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (!Plugins.Contains(plugin, StringComparer.OrdinalIgnoreCase) || IsChecked(plugin) == isChecked)
        {
            return this;
        }

        var cleared = new HashSet<string>(_unchecked, StringComparer.OrdinalIgnoreCase);
        if (isChecked)
        {
            cleared.Remove(plugin);
        }
        else
        {
            cleared.Add(plugin);
        }

        return new DialogueAudioPluginChecks(Plugins, cleared);
    }
}
