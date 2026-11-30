using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Actors;

internal sealed partial class ActorInspector
{
    private readonly Dictionary<uint, GenericEsmRecord> _schemaNpcs = [];
    private readonly Dictionary<uint, GenericEsmRecord> _schemaInventoryRecords = [];

    /// <summary>Header-only identities for assetless browsing; enumerating these never requests a decoded tree.</summary>
    internal IReadOnlyCollection<GenericEsmRecord> SchemaNpcs => _schemaNpcs.Values;

    /// <summary>Whether this actor uses authored Skyrim schema inspection rather than Fallout template/generation rules.</summary>
    internal bool IsSchemaNpc(uint formId) => _schemaNpcs.ContainsKey(formId);

    private void IndexSchemaNpcs(RecordCollection records)
    {
        if (records.Game != BethesdaGame.Skyrim) return;
        foreach (var record in records.GenericRecords)
        {
            if (record.RecordType == "NPC_") _schemaNpcs[record.FormId] = record;
            _schemaInventoryRecords[record.FormId] = record;
        }
    }

    private ActorInspection InspectSchemaNpc(GenericEsmRecord npc, ushort? previewLevel, uint? seed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tree = npc.DecodedTree;
        token.ThrowIfCancellationRequested();
        var inventory = new List<ActorInventoryEntry>();
        var notice = tree is { Count: > 0 } ? "SkyrimAuthoredOnly" : "SchemaUnavailable";
        RecordDetailModel? details = null;
        var statistics = new List<ActorStatistic>();
        ActorInventoryGeneration? generation = null;
        SkyrimTemplateSelection? templates = null;
        if (tree is { Count: > 0 })
        {
            var profileTree = CaptureProfileReferences(tree, npc.FormId, token, out var incompleteFields);
            if (profileTree is null)
                return SchemaNamespaceUnavailable();
            if (incompleteFields) notice = "SchemaFieldsIncomplete";
            var resolver = new FormIdResolver(_records.FormIdToEditorId, _records.FormIdToDisplayName);
            var model = RecordProfiles.Get("NPC_")!.Build(npc.FormId, npc.EditorId, npc.FullName, profileTree,
                BethesdaGame.Skyrim, resolver, _records);
            details = CaptureSchemaDetails(model, tree, token);
            foreach (var section in details.Sections)
            {
                foreach (var entry in section.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    var key = "Schema." + section.Title + "." + entry.Label;
                    if (entry.Kind != RecordDetailEntryKind.List)
                        statistics.Add(new ActorStatistic(key, entry.Value ?? string.Empty, entry.LinkedFormId));
                    else
                    {
                        var ordinal = 0;
                        foreach (var item in entry.Items ?? [])
                        {
                            token.ThrowIfCancellationRequested();
                            statistics.Add(new ActorStatistic(key + "." + (ordinal++).ToString(CultureInfo.InvariantCulture),
                                item.Label + (item.Value.Length == 0 ? string.Empty : " " + item.Value), item.LinkedFormId));
                        }
                    }
                }
            }
            AddAuthoredSkyrimStatistics(statistics, tree, token);
            templates = ResolveSkyrimTemplates(npc, tree, token);
            inventory.AddRange(ReadSkyrimInventory(npc, templates, ref notice, token, seed, previewLevel, out generation));
        }
        var result = new ActorInspection(npc.FormId, npc.FullName ?? npc.EditorId ?? Name(npc.FormId), "NPC_",
            statistics, WithInventoryProvenance(inventory, token), notice)
        {
            Game = BethesdaGame.Skyrim, SchemaDetails = details,
            TemplateSemantics = templates?.HasDeclarations == true ? "SkyrimDirectNpcTemplates" : "SkyrimAuthoredOnly",
            TemplateGroups = templates?.HasDeclarations == true ? [templates.Stats, templates.Inventory] : [],
            TemplateChain = templates?.HasDeclarations == true
                ? templates.Stats.Chain.Concat(templates.Inventory.Chain).DistinctBy(hop => hop.FormId).ToArray() : [],
            EffectiveStatistics = templates?.HasDeclarations == true ? SkyrimEffectiveStatistics(templates, token) : [],
            Masters = _identity.Masters, IsPartialCapture = _identity.IsPartialCapture,
            DefiningPlugin = _identity.Owner(npc.FormId), WinningPlugin = _identity.ResolveWinningPlugin?.Invoke(npc.FormId),
            Generation = generation
        };
        token.ThrowIfCancellationRequested();
        return result;

        ActorInspection SchemaNamespaceUnavailable()
        {
            token.ThrowIfCancellationRequested();
            var unavailable = new ActorInspection(npc.FormId, npc.FullName ?? npc.EditorId ?? Name(npc.FormId), "NPC_", [], [], "SchemaNamespaceUnavailable")
            {
                Game = BethesdaGame.Skyrim, TemplateSemantics = "SkyrimAuthoredOnly", Masters = _identity.Masters,
                IsPartialCapture = _identity.IsPartialCapture, DefiningPlugin = _identity.Owner(npc.FormId),
                WinningPlugin = _identity.ResolveWinningPlugin?.Invoke(npc.FormId)
            };
            token.ThrowIfCancellationRequested();
            return unavailable;
        }
    }

