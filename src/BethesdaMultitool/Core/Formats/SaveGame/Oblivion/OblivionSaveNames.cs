using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>Names the records of an Oblivion save: those the game made by the save, the others by a loaded plugin.</summary>
internal sealed class OblivionSaveNames(OblivionSaveContents contents, FormIdResolver? resolver = null,
    IReadOnlyList<string>? plugins = null, IReadOnlyDictionary<uint, PluginQuestTexts>? quests = null)
    : SaveRecordNames(contents.Origin, resolver, plugins, quests)
{
    private readonly Dictionary<uint, string> _made = contents.MadeRecords
        .Where(record => !string.IsNullOrEmpty(record.Name)).DistinctBy(record => record.FormId)
        .ToDictionary(record => record.FormId, record => contents.File.Words(record.Name!));

    public override string? Find(uint formId) => _made.GetValueOrDefault(formId) ?? base.Find(formId);
}
