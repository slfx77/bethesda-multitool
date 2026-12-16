using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     Names the records of a save from one loaded plugin. The save counts its plugins in its own order, so a record
///     is looked up by the plugin it comes from and its ID there.
/// </summary>
/// <param name="origin">The plugin a record of the save comes from and its ID inside it.</param>
/// <param name="resolver">The loaded plugin's names, or null when none is loaded.</param>
/// <param name="plugins">The loaded plugin's masters in their order and the plugin itself last.</param>
/// <param name="quests">The words of the loaded plugin's quests.</param>
internal class SaveRecordNames(Func<uint, (string Plugin, uint LocalId)?> origin, FormIdResolver? resolver,
    IReadOnlyList<string>? plugins, IReadOnlyDictionary<uint, PluginQuestTexts>? quests)
{
    /// <summary>The name of a record, or null when the loaded plugin does not hold it.</summary>
    public virtual string? Find(uint formId) =>
        resolver is not null && InPlugin(formId) is { } id ? resolver.GetBestNameWithRefChain(id) : null;

    /// <summary>The words of a quest, or null when the loaded plugin does not hold it.</summary>
    public PluginQuestTexts? FindQuest(uint formId) =>
        quests is not null && InPlugin(formId) is { } id ? quests.GetValueOrDefault(id) : null;

    /// <summary>The name with the ID behind it, the ID alone, or nothing for no record.</summary>
    public string Describe(uint formId) => formId == 0
        ? ""
        : Find(formId) is { } name ? $"{name} ({Fmt.FIdAlways(formId)})" : Fmt.FIdAlways(formId);

    /// <summary>The ID the loaded plugin has for a record of the save, or null when it knows no such plugin.</summary>
    private uint? InPlugin(uint formId)
    {
        if (plugins is null || origin(formId) is not { } found)
        {
            return null;
        }

        for (var index = 0; index < plugins.Count; index++)
        {
            if (plugins[index].Equals(found.Plugin, StringComparison.OrdinalIgnoreCase))
            {
                return ((uint)index << 24) | found.LocalId;
            }
        }

        return null;
    }
}
