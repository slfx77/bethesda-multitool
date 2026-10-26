using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Actors;

internal sealed partial class ActorInspector
{
    private readonly Dictionary<uint, GenericEsmRecord> _oblivionRecords = [];

    // Only retain identities here. Lazy file-backed trees are read for the selected actor during Inspect.
    private void IndexOblivionInventory(RecordCollection records)
    {
        if (records.Game != BethesdaGame.Oblivion) return;
        foreach (var record in records.GenericRecords) _oblivionRecords[record.FormId] = record;
    }

    /// <summary>Captures TES4 inventory declarations without interpreting its actor fields as Fallout layouts.</summary>
    private ActorInspection InspectOblivionNpc(GenericEsmRecord npc, ushort? level, uint? seed, CancellationToken token)
    {
        var reader = new OblivionInventoryReader(this, npc.FormId, token);
        reader.Read(npc);
        IReadOnlyList<ActorInventoryEntry> rows = reader.Rows;
        ActorInventoryGeneration? generation = null;
        var notice = reader.Notice;
        if (seed is { } value)
        {
            var index = new ActorInventoryIndex(_records, token);
            var generator = new ActorInventoryGenerator(_records, reader.Lists, index, npc.FormId, npc.FormId,
                level!.Value, value, token, reader.Refusals);
            var generated = generator.Generate(reader.Inventory, notice);
            rows = generated.Rows;
            generation = generated.Generation;
            notice = generated.Notice;
        }
        token.ThrowIfCancellationRequested();
        return new ActorInspection(npc.FormId, npc.FullName ?? npc.EditorId ?? Name(npc.FormId), "NPC_", [],
            WithInventoryProvenance(rows, token), notice)
        {
            Game = BethesdaGame.Oblivion, Generation = generation, TemplateSemantics = "OblivionAuthoredOnly",
            Masters = _identity.Masters, IsPartialCapture = _identity.IsPartialCapture,
            DefiningPlugin = _identity.Owner(npc.FormId), WinningPlugin = _identity.ResolveWinningPlugin?.Invoke(npc.FormId)
        };
    }

    /// <summary>One bounded source read; returned inventory/list values never retain the lazy decoder.</summary>
    private sealed class OblivionInventoryReader(ActorInspector inspector, uint actor, CancellationToken token)
    {
        private readonly HashSet<uint> _ancestors = [];
        private int _work;
        internal List<InventoryItem> Inventory { get; } = [];
        internal List<ActorInventoryEntry> Rows { get; } = [];
        internal Dictionary<uint, LeveledListRecord> Lists { get; } = [];
        internal Dictionary<uint, string> Refusals { get; } = [];
        internal string? Notice { get; private set; }

        internal void Read(GenericEsmRecord npc)
        {
            if (inspector._identity.IsPartialCapture || Map(actor, 0) is null)
            { Notice = "SchemaNamespaceUnavailable"; return; }
            var fields = Fields(npc);
            foreach (var field in fields)
            {
                if (!Spend()) break;
                if (field.Signature != "CNTO") continue;
                if (Reference(field, npc.FormId) is not { } item ||
                    Int(ChildByLabel(field, "Count")) is not { } count || count is < int.MinValue or > int.MaxValue)
                { Notice ??= "SchemaInventoryPartial"; continue; }
                Inventory.Add(new InventoryItem(item, (int)count));
            }
            // TES4 has no CNTO ownership extension. Do not strip an unknown extension and equip an ownerless item.
            if (fields.Any(field => field.Signature == "COED"))
            { Inventory.Clear(); Notice ??= "SchemaInventoryPartial"; }
            foreach (var item in Inventory) Expand(item.ItemFormId, item.Count, null, 0);
        }

        private void Expand(uint id, long count, ushort? level, int depth)
        {
            if (!Spend()) return;
            if (Rows.Count == MaximumRows) { Notice = "Truncated"; return; }
            var rowIndex = Rows.Count;
            Rows.Add(new ActorInventoryEntry(id, inspector.Name(id), count, actor, depth,
                depth == 0 ? "Authored" : "DeclaredCandidate", level));
            if (!inspector._oblivionRecords.TryGetValue(id, out var record) || record.RecordType != "LVLI") return;
            if (_ancestors.Contains(id)) { Rows[rowIndex] = Rows[rowIndex] with { Status = "Cycle" }; return; }
            if (depth >= MaximumDepth) { Notice = "Truncated"; return; }
            var list = List(record);
            Rows[rowIndex] = Rows[rowIndex] with { ChanceNone = list.ChanceNone, Flags = list.Flags };
            if (Refusals.TryGetValue(id, out var refusal))
            { Rows[rowIndex] = Rows[rowIndex] with { InspectionIssues = [refusal] }; return; }
            _ancestors.Add(id);
            try
            {
                foreach (var entry in list.Entries)
                {
                    if (Rows.Count == MaximumRows || _work >= ActorInventoryGenerator.MaximumWork)
                    { Notice = "Truncated"; break; }
                    Expand(entry.FormId, entry.Count, entry.Level, depth + 1);
                }
            }
            finally { _ancestors.Remove(id); }
        }

