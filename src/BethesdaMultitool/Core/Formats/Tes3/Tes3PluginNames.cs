using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The plugin file names of a merged Morrowind (TES3) collection by load stamp (a synthetic FormID's high byte),
///     registered where a load order is merged: the CLI's Data Files folder (SemanticSourceSet.BuildMergedRecords:
///     source i is stamp i), the Data tab and the Dialogue tab (the primary is 0x00, load-order entry i is i + 1). A
///     collection nobody registered has no names, and a stamp is then shown as "load index N".
/// </summary>
internal static class Tes3PluginNames
{
    private static readonly ConditionalWeakTable<RecordCollection, string[]> Names = new();

    internal static void Register(RecordCollection records, string[] fileNamesByStamp)
    {
        Names.AddOrUpdate(records, fileNamesByStamp);
    }

    internal static string[]? Get(RecordCollection records)
    {
        return Names.TryGetValue(records, out var names) ? names : null;
    }
}
