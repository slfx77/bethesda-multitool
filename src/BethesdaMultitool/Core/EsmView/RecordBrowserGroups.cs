using System.Collections;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.EsmView;

internal static class RecordBrowserGroups
{
    /// <summary>
    ///     Takes the schema rows for a browser group and retains any typed records without a matching Form ID.
    ///     Taking the group also removes its schema rows from the Other Records list.
    /// </summary>
    internal static IList TakeSchemaPreferred<T>(Dictionary<string, IList> byType, string signature,
        List<T> typed, Func<T, uint> formId) where T : class
    {
        if (!byType.Remove(signature, out var schema) || schema.Count == 0)
        {
            return typed;
        }

        if (typed.Count == 0)
        {
            return schema;
        }

        var schemaIds = schema.Cast<GenericEsmRecord>()
            .Select(record => record.FormId)
            .Where(id => id != 0)
            .ToHashSet();
        return schema.Cast<object>()
            .Concat(typed.Where(record => !schemaIds.Contains(formId(record))))
            .ToList();
    }
}
