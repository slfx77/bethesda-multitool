// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Actors;

internal sealed partial class ActorInspector
{
    /// <summary>Snapshots declarations from the proved inventory group; only explicit preview selects or rolls entries.</summary>
    private IReadOnlyList<ActorInventoryEntry> ReadSkyrimInventory(GenericEsmRecord npc,
        SkyrimTemplateSelection templates, ref string notice, CancellationToken token, uint? seed, ushort? level,
        out ActorInventoryGeneration? generation)
    {
        generation = null;
        if (templates.InventorySource is not { } source)
        { notice = templates.Inventory.Status; return []; }
        var reader = new SkyrimInventoryReader(this, npc.FormId, source.Record.FormId, token);
        var rows = reader.Read(source.Record, source.Tree, expandRows: seed is null);
        if (seed is { } value)
        {
            var preview = reader.Preview(npc, templates.PreviewNotice, value, level!.Value);
            if (preview is { } captured) { rows = captured.Rows; generation = captured.Generation; }
            else { rows = reader.ReadAuthoredFallback(source.Record, source.Tree); }
        }
        if (reader.Notice is { } issue) notice = issue;
        else if (generation is not null) notice = "SkyrimPreviewPolicy";
        else if (templates.HasDeclarations) notice = templates.PreviewNotice ?? "SkyrimDirectNpcTemplates";
        var result = rows.ToArray();
        for (var index = 0; index < result.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var row = result[index];
            result[index] = row with
            {
                DeclaringRecordPlugin = row.DeclaringRecordFormId is { } declaring
                    ? _identity.ResolveWinningPlugin?.Invoke(declaring) : null
            };
        }
        return result;
    }

    /// <summary>One inspection's bounded walk and decoded-list cache, borrowing only the caller-retained source snapshot.</summary>
    private sealed class SkyrimInventoryReader(ActorInspector inspector, uint actor, uint sourceActor, CancellationToken token)
    {
        private const int MaximumWork = 65536;
        private readonly List<ActorInventoryEntry> _rows = [];
        private readonly HashSet<uint> _ancestors = [];
        private readonly Dictionary<uint, ListSnapshot> _lists = [];
        private readonly Dictionary<uint, int> _capturedDepths = [];
        private readonly Dictionary<uint, string> _captureRefusals = [];
        private IReadOnlyList<DecodedNode> _rootFields = [];
        private IReadOnlyList<Declaration> _inventory = [];
        private int _work;
        internal string? Notice { get; private set; }

        /// <summary>Captures original root declarations, expanding presentation rows only for an authored inspection.</summary>
        /// <param name="npc">Borrowed source actor record.</param>
        /// <param name="tree">Borrowed decoded tree for that same record.</param>
        /// <param name="expandRows">Whether to materialize the capped authored candidate tree.</param>
        /// <returns>Owned presentation rows, empty until generation when expansion is disabled.</returns>
        internal IReadOnlyList<ActorInventoryEntry> Read(GenericEsmRecord npc, IReadOnlyList<DecodedNode> tree,
            bool expandRows = true)
        {
            _rootFields = Fields(tree);
            _inventory = Declarations(npc, _rootFields, "CNTO").ToArray();
            if (expandRows)
            {
                foreach (var declaration in _inventory)
                {
                    Expand(declaration, 0);
                }
            }
            token.ThrowIfCancellationRequested();
            return _rows;
        }

        /// <summary>Retains authored diagnostics after refusal, using only the request's remaining capture budget.</summary>
        /// <param name="npc">Borrowed source actor record.</param>
        /// <param name="tree">Borrowed original decoded tree.</param>
        /// <returns>Capped authored rows; the failed preview's notice remains authoritative.</returns>
        internal IReadOnlyList<ActorInventoryEntry> ReadAuthoredFallback(GenericEsmRecord npc,
            IReadOnlyList<DecodedNode> tree)
        {
            var fallback = new SkyrimInventoryReader(inspector, actor, sourceActor, token) { _work = _work };
            return fallback.Read(npc, tree);
        }

