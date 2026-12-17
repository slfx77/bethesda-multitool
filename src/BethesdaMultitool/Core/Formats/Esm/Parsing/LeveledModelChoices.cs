using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     What the leveled lists that Fallout 76 and Starfield place on their maps show. The game puts one of the list's
///     entries where the list stands; the model in the list's own record is the editor's preview, often a marker.
///     Here a reference shows one of the entries that carry no condition, the same one every time. A list without such
///     an entry shows its own model.
/// </summary>
internal sealed class LeveledModelChoices
{
    private const int MostChoices = 32;

    private readonly Dictionary<uint, LeveledModel[]> _choices = [];

    /// <summary>Finds what each list with a model of its own can show.</summary>
    /// <param name="lists">Every leveled list, by its FormID.</param>
    /// <param name="models">The models of the base records, by FormID.</param>
    /// <param name="bounds">The bounds of the base records, by FormID.</param>
    internal static LeveledModelChoices Build(
        IReadOnlyDictionary<uint, LeveledModelList> lists,
        Dictionary<uint, string> models,
        Dictionary<uint, ObjectBounds> bounds)
    {
        var result = new LeveledModelChoices();
        var found = new List<LeveledModel>();
        var visited = new HashSet<uint>();
        foreach (var (formId, list) in lists)
        {
            if (list.Preview is not { } preview)
            {
                continue;
            }

            found.Clear();
            visited.Clear();
            Collect(formId);
            result._choices[formId] = found.Count > 0 ? [.. found] : [preview];
        }

        return result;

        void Collect(uint formId)
        {
            if (!visited.Add(formId))
            {
                return;
            }

            foreach (var entry in lists[formId].Entries)
            {
                if (found.Count == MostChoices)
                {
                    return;
                }

                if (lists.ContainsKey(entry))
                {
                    Collect(entry);
                }
                else if (models.TryGetValue(entry, out var path) &&
                         !found.Exists(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add(new LeveledModel(path, bounds.GetValueOrDefault(entry)));
                }
            }
        }
    }

    /// <summary>The model one reference to a list shows, or null when the base is not such a list.</summary>
    /// <param name="baseFormId">The reference's base record.</param>
    /// <param name="referenceFormId">The reference, which settles the choice.</param>
    internal LeveledModel? For(uint baseFormId, uint referenceFormId)
    {
        return _choices.TryGetValue(baseFormId, out var choices)
            ? choices[(int)(referenceFormId % (uint)choices.Length)]
            : null;
    }
}