        private LeveledListRecord List(GenericEsmRecord record)
        {
            if (Lists.TryGetValue(record.FormId, out var existing)) return existing;
            if (Map(record.FormId, 0) is null)
            {
                Refusals[record.FormId] = "SchemaNamespaceUnavailable";
                var unavailable = new LeveledListRecord { FormId = record.FormId };
                Lists.Add(record.FormId, unavailable);
                return unavailable;
            }
            var fields = Fields(record);
            var truncated = Notice == "Truncated";
            var chance = Byte("LVLD");
            var flags = Byte("LVLF");
            var entries = new List<LeveledEntry>();
            if (chance is null || flags is null) Refusals[record.FormId] = "SchemaInventoryPartial";
            // Original TES4 LVLI declares only calculate-from-all-levels and calculate-for-each-item.
            if (flags is { } bits && (bits & ~3) != 0) Refusals[record.FormId] = "UnsupportedFlags";
            if (fields.Any(field => field.Signature is "LVLG" or "COED"))
                Refusals[record.FormId] = "SchemaInventoryPartial";
            foreach (var field in fields)
            {
                if (!Spend()) { truncated = true; break; }
                if (field.Signature != "LVLO") continue;
                if (Reference(field, record.FormId) is not { } item ||
                    Int(ChildByLabel(field, "Level")) is not { } level || level is < 0 or > ushort.MaxValue ||
                    Int(ChildByLabel(field, "Count")) is not { } count || count is < 0 or > ushort.MaxValue)
                { Refusals[record.FormId] = "SchemaInventoryPartial"; continue; }
                entries.Add(new LeveledEntry((ushort)level, item, (ushort)count));
            }
            // A prefix is not the authored candidate pool. Keep independent root items, but never roll this list.
            if (truncated) Refusals[record.FormId] = "Truncated";
            var result = new LeveledListRecord { FormId = record.FormId, ChanceNone = chance ?? 0,
                Flags = flags ?? 0, Entries = entries };
            Lists.Add(record.FormId, result);
            return result;

            byte? Byte(string signature)
            {
                var matches = fields.Where(field => field.Signature == signature).ToArray();
                return matches.Length == 1 && Int(matches[0]) is { } value && value is >= 0 and <= byte.MaxValue
                    ? (byte)value : null;
            }
        }

        // Only unsigned, schema-declared FormIDs can enter the source's namespace mapping.
        private uint? Reference(DecodedNode field, uint declaring) =>
            ChildByLabel(field, "Item")?.RawValue is uint local ? Map(declaring, local) : null;

        private uint? Map(uint declaring, uint local)
        {
            token.ThrowIfCancellationRequested();
            return inspector._identity.MapSchemaReference is { } map ? map(declaring, local) : local;
        }

        private bool Spend()
        {
            token.ThrowIfCancellationRequested();
            if (_work++ < ActorInventoryGenerator.MaximumWork) return true;
            Notice = "Truncated";
            return false;
        }

        // Arrays wrap physical subrecords. Stop at each signed node so inline fields cannot become declarations.
        private List<DecodedNode> Fields(GenericEsmRecord record)
        {
            token.ThrowIfCancellationRequested();
            if (record.DecodedTree is not { } tree) { Notice ??= "SchemaInventoryPartial"; return []; }
            token.ThrowIfCancellationRequested();
            var result = new List<DecodedNode>();
            var stack = new Stack<(IReadOnlyList<DecodedNode> Nodes, int Index)>();
            stack.Push((tree, 0));
            while (stack.TryPop(out var current))
            {
                if (current.Index == current.Nodes.Count) continue;
                if (!Spend()) break;
                var node = current.Nodes[current.Index];
                stack.Push((current.Nodes, current.Index + 1));
                if (node.Signature is not null) result.Add(node);
                else if (node.Children.Count != 0)
                {
                    if (stack.Count >= 32) { Notice = "Truncated"; break; }
                    stack.Push((node.Children, 0));
                }
            }
            return result;
        }
    }
}