        /// <summary>Projects this captured declaration graph into the existing BMT policy, never Skyrim runtime state.</summary>
        internal (IReadOnlyList<ActorInventoryEntry> Rows, ActorInventoryGeneration Generation)? Preview(
            GenericEsmRecord npc, string? templateNotice, uint seed, ushort level)
        {
            token.ThrowIfCancellationRequested();
            if (templateNotice is not null) { Notice = templateNotice; return null; }
            if (inspector._identity.IsPartialCapture || Map(npc.FormId, 0) is null)
            { Notice = "SchemaNamespaceUnavailable"; return null; }
            foreach (var declaration in _inventory)
            {
                Capture(declaration, 0);
                if (Notice == "Truncated") { break; }
            }
            var outfit = Outfit(out var outfitId, out var outfitNotice);
            foreach (var declaration in outfit)
            {
                Capture(declaration, 0);
                if (Notice == "Truncated") { break; }
            }
            if (Notice == "Truncated") { Notice = "SkyrimPreviewIncomplete"; return null; }
            var lists = new Dictionary<uint, LeveledListRecord>();
            var globals = new Dictionary<uint, float>();
            var refusals = new Dictionary<uint, string>(_captureRefusals);
            var entryMetadata = new Dictionary<LeveledEntry, ActorInventoryEntry>(ReferenceEqualityComparer.Instance);
            foreach (var (id, snapshot) in _lists)
            {
                token.ThrowIfCancellationRequested();
                var entries = new List<LeveledEntry>();
                foreach (var declaration in snapshot.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = new LeveledEntry(declaration.Level!.Value, declaration.Item, (ushort)declaration.Count);
                    entries.Add(entry);
                    entryMetadata.Add(entry, Metadata(declaration));
                }
                lists.Add(id, new LeveledListRecord { FormId = id, ChanceNone = snapshot.Chance ?? 0,
                    Flags = snapshot.Flags ?? 0, GlobalFormId = snapshot.Global, Entries = entries });
                if (snapshot.Global is { } global && snapshot.GlobalValue is { } value) globals[global] = value;
                if (snapshot.Issues.Count != 0) refusals[id] = "SkyrimPreviewIncomplete";
                if (snapshot.Flags is { } flags && (flags & ~7) != 0) refusals[id] = "UnsupportedFlags";
                // Existing policy keeps parent ownership. TESV entry-COED precedence is not claimed by that policy.
                if (snapshot.Entries.Any(entry => entry.Ownership is not null))
                    refusals[id] = "SkyrimPreviewOwnershipUnsupported";
            }
            var rootMetadata = new Dictionary<InventoryItem, ActorInventoryEntry>(ReferenceEqualityComparer.Instance);
            var inventory = Items(_inventory);
            var outfitItems = Items(outfit);
            var index = new ActorInventoryIndex(inspector._records, token, globals);
            var generator = new ActorInventoryGenerator(inspector._records, lists, index, actor, sourceActor, level, seed,
                token, refusals, entryMetadata);
            var generated = generator.Generate(inventory, Notice, outfitItems, outfitId, rootMetadata, outfitNotice);
            Notice = generated.Notice;
            return (generated.Rows, generated.Generation with
            {
                SourceActorVersion = inspector._identity.ResolveWinningRecord?.Invoke(actor),
                InventorySourceVersion = inspector._identity.ResolveWinningRecord?.Invoke(sourceActor)
            });

            IReadOnlyList<InventoryItem> Items(IReadOnlyList<Declaration> declarations)
            {
                var result = new List<InventoryItem>();
                foreach (var declaration in declarations)
                {
                    token.ThrowIfCancellationRequested();
                    var metadata = Metadata(declaration);
                    var item = new InventoryItem(declaration.Item, (int)declaration.Count)
                    {
                        OwnerFormId = metadata.OwnerFormId, ItemCondition = metadata.ItemCondition,
                        GlobalOrRank = metadata.OwnershipGlobalFormId ?? metadata.OwnershipRawValue
                    };
                    result.Add(item);
                    rootMetadata.Add(item, metadata);
                }
                return result;
            }
        }

