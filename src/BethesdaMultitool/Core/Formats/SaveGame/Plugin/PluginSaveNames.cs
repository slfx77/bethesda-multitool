using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     Names the records of a save from one loaded plugin. The save counts its plugins in its own order, so a record
///     is looked up by the plugin it comes from and its ID there.
/// </summary>
/// <param name="contents">The save.</param>
/// <param name="resolver">The loaded plugin's names, or null when none is loaded.</param>
/// <param name="plugins">The loaded plugin's masters in their order and the plugin itself last.</param>
/// <param name="quests">The words of the loaded plugin's quests.</param>
internal sealed class PluginSaveNames(PluginSaveContents contents, FormIdResolver? resolver = null,
    IReadOnlyList<string>? plugins = null, IReadOnlyDictionary<uint, PluginQuestTexts>? quests = null)
{
    /// <summary>The name of a record, or null when the loaded plugin does not hold it.</summary>
    public string? Find(uint formId) =>
        resolver is not null && InPlugin(formId) is { } id ? resolver.GetBestNameWithRefChain(id) : null;

    public string? Find(SaveRefId record) => Find(contents.Resolve(record));

    /// <summary>The words of a quest, or null when the loaded plugin does not hold it.</summary>
    public PluginQuestTexts? FindQuest(uint formId) =>
        quests is not null && InPlugin(formId) is { } id ? quests.GetValueOrDefault(id) : null;

    /// <summary>The name with the ID behind it, the ID alone, or nothing for no record.</summary>
    public string Describe(SaveRefId? record)
    {
        if (record is not { IsNull: false } found)
        {
            return "";
        }

        var id = contents.Resolve(found);
        return Find(id) is { } name ? $"{name} ({Fmt.FIdAlways(id)})" : Fmt.FIdAlways(id);
    }

    public string Describe(IEnumerable<SaveRefId> records) => string.Join("; ", records.Select(id => Describe(id)));

    /// <summary>The ID the loaded plugin has for a record of the save, or null when it knows no such plugin.</summary>
    private uint? InPlugin(uint formId)
    {
        if (plugins is null || contents.Origin(formId) is not { } origin)
        {
            return null;
        }

        for (var index = 0; index < plugins.Count; index++)
        {
            if (plugins[index].Equals(origin.Plugin, StringComparison.OrdinalIgnoreCase))
            {
                return ((uint)index << 24) | origin.LocalId;
            }
        }

        return null;
    }
}
