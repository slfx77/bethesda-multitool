using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>Names the records of a Skyrim or Fallout 4 save from one loaded plugin.</summary>
/// <param name="contents">The save.</param>
/// <param name="resolver">The loaded plugin's names, or null when none is loaded.</param>
/// <param name="plugins">The loaded plugin's masters in their order and the plugin itself last.</param>
/// <param name="quests">The words of the loaded plugin's quests.</param>
internal sealed class PluginSaveNames(PluginSaveContents contents, FormIdResolver? resolver = null,
    IReadOnlyList<string>? plugins = null, IReadOnlyDictionary<uint, PluginQuestTexts>? quests = null)
    : SaveRecordNames(contents.Origin, resolver, plugins, quests)
{
    public string? Find(SaveRefId record) => Find(contents.Resolve(record));

    /// <summary>The name with the ID behind it, the ID alone, or nothing for no record.</summary>
    public string Describe(SaveRefId? record) =>
        record is { IsNull: false } found ? Describe(contents.Resolve(found)) : "";

    public string Describe(IEnumerable<SaveRefId> records) => string.Join("; ", records.Select(id => Describe(id)));
}