        /// <summary>Captures bounded list snapshots without expanding duplicate authored display paths or consuming RNG.</summary>
        /// <param name="declaration">One original inventory, outfit or list declaration.</param>
        /// <param name="depth">Current list depth; a deeper repeat must be checked again.</param>
        /// <remarks>Each list is decoded once; traversal is memoized by greatest checked depth, with active ancestors
        /// checked first. Work remains capped at 65536 and depth16. Metadata and source bytes remain borrowed;
        /// snapshots, refusal maps and the traversal sets are owned by this inspection.</remarks>
        private void Capture(Declaration declaration, int depth)
        {
            if (!Spend()) { return; }
            if (declaration.Item == 0 ||
                !inspector._schemaInventoryRecords.TryGetValue(declaration.Item, out var record) ||
                record.RecordType != "LVLI") { return; }
            if (_ancestors.Contains(record.FormId)) { Notice ??= "SchemaInventoryPartial"; return; }
            if (depth >= MaximumDepth) { Notice = "Truncated"; return; }
            if (Map(record.FormId, 0) is null)
            {
                _captureRefusals[record.FormId] = "SchemaNamespaceUnavailable";
                Notice ??= "SchemaInventoryPartial";
                return;
            }
            var list = List(record);
            if (list.Issues.Count != 0) { Notice ??= "SchemaInventoryPartial"; }
            if (Notice == "Truncated" ||
                _capturedDepths.TryGetValue(record.FormId, out var checkedDepth) && checkedDepth >= depth) { return; }
            _ancestors.Add(record.FormId);
            try
            {
                foreach (var child in list.Entries)
                {
                    Capture(child, depth + 1);
                    if (Notice == "Truncated") { break; }
                }
            }
            finally { _ancestors.Remove(record.FormId); }
            if (Notice != "Truncated") { _capturedDepths[record.FormId] = depth; }
        }

        private ActorInventoryEntry Metadata(Declaration declaration)
        {
            var row = Ownership(new ActorInventoryEntry(declaration.Item, inspector.Name(declaration.Item), declaration.Count,
                sourceActor, 0, actor == sourceActor ? "Authored" : "Inherited", declaration.Level)
                { DeclaringRecordFormId = declaration.Record.FormId }, declaration);
            return !_lists.TryGetValue(declaration.Item, out var list) ? row : row with
            {
                DeclaredGlobalValue = list.GlobalValue, GlobalWinningPlugin = list.GlobalPlugin,
                InspectionIssues = row.InspectionIssues.Concat(list.Issues).Distinct(StringComparer.Ordinal).ToArray()
            };
        }

        private IReadOnlyList<Declaration> Outfit(out uint? id, out string? refusal)
        {
            id = null;
            refusal = null;
            var references = _rootFields.Where(node => node.Signature == "DOFT").ToArray();
            if (references.Length == 0) return [];
            if (references.Length != 1 || references[0].RawValue is not uint local || (id = Map(sourceActor, local)) is null)
            { refusal = "SkyrimPreviewOutfitUnsupported"; return []; }
            if (id == 0) return [];
            if (!inspector._schemaInventoryRecords.TryGetValue(id.Value, out var outfit) || outfit.RecordType != "OTFT" ||
                Map(id.Value, 0) is null)
            { refusal = "SkyrimPreviewOutfitUnsupported"; return []; }
            var tree = outfit.DecodedTree;
            if (tree is null) { refusal = "SkyrimPreviewOutfitUnsupported"; return []; }
            var fields = Fields(tree);
            var result = new List<Declaration>();
            foreach (var field in fields.Where(node => node.Signature == "INAM"))
            {
                if (!Spend()) break;
                if (field.RawValue is not uint item || Map(outfit.FormId, item) is not { } mapped)
                { refusal = "SkyrimPreviewOutfitUnsupported"; continue; }
                result.Add(new Declaration(mapped, 1, null, outfit, null));
            }
            return result;
        }

        private bool Spend()
        {
            token.ThrowIfCancellationRequested();
            if (_work++ < MaximumWork) return true;
            Notice = "Truncated";
            return false;
        }

