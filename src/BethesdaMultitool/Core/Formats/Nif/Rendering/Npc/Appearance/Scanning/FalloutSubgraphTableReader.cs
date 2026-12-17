// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Reads the subgraph table and the keywords of a Fallout 4 or 76 race or person.</summary>
internal static class FalloutSubgraphTableReader
{
    /// <summary>Reads a race's own subgraph entries in record order; SRAF (role, perspective) closes each.</summary>
    internal static IReadOnlyList<FalloutSubgraph> Read(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian,
        List<string> issues)
    {
        var entries = new List<FalloutSubgraph>();
        List<uint> actor = [], target = [];
        List<string> folders = [];
        string? graph = null;
        var open = false;
        foreach (var field in fields)
        {
            switch (field.Signature)
            {
                case "SAKD" or "STKD" when field.Data.Length == 4:
                    (field.Signature == "SAKD" ? actor : target).Add(BinaryUtils.ReadUInt32(field.Data, 0, bigEndian));
                    open = true;
                    break;
                case "SGNM":
                    graph = EsmRecordParser.GetSubrecordString(field);
                    open = true;
                    break;
                case "SAPT":
                    if (EsmRecordParser.GetSubrecordString(field) is { } folder)
                    {
                        folders.Add(folder);
                    }
                    open = true;
                    break;
                case "SRAF" when field.Data.Length == 4:
                    entries.Add(new FalloutSubgraph(actor, target, graph, folders,
                        BinaryUtils.ReadUInt16(field.Data, 0, bigEndian), BinaryUtils.ReadUInt16(field.Data, 2, bigEndian) != 0));
                    (actor, target, folders, graph, open) = ([], [], [], null, false);
                    break;
                case "SAKD" or "STKD" or "SRAF":
                    issues.Add($"Fallout 4 RACE subgraph field {field.Signature} is incomplete.");
                    break;
            }
        }
        if (open)
        {
            issues.Add("Fallout 4 RACE subgraph table ends inside an entry.");
        }
        return entries;
    }

    /// <summary>Reads a keyword list (KWDA), or none when the record has no complete one.</summary>
    internal static IReadOnlyList<uint> Keywords(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian)
    {
        var field = fields.FirstOrDefault(static field => field.Signature == "KWDA" && field.Data.Length % 4 == 0);
        if (field is null)
        {
            return [];
        }
        var keywords = new uint[field.Data.Length / 4];
        for (var i = 0; i < keywords.Length; i++)
        {
            keywords[i] = BinaryUtils.ReadUInt32(field.Data, i * 4, bigEndian);
        }
        return keywords;
    }
}