    /// <summary>Profiles consume uint RawValue references; selected generic trees intentionally retain their file-local values.</summary>
    private IReadOnlyList<DecodedNode>? CaptureProfileReferences(IReadOnlyList<DecodedNode> tree, uint actorId, CancellationToken token,
        out bool incompleteFields)
    {
        // Inventory is read separately with exact counts and a row cap. Do not let the curated profile
        // allocate its unbounded/legacy count-default list only to discard that section afterward.
        var profileTree = tree.Where(node => node.Signature != "CNTO").ToArray();
        var map = _identity.MapSchemaReference;
        var valid = true;
        var incomplete = false;
        var result = profileTree.Select(Capture).ToArray();
        incompleteFields = incomplete;
        return valid ? result : null;

        DecodedNode Capture(DecodedNode node)
        {
            token.ThrowIfCancellationRequested();
            var captured = node;
            // Nonzero references have the decoder's explicit FormId marker. Raw uint alone can also be a scalar.
            // Authored zero references remain zero, with no mapping required and no scalar classification guess.
            if (map is not null && node.FormId is { } localId)
            {
                var mapped = map(actorId, localId);
                // A bad template edge must not erase independent authored/group fields. Its graph
                // resolver carries the failed edge explicitly and prevents generated equipment.
                if (mapped is null)
                {
                    if (node.Signature == "TPLT") incomplete = true;
                    else valid = false;
                }
                captured = node with { RawValue = mapped, FormId = mapped };
            }
            var children = node.Children;
            if (node.Label == "Factions" && node.Signature is null)
            {
                children = children.Where(faction =>
                {
                    token.ThrowIfCancellationRequested();
                    var complete = ChildByLabel(faction, "Faction")?.RawValue is uint && Int(ChildByLabel(faction, "Rank")) is not null;
                    if (!complete) incomplete = true;
                    return complete;
                }).ToArray();
            }
            return node.Children.Count == 0 ? captured : captured with { Children = children.Select(Capture).ToArray() };
        }
    }