        // Preserve physical subrecord order across separate LVLO wrappers and top-level raw COED.
        // Stop at signed nodes: their inline fields are not separate physical subrecords.
        private List<DecodedNode> Fields(IReadOnlyList<DecodedNode> tree)
        {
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

        private IEnumerable<Declaration> Declarations(GenericEsmRecord record, IReadOnlyList<DecodedNode> fields,
            string signature, List<string>? issues = null)
        {
            for (var index = 0; index < fields.Count; index++)
            {
                if (!Spend()) yield break;
                var field = fields[index];
                if (field.Signature == "COED") { Incomplete("SchemaOwnershipMalformed"); continue; }
                if (field.Signature != signature) continue;
                var ownership = index + 1 < fields.Count && fields[index + 1].Signature == "COED"
                    ? fields[++index] : null;
                uint localId;
                long count;
                ushort? level = null;
                if (signature == "CNTO" && Bytes(field) is { Length: 8 } bytes)
                {
                    localId = U32(bytes, record.IsBigEndian);
                    count = unchecked((int)U32(bytes.AsSpan(4), record.IsBigEndian));
                }
                else if (signature == "LVLO" && ChildByLabel(field, "Item")?.RawValue is uint item &&
                    Int(ChildByLabel(field, "Level")) is { } authoredLevel && authoredLevel is >= 0 and <= ushort.MaxValue &&
                    Int(ChildByLabel(field, "Count")) is { } authoredCount && authoredCount is >= 0 and <= ushort.MaxValue)
                {
                    localId = item;
                    count = authoredCount;
                    level = (ushort)authoredLevel;
                }
                else { Incomplete("SchemaInventoryIncomplete"); continue; }
                var id = Map(record.FormId, localId);
                if (id is null) { Incomplete("SchemaInventoryIncomplete"); continue; }
                yield return new Declaration(id.Value, count, level, record, ownership);
            }

            void Incomplete(string issue)
            {
                Notice ??= issue;
                issues?.Add(issue);
            }
        }

        private void Expand(Declaration declaration, int depth)
        {
            if (!Spend()) return;
            if (_rows.Count == MaximumRows) { Notice = "Truncated"; return; }
            var rowIndex = _rows.Count;
            var row = new ActorInventoryEntry(declaration.Item, inspector.Name(declaration.Item), declaration.Count,
                sourceActor, depth, depth == 0 ? actor == sourceActor ? "Authored" : "Inherited" : "DeclaredCandidate", declaration.Level)
            {
                DeclaringRecordFormId = declaration.Record.FormId
            };
            _rows.Add(Ownership(row, declaration));
            if (declaration.Item == 0) return; // A real authored null stays visible; it is not an invented item.
            if (!inspector._schemaInventoryRecords.TryGetValue(declaration.Item, out var record))
            {
                Issue(rowIndex, "SchemaRecordMissing");
                return;
            }
            if (record.RecordType != "LVLI") return;
            if (_ancestors.Contains(record.FormId))
            {
                _rows[rowIndex] = _rows[rowIndex] with { Status = "Cycle" };
                Notice ??= "SchemaInventoryPartial";
                return;
            }
            if (depth >= MaximumDepth) { Issue(rowIndex, "Truncated"); Notice = "Truncated"; return; }
            if (Map(record.FormId, 0) is null) { Issue(rowIndex, "SchemaNamespaceUnavailable"); return; }
            var list = List(record);
            _rows[rowIndex] = _rows[rowIndex] with
            {
                ChanceNone = list.Chance, Flags = list.Flags, GlobalFormId = list.Global,
                DeclaredGlobalValue = list.GlobalValue, GlobalWinningPlugin = list.GlobalPlugin
            };
            foreach (var issue in list.Issues) Issue(rowIndex, issue);
            _ancestors.Add(record.FormId);
            try
            {
                foreach (var child in list.Entries)
                {
                    if (_rows.Count == MaximumRows || _work >= MaximumWork)
                    { Notice = "Truncated"; Issue(rowIndex, "Truncated"); break; }
                    Expand(child, depth + 1);
                }
            }
            finally { _ancestors.Remove(record.FormId); }
        }

        private ListSnapshot List(GenericEsmRecord record)
        {
            if (_lists.TryGetValue(record.FormId, out var cached)) return cached;
            var fields = Fields(record.DecodedTree ?? []);
            var issues = new List<string>();
            var chance = Byte("LVLD");
            var flags = Byte("LVLF");
            var declaredCount = Byte("LLCT");
            // Original SSE empty LVLI records omit both LLCT and LVLO; a present bad count or entry is not empty.
            var omittedEmptyCount = !fields.Any(node => node.Signature is "LLCT" or "LVLO");
            if (chance is null || flags is null || declaredCount is null && !omittedEmptyCount)
            {
                issues.Add("SchemaListMalformed");
            }
            if (flags is { } bits && (bits & ~15) != 0) issues.Add("SchemaListFlagsUnsupported");
            var globals = fields.Where(node => node.Signature == "LVLG").ToArray();
            uint? global = null;
            float? value = null;
            string? plugin = null;
            if (globals.Length == 1 && globals[0].RawValue is uint local)
            {
                global = Map(record.FormId, local);
                if (global is null) issues.Add("SchemaNamespaceUnavailable");
                else if (global != 0) (value, plugin) = Global(global.Value, issues);
            }
            else if (globals.Length != 0) issues.Add("SchemaListMalformed");
            var entries = Declarations(record, fields, "LVLO", issues).ToArray();
            if (declaredCount is { } count && count != entries.Length) issues.Add("SchemaListMalformed");
            var result = new ListSnapshot(chance, flags, global, value, plugin, entries, issues);
            _lists.Add(record.FormId, result);
            return result;

            byte? Byte(string signature)
            {
                var nodes = fields.Where(node => node.Signature == signature).ToArray();
                return nodes.Length == 1 && Int(nodes[0]) is { } number && number is >= 0 and <= byte.MaxValue
                    ? (byte)number : null;
            }
        }

        private (float?, string?) Global(uint id, List<string> issues)
        {
            if (!Spend()) return (null, null);
            if (!inspector._schemaInventoryRecords.TryGetValue(id, out var record) || record.RecordType != "GLOB")
            { issues.Add("GlobalUnresolved"); return (null, null); }
            if (Map(id, 0) is null) { issues.Add("SchemaNamespaceUnavailable"); return (null, null); }
            var fields = Fields(record.DecodedTree ?? []);
            var values = fields.Where(node => node.Signature == "FLTV").ToArray();
            var types = fields.Where(node => node.Signature == "FNAM").ToArray();
            if (values.Length != 1 || Float(values[0]) is not { } value || !float.IsFinite(value) ||
                types.Length != 1 || Int(types[0]) is not (0x73 or 0x6C or 0x66))
            { issues.Add("SchemaGlobalMalformed"); return (null, null); }
            return (value, inspector._identity.ResolveWinningPlugin?.Invoke(id));
        }

        private ActorInventoryEntry Ownership(ActorInventoryEntry row, Declaration declaration)
        {
            if (declaration.Ownership is null) return row;
            if (Bytes(declaration.Ownership) is not { Length: 12 } bytes)
                return AddIssue(row, "SchemaOwnershipMalformed");
            var bigEndian = declaration.Record.IsBigEndian;
            var rawOwner = U32(bytes, bigEndian);
            var owner = Map(declaration.Record.FormId, rawOwner);
            var raw = U32(bytes.AsSpan(4), bigEndian);
            var conditionBits = U32(bytes.AsSpan(8), bigEndian);
            var condition = BitConverter.UInt32BitsToSingle(conditionBits);
            row = row with { OwnerFormId = owner, OwnershipRawOwnerFormId = rawOwner, OwnershipRawValue = raw,
                OwnershipConditionBits = conditionBits, ItemCondition = float.IsFinite(condition) ? condition : null };
            if (owner is null) return AddIssue(row, "SchemaNamespaceUnavailable");
            if (!float.IsFinite(condition)) row = AddIssue(row, "SchemaOwnershipMalformed");
            if (owner == 0) return row;
            if (!inspector._schemaInventoryRecords.TryGetValue(owner.Value, out var ownerRecord) ||
                Map(owner.Value, 0) is null) return AddIssue(row, "SchemaOwnershipUnresolved");
            if (ownerRecord.RecordType == "FACT") return row with { OwnershipRequiredRank = unchecked((int)raw) };
            if (ownerRecord.RecordType != "NPC_") return AddIssue(row, "SchemaOwnershipUnresolved");
            var global = Map(declaration.Record.FormId, raw);
            return global is null ? AddIssue(row, "SchemaNamespaceUnavailable")
                : row with { OwnershipGlobalFormId = global };
        }

        private uint? Map(uint declaring, uint local)
        {
            token.ThrowIfCancellationRequested();
            return inspector._identity.MapSchemaReference is { } map ? map(declaring, local) : local;
        }

        private void Issue(int index, string issue)
        {
            _rows[index] = AddIssue(_rows[index], issue);
            // Ordinary missing leaves remain authored declarations, with their own visible issue.
            if (issue != "SchemaRecordMissing") Notice ??= "SchemaInventoryPartial";
        }

        private static ActorInventoryEntry AddIssue(ActorInventoryEntry row, string issue) => row with
        {
            InspectionIssues = row.InspectionIssues.Append(issue).Distinct(StringComparer.Ordinal).ToArray()
        };

        private static uint U32(ReadOnlySpan<byte> bytes, bool bigEndian) => bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);

        private sealed record Declaration(uint Item, long Count, ushort? Level, GenericEsmRecord Record, DecodedNode? Ownership);
        private sealed record ListSnapshot(byte? Chance, byte? Flags, uint? Global, float? GlobalValue,
            string? GlobalPlugin, IReadOnlyList<Declaration> Entries, IReadOnlyList<string> Issues);
    }
}
