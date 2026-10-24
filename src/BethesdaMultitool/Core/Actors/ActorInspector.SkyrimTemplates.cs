// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Actors;

internal sealed partial class ActorInspector
{
    /// <summary>Captures only original-TESV direct-NPC group copies; it never chooses a leveled/default actor.</summary>
    private SkyrimTemplateSelection ResolveSkyrimTemplates(GenericEsmRecord root, IReadOnlyList<DecodedNode> tree,
        CancellationToken token)
    {
        var chain = new List<SkyrimTemplateNode>();
        var seen = new HashSet<uint>();
        var current = root;
        IReadOnlyList<DecodedNode>? currentTree = tree;
        string? failure = null;
        uint? unresolved = null;
        var unsupported = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(current.FormId)) { failure = "TemplateCycle"; unresolved = current.FormId; break; }
            if (chain.Count == 16) { failure = "Truncated"; unresolved = current.FormId; break; }
            currentTree ??= current.DecodedTree;
            token.ThrowIfCancellationRequested();
            if (currentTree is null) { failure = "SchemaUnavailable"; unresolved = current.FormId; break; }
            var configurations = currentTree.Where(node => node.Signature == "ACBS").ToArray();
            var templates = currentTree.Where(node => node.Signature == "TPLT").ToArray();
            var maskValue = configurations.Length == 1 ? Int(ChildByLabel(configurations[0], "Template Flags")) : null;
            ushort? mask = maskValue is >= 0 and <= ushort.MaxValue ? (ushort)maskValue.Value : null;
            uint? template = null;
            if (templates.Length > 1 || templates.Length == 1 && templates[0].RawValue is not uint)
            {
                chain.Add(new(current, currentTree, mask, null, true));
                failure = "SkyrimTemplateMalformed"; unresolved = current.FormId; break;
            }
            var hasTemplate = templates.Length == 1 && templates[0].RawValue is uint raw && raw != 0;
            if ((current.FormId != root.FormId || hasTemplate || mask is > 0) &&
                _identity.MapSchemaReference is { } map && map(current.FormId, 0) is null)
            { failure = "SchemaNamespaceUnavailable"; unresolved = current.FormId; break; }
            if (templates.Length == 1 && templates[0].RawValue is uint local)
            {
                template = _identity.MapSchemaReference is { } mapper ? mapper(current.FormId, local) : local;
                token.ThrowIfCancellationRequested();
                if (template is null)
                {
                    chain.Add(new(current, currentTree, mask, null, hasTemplate));
                    failure = "SchemaNamespaceUnavailable"; unresolved = current.FormId; break;
                }
            }
            chain.Add(new(current, currentTree, mask, template, hasTemplate));
            // TESV returns before testing any group when both template and explicit actor are null.
            if (template is null or 0) break;
            if (_identity.IsPartialCapture) { failure = "NotInCapture"; unresolved = template; break; }
            if (mask is null) { failure = "TemplateFlagsMissing"; unresolved = current.FormId; break; }
            if ((mask.Value & ~0x0102) != 0) unsupported = true;
            if (!_schemaNpcs.TryGetValue(template.Value, out var parent))
            {
                failure = _schemaInventoryRecords.TryGetValue(template.Value, out var other)
                    ? other.RecordType == "LVLN" ? "SkyrimLeveledTemplateUnsupported" : "TemplateWrongType"
                    : _identity.MissingReason(template.Value);
                unresolved = template;
                break;
            }
            current = parent;
            currentTree = null;
        }
        var hasDeclarations = chain.Any(node => node.HasTemplate || node.Mask is > 0);
        var stats = Resolve(ActorTemplateGroup.UseStats);
        var inventory = Resolve(ActorTemplateGroup.UseInventory);
        var complete = chain.All(node => node.Mask is not null &&
            Int(ChildByLabel(TopBySignature(node.Tree, "ACBS"), "Bleedout Override")) is not null);
        return new(stats.Group, inventory.Group, stats.Source, inventory.Source, hasDeclarations,
            failure ?? (!complete ? "TemplateFlagsMissing" : unsupported ? "SkyrimTemplateGroupsUnsupported" : null));

        (ActorTemplateGroupResolution Group, SkyrimTemplateNode? Source) Resolve(ActorTemplateGroup group)
        {
            var hops = new List<ActorTemplateHop>();
            foreach (var node in chain)
            {
                token.ThrowIfCancellationRequested();
                hops.Add(new(node.Record.FormId, "NPC_", node.Record.EditorId, node.Mask, node.Template,
                    _identity.SourcePlugin(node.Record.FormId)));
                if (node.Mask is null && node.Record.FormId != root.FormId) break;
                if (!node.HasTemplate || node.Mask is { } flags && (flags & (ushort)group) == 0)
                {
                    var status = node.Record.FormId == root.FormId ? "Authored" : "Inherited";
                    return (new(group, status, node.Record.FormId, _identity.SourcePlugin(node.Record.FormId),
                        null, hops.ToArray(), []), node);
                }
                if (node.Mask is null) break;
            }
            return (new(group, failure ?? "TemplateFlagsMissing", null, null, unresolved, hops.ToArray(), [],
                "BMT cannot establish this original-Skyrim direct-NPC group; no engine refusal is implied."), null);
        }
    }

    /// <summary>Projects the copied inputs, keeping the selected actor's own DNAM HMS tail authored.</summary>
    private IReadOnlyList<ActorEffectiveStatistic> SkyrimEffectiveStatistics(SkyrimTemplateSelection selection,
        CancellationToken token)
    {
        var result = new List<ActorEffectiveStatistic>();
        if (selection.StatsSource is { } source)
        {
            var values = new List<ActorStatistic>();
            AddAuthoredSkyrimStatistics(values, source.Tree, token);
            foreach (var value in values.Where(value => value.Key is "SkyrimStoredLevel" or "SkyrimStoredLevelMultEncoding"
                or "SkyrimCalcMin" or "SkyrimCalcMax" or "SkyrimHealthOffset" or "SkyrimMagickaOffset" or "SkyrimStaminaOffset" ||
                value.Key.StartsWith("SkyrimSkill_", StringComparison.Ordinal) || value.Key.StartsWith("SkyrimSkillOffset_", StringComparison.Ordinal)))
                Add(value.Key, value.Value, selection.Stats);
            var acbs = TopBySignature(source.Tree, "ACBS");
            Integer("SkyrimSpeedMult", Int(ChildByLabel(acbs, "Speed Multiplier")), selection.Stats);
            Integer("SkyrimBleedoutOverride", Int(ChildByLabel(acbs, "Bleedout Override")), selection.Stats);
            if (Int(ChildByLabel(acbs, "Flags")) is { } flags)
            {
                Integer("SkyrimAutoCalc", (flags & 0x10) != 0 ||
                    selection.Stats.Status == "Inherited" && (flags & 0x80) != 0 ? 1 : 0, selection.Stats);
                Integer("SkyrimBleedoutOverrideEnabled", (flags & 0x40000) != 0 ? 1 : 0, selection.Stats);
            }
            Reference("SkyrimClass", "CNAM", source, selection.Stats);
        }
        if (selection.InventorySource is { } inventory)
        {
            Reference("SkyrimDefaultOutfit", "DOFT", inventory, selection.Inventory);
            Reference("SkyrimSleepOutfit", "SOFT", inventory, selection.Inventory);
            Integer("SkyrimGearedWeapons", Int(ChildByLabel(TopBySignature(inventory.Tree, "DNAM"), "Geared up weapons")), selection.Inventory);
        }
        return result;

        void Reference(string key, string signature, SkyrimTemplateNode source, ActorTemplateGroupResolution group)
        {
            token.ThrowIfCancellationRequested();
            var nodes = source.Tree.Where(node => node.Signature == signature).ToArray();
            if (nodes.Length == 0)
            {
                result.Add(signature == "CNAM"
                    ? new(key, null, "Unresolved", group.Group, group.SourceActor, group.SourcePlugin, Reason: "FieldAbsent")
                    : new(key, "0", group.Status, group.Group, group.SourceActor, group.SourcePlugin, 0));
                return;
            }
            if (nodes.Length != 1 || nodes[0].RawValue is not uint local)
            {
                result.Add(new(key, null, "Unresolved", group.Group, group.SourceActor, group.SourcePlugin,
                    Reason: "FieldMalformed"));
                return;
            }
            var mapped = _identity.MapSchemaReference is { } mapper ? mapper(source.Record.FormId, local) : local;
            token.ThrowIfCancellationRequested();
            if (mapped is { } id) result.Add(new(key, $"0x{id:X8}", group.Status, group.Group, group.SourceActor, group.SourcePlugin, id));
            else result.Add(new(key, null, "Unresolved", group.Group, group.SourceActor, group.SourcePlugin,
                Reason: "SchemaNamespaceUnavailable"));
        }
        void Integer(string key, long? value, ActorTemplateGroupResolution group)
        { if (value is { } number) Add(key, number.ToString(CultureInfo.InvariantCulture), group); }
        void Add(string key, string value, ActorTemplateGroupResolution group)
        {
            token.ThrowIfCancellationRequested();
            result.Add(new(key, value, group.Status, group.Group, group.SourceActor, group.SourcePlugin));
        }
    }

    private sealed record SkyrimTemplateNode(GenericEsmRecord Record, IReadOnlyList<DecodedNode> Tree,
        ushort? Mask, uint? Template, bool HasTemplate);

    private sealed record SkyrimTemplateSelection(ActorTemplateGroupResolution Stats,
        ActorTemplateGroupResolution Inventory, SkyrimTemplateNode? StatsSource, SkyrimTemplateNode? InventorySource,
        bool HasDeclarations, string? PreviewNotice);
}