    /// <summary>Reuses the curated profile while removing legacy presentation defaults that are not Skyrim observations.</summary>
    private static RecordDetailModel CaptureSchemaDetails(RecordDetailModel model, IReadOnlyList<DecodedNode> tree, CancellationToken token)
    {
        var acbs = TopBySignature(tree, "ACBS");
        var flags = Int(ChildByLabel(acbs, "Flags"));
        var complete = flags is not null && Int(ChildByLabel(acbs, "Level")) is not null &&
            Int(ChildByLabel(acbs, "Calc min level")) is not null && Int(ChildByLabel(acbs, "Calc max level")) is not null &&
            Int(ChildByLabel(acbs, "Template Flags")) is not null && Int(ChildByLabel(acbs, "Health Offset")) is not null &&
            Int(ChildByLabel(acbs, "Bleedout Override")) is not null;
        var sections = new List<RecordDetailSection>();
        foreach (var section in model.Sections)
        {
            if (section.Title == "Inventory") continue; // Direct CNTO rows below retain signed counts and provenance separately.
            var entries = new List<RecordDetailEntry>();
            foreach (var entry in section.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (section.Title == "Identity" && entry.Label == "Female" && (!complete || flags is null)) continue;
                // The Skyrim union can contain a stored multiplier encoding. Do not label it an evaluated level. The
                // profile's PC level multiplier rows (Level (encoded), Minimum Level, Maximum Level) repeat what
                // AddAuthoredSkyrimStatistics states unevaluated (SkyrimStoredLevelMultEncoding, SkyrimCalcMin/Max).
                if (section.Title == "Identity" && entry.Label is ("Level" or "Level (encoded)" or "Minimum Level" or "Maximum Level")) continue;
                if (section.Title == "Appearance" && entry.Label is ("Height" or "Weight"))
                {
                    var value = Float(TopBySignature(tree, entry.Label == "Height" ? "NAM6" : "NAM7"));
                    if (value is { } number && float.IsFinite(number))
                        entries.Add(entry with { Value = number.ToString("R", CultureInfo.InvariantCulture) });
                    continue;
                }
                entries.Add(entry);
            }
            if (entries.Count != 0) sections.Add(section with { Entries = entries });
        }
        return model with { Sections = sections };
    }

    /// <summary>Retains observed schema integers without evaluating level scaling, inheritance or runtime actor values.</summary>
    private static void AddAuthoredSkyrimStatistics(List<ActorStatistic> statistics, IReadOnlyList<DecodedNode> tree, CancellationToken token)
    {
        var acbs = TopBySignature(tree, "ACBS");
        var flags = Int(ChildByLabel(acbs, "Flags"));
        AddInteger(flags is { } value && (value & 0x80) != 0 ? "SkyrimStoredLevelMultEncoding" : "SkyrimStoredLevel", acbs, "Level");
        AddInteger("SkyrimCalcMin", acbs, "Calc min level");
        AddInteger("SkyrimCalcMax", acbs, "Calc max level");
        AddInteger("SkyrimHealthOffset", acbs, "Health Offset");
        AddInteger("SkyrimMagickaOffset", acbs, "Magicka Offset");
        AddInteger("SkyrimStaminaOffset", acbs, "Stamina Offset");
        // Only real typed children supply values. A truncated array/tail never becomes a default statistic.
        var dnam = TopBySignature(tree, "DNAM");
        AddSkills("SkyrimSkill_", "Skill Values");
        AddSkills("SkyrimSkillOffset_", "Skill Offsets");
        AddInteger("SkyrimHealth", dnam, "Health");
        AddInteger("SkyrimMagicka", dnam, "Magicka");
        AddInteger("SkyrimStamina", dnam, "Stamina");
        AddInteger("SkyrimGearedWeapons", dnam, "Geared up weapons");
        if (Float(ChildByLabel(dnam, "Far away model distance")) is { } distance && float.IsFinite(distance))
            statistics.Add(new ActorStatistic("SkyrimFarModelDistance", distance.ToString("R", CultureInfo.InvariantCulture)));
        return;

        void AddSkills(string keyPrefix, string label)
        {
            var children = ChildByLabel(dnam, label)?.Children;
            if (children is null) return;
            for (var index = 0; index < Math.Min(SkyrimNpcSchema.SkillNames.Count, children.Count); index++)
            {
                token.ThrowIfCancellationRequested();
                if (Int(children[index]) is { } number && number is >= 0 and <= byte.MaxValue)
                    statistics.Add(new ActorStatistic(keyPrefix + SkyrimNpcSchema.SkillNames[index], number.ToString(CultureInfo.InvariantCulture)));
            }
        }

        void AddInteger(string key, DecodedNode? parent, string label)
        {
            token.ThrowIfCancellationRequested();
            if (Int(ChildByLabel(parent, label)) is { } number)
                statistics.Add(new ActorStatistic(key, number.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
