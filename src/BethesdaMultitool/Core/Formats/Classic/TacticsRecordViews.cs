using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Fallout Tactics' synthesized records (<see cref="TacticsRecordSource" />,
///     TAC-RECORDS-2):
///     <list type="bullet">
///         <item>
///             A template (<c>TACR</c>, <c>TCHR</c>, <c>TENT</c>): its class, path, the layer it is read from and the
///             layers it overrides; then its properties under their own names in stored order, an embedded entity as
///             its class and template, linked to that template's record when the mount holds it; each nested block or
///             embedded entity as a list under its path (<c>Attributes / Stats</c>), which the panel draws collapsed
///             past eight items. A flag reads Yes or No (another stored byte stays a number); a payload no rule reads
///             shows its type code and bytes.
///         </item>
///         <item>
///             A trigger (<c>TTRG</c>): its name, its mission (linked), its place in the mission's list; its conditions
///             and its actions, each one an item of its class with its properties; the stored words and bytes
///             (Advanced).
///         </item>
///         <item>
///             A mission (<c>TMIS</c>): its path; its triggers, each linked, with what it tests and does; the templates
///             its entities were made from, each linked when the mount holds it, with how many entities name it; every
///             other stored field under its spaced name.
///         </item>
///     </list>
///     Every view keeps the record's form ID, editor ID and signature for the Advanced area. A type this class does not
///     know, or a record outside its domain, takes the fields list (<see cref="ClassicRecordViews.Generic" />).
/// </summary>
internal static class TacticsRecordViews
{
    private static readonly ConditionalWeakTable<RecordCollection, Links> Built = new();

    /// <summary>The view of a Fallout Tactics record, or null for a type this class does not know.</summary>
    /// <param name="record">The record.</param>
    /// <param name="records">The collection it belongs to.</param>
    /// <returns>The view, or null.</returns>
    internal static RecordDetailModel? Build(GenericEsmRecord record, RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(records);
        var domain = ClassicFormIdScheme.DomainOf(record.FormId);
        return record.RecordType switch
        {
            TacticsRecordSource.MissionRecordType when domain == TacticsRecordIds.MissionDomain
                => Mission(record, LinksOf(records)),
            TacticsTriggerRecords.RecordType when domain == TacticsRecordIds.TriggerDomain
                => Trigger(record, LinksOf(records)),
            TacticsTemplateRecords.ActorRecordType or TacticsTemplateRecords.CharacterRecordType
                or TacticsTemplateRecords.EntityRecordType when domain == TacticsRecordIds.TemplateDomain
                => Template(record, LinksOf(records)),
            _ => null
        };
    }

    /// <summary>The resource key of the kind of a Fallout Tactics record of <paramref name="signature" />, or null.</summary>
    /// <param name="signature">The record's signature.</param>
    /// <returns>The key, or null.</returns>
    internal static string? KindKey(string signature)
    {
        return signature switch
        {
            TacticsRecordSource.MissionRecordType => TacticsRecordWords.Mission,
            TacticsTriggerRecords.RecordType => TacticsRecordWords.Trigger,
            TacticsTemplateRecords.ActorRecordType => TacticsRecordWords.ActorTemplate,
            TacticsTemplateRecords.CharacterRecordType => TacticsRecordWords.CharacterFile,
            TacticsTemplateRecords.EntityRecordType => TacticsRecordWords.EntityTemplate,
            _ => null
        };
    }

    /// <summary>
    ///     A field's value as the views show it: a payload no rule reads as its code and bytes (a long one by its
    ///     size); anything else as <see cref="ClassicRecordViewBuilder.ValueText" /> writes it.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The text, or null for none.</returns>
    internal static string? ValueText(object? value)
    {
        return value switch
        {
            TacticsRawPayload raw => ClassicRecordWords.Format(TacticsRecordWords.RawValue,
                raw.Type.ToString(CultureInfo.InvariantCulture),
                raw.Bytes.Length <= TacticsRawPayload.ShownBytes
                    ? raw.Hex
                    : ClassicRecordViewBuilder.BytesText(raw.Bytes.Length)),
            _ => ClassicRecordViewBuilder.ValueText(value)
        };
    }

    private static Links LinksOf(RecordCollection records)
    {
        return Built.GetValue(records, static collection => new Links(collection));
    }

    private static RecordDetailModel Template(GenericEsmRecord record, Links links)
    {
        var sheet = new Sheet(record);
        sheet.Section(TacticsRecordWords.Template);
        sheet.Row(TacticsRecordWords.Class, ValueText(sheet.Read("Class")));
        sheet.Row(TacticsRecordWords.Path, ValueText(sheet.Read("Path")));
        sheet.Row(TacticsRecordWords.Layer, ValueText(sheet.Read("Layer")));
        sheet.Row(TacticsRecordWords.Overrides, ValueText(sheet.Read("Overrides")));
        sheet.Row(TacticsRecordWords.CharacterFlag, ValueText(sheet.Read("CharacterFlag")), true);
        sheet.Row(TacticsRecordWords.IdCollidesWith, ValueText(sheet.Read(TacticsRecordIds.CollisionField)), true);

        sheet.Section(TacticsRecordWords.Properties);
        var containers = new List<string>();
        var items = new Dictionary<string, List<RecordDetailListItem>>(StringComparer.Ordinal);
        foreach (var (key, value) in record.Fields)
        {
            if (!sheet.Take(key))
            {
                continue;
            }

            var container = TacticsPropertyFields.ContainerOf(key);
            var name = TacticsPropertyFields.NameOf(key);
            var (text, target) = PropertyText(record, key, value, links);
            if (container.Length == 0)
            {
                sheet.DataRow(name, text, target);
                continue;
            }

            if (!items.TryGetValue(container, out var list))
            {
                list = [];
                items[container] = list;
                containers.Add(container);
            }

            list.Add(ClassicRecordViewBuilder.Item(name, text ?? string.Empty, target));
        }

        foreach (var container in containers)
        {
            sheet.DataList(container, items[container]);
        }

        return sheet.Build();
    }

    private static RecordDetailModel Trigger(GenericEsmRecord record, Links links)
    {
        var sheet = new Sheet(record);
        sheet.Section(TacticsRecordWords.Trigger);
        sheet.Row(TacticsRecordWords.Name, ValueText(sheet.Read("Name")));
        var mission = sheet.Read(TacticsTriggerRecords.MissionField) as uint?;
        var missionPath = ValueText(sheet.Read("MissionPath"));
        sheet.Row(TacticsRecordWords.Mission, missionPath,
            target: mission is { } id && links.Contains(id) ? id : null);
        sheet.Row(TacticsRecordWords.Order, ClassicRecordViewBuilder.NumberText(sheet.Read(TacticsTriggerRecords.OrderField)));
        sheet.Row(TacticsRecordWords.Note, ValueText(sheet.Read("Note")));
        sheet.Row(ClassicRecordWords.Version, ClassicRecordViewBuilder.NumberText(sheet.Read("Version")), true);
        sheet.Row(TacticsRecordWords.Word1, ValueText(sheet.Read("Word1")), true);
        sheet.Row(TacticsRecordWords.Word2, ValueText(sheet.Read("Word2")), true);
        sheet.Row(TacticsRecordWords.Byte1, ValueText(sheet.Read("Byte1")), true);
        sheet.Row(TacticsRecordWords.Byte2, ValueText(sheet.Read("Byte2")), true);
        sheet.Row(TacticsRecordWords.IdCollidesWith, ValueText(sheet.Read(TacticsRecordIds.CollisionField)), true);

        sheet.Section(TacticsRecordWords.Conditions);
        sheet.List(TacticsRecordWords.Conditions, ScriptItems(sheet, record, TacticsTriggerRecords.ConditionPrefix));
        sheet.Section(TacticsRecordWords.Actions);
        sheet.List(TacticsRecordWords.Actions, ScriptItems(sheet, record, TacticsTriggerRecords.ActionPrefix));
        return sheet.Build();
    }

    private static RecordDetailModel Mission(GenericEsmRecord record, Links links)
    {
        var sheet = new Sheet(record);
        sheet.Section(TacticsRecordWords.Mission);
        sheet.Row(TacticsRecordWords.Path, ValueText(sheet.Read("Path")));
        sheet.Row(TacticsRecordWords.IdCollidesWith, ValueText(sheet.Read(TacticsRecordIds.CollisionField)), true);

        sheet.Read("Triggers");
        var triggers = links.TriggersOf(record.FormId)
            .Select(trigger => ClassicRecordViewBuilder.Item(
                trigger.FullName ?? trigger.EditorId ?? string.Empty, TriggerSummary(trigger), trigger.FormId))
            .ToList();
        sheet.List(TacticsRecordWords.Triggers, triggers);

        var templates = new List<RecordDetailListItem>();
        for (var number = 1; ; number++)
        {
            var key = TacticsRecordSource.TemplateField(number);
            if (sheet.Read(key) is not string stored)
            {
                break;
            }

            var count = sheet.Read(key + TacticsRecordSource.TemplateCountSuffix);
            var text = ClassicRecordViewBuilder.TryInteger(count, out var entities) && entities == 1
                ? ClassicRecordWords.Get(TacticsRecordWords.EntityValue)
                : ClassicRecordWords.Format(TacticsRecordWords.EntitiesValue, ClassicRecordViewBuilder.CountText(count));
            templates.Add(ClassicRecordViewBuilder.Item(stored, text, links.Template(stored)));
        }

        sheet.List(TacticsRecordWords.Templates, templates);
        return sheet.Build();
    }

    /// <summary>A property's text and the template it links: an embedded entity's class and its own <c>EntPath</c>.</summary>
    private static (string? Text, uint? Target) PropertyText(
        GenericEsmRecord record,
        string key,
        object? value,
        Links links)
    {
        if (value is not TacticsEntityReference entity)
        {
            return (ValueText(value), null);
        }

        var path = record.Fields.GetValueOrDefault(
            key + TacticsPropertyFields.Separator + TacticsTemplateRecords.TemplatePathProperty) as string;
        return path is { Length: > 0 }
            ? (ClassicRecordWords.Format(TacticsRecordWords.TemplateValue, entity.Class, path), links.Template(path))
            : (entity.Class, null);
    }

    /// <summary>A trigger's conditions' classes and actions' classes, for a mission's list.</summary>
    private static string TriggerSummary(GenericEsmRecord trigger)
    {
        return ClassicRecordWords.Format(TacticsRecordWords.TriggerValue,
            Classes(trigger, TacticsTriggerRecords.ConditionPrefix),
            Classes(trigger, TacticsTriggerRecords.ActionPrefix));
    }

    private static string Classes(GenericEsmRecord trigger, string prefix)
    {
        var classes = new List<string>();
        for (var number = 1;
             trigger.Fields.GetValueOrDefault(TacticsTriggerRecords.ObjectKey(prefix, number)) is string name;
             number++)
        {
            classes.Add(name);
        }

        return classes.Count > 0 ? string.Join(", ", classes) : ClassicRecordWords.Get(TacticsRecordWords.Nothing);
    }

    /// <summary>The conditions or actions of a trigger: each its class, and its properties as "name: value" pairs.</summary>
    private static List<RecordDetailListItem> ScriptItems(Sheet sheet, GenericEsmRecord record, string prefix)
    {
        var items = new List<RecordDetailListItem>();
        for (var number = 1; ; number++)
        {
            var key = TacticsTriggerRecords.ObjectKey(prefix, number);
            if (sheet.Read(key) is not string className)
            {
                return items;
            }

            var lead = key + TacticsPropertyFields.Separator;
            var parts = new List<string>();
            foreach (var (field, value) in record.Fields)
            {
                if (!field.StartsWith(lead, StringComparison.Ordinal) || !sheet.Take(field))
                {
                    continue;
                }

                parts.Add(field[lead.Length..] + ": " + (ValueText(value) ?? string.Empty));
            }

            items.Add(ClassicRecordViewBuilder.Item(className, string.Join("; ", parts)));
        }
    }

    /// <summary>What a Tactics view links, for one loaded collection: its records, templates by path and triggers by mission.</summary>
    private sealed class Links
    {
        private readonly HashSet<uint> _formIds = [];
        private readonly Dictionary<string, uint> _templates = new(VfsPath.Comparer);
        private readonly Dictionary<uint, List<GenericEsmRecord>> _triggers = [];

        internal Links(RecordCollection records)
        {
            foreach (var record in records.GenericRecords)
            {
                _formIds.Add(record.FormId);
                var domain = ClassicFormIdScheme.DomainOf(record.FormId);
                if (domain == TacticsRecordIds.TemplateDomain && record.Fields.GetValueOrDefault("Path") is string path)
                {
                    _templates.TryAdd(VfsPath.Normalize(path), record.FormId);
                }
                else if (domain == TacticsRecordIds.TriggerDomain &&
                         record.RecordType == TacticsTriggerRecords.RecordType &&
                         record.Fields.GetValueOrDefault(TacticsTriggerRecords.MissionField) is uint mission)
                {
                    if (!_triggers.TryGetValue(mission, out var list))
                    {
                        list = [];
                        _triggers[mission] = list;
                    }

                    list.Add(record);
                }
            }

            foreach (var list in _triggers.Values)
            {
                list.Sort(static (left, right) => Order(left).CompareTo(Order(right)));
            }
        }

        internal bool Contains(uint formId)
        {
            return _formIds.Contains(formId);
        }

        /// <summary>The template record a stored path names (ignoring case and separators), or null.</summary>
        internal uint? Template(string stored)
        {
            return stored.Length > 0 && _templates.TryGetValue(VfsPath.Normalize(stored), out var formId)
                ? formId
                : null;
        }

        internal List<GenericEsmRecord> TriggersOf(uint missionFormId)
        {
            return _triggers.TryGetValue(missionFormId, out var list) ? list : [];
        }

        private static int Order(GenericEsmRecord trigger)
        {
            return trigger.Fields.GetValueOrDefault(TacticsTriggerRecords.OrderField) is int order ? order : 0;
        }
    }

    /// <summary>
    ///     One view as it is built: the identity rows for Advanced, then sections of rows and lists; last, under
    ///     <see cref="ClassicRecordWords.Fields" />, every stored field no row took, labeled by its spaced name. A row
    ///     whose value is absent or empty is left out, and so is an empty list or section.
    /// </summary>
    private sealed class Sheet
    {
        private readonly GenericEsmRecord _record;
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);
        private readonly List<RecordDetailSection> _sections = [];
        private List<RecordDetailEntry> _entries = [];
        private string _title;

        internal Sheet(GenericEsmRecord record)
        {
            _record = record;
            _title = ClassicRecordWords.Get(ClassicRecordWords.Identity);
            Row(ClassicRecordWords.FormId, ClassicRecordViewBuilder.Hex(record.FormId), true);
            Row(ClassicRecordWords.EditorId, record.EditorId, true);
            Row(ClassicRecordWords.RecordType, record.RecordType, true);
        }

        internal void Section(string titleKey)
        {
            Close();
            _title = ClassicRecordWords.Get(titleKey);
        }

        /// <summary>A stored field's value, marked taken; null when the record does not store it.</summary>
        internal object? Read(string field)
        {
            if (!_record.Fields.TryGetValue(field, out var value))
            {
                return null;
            }

            _taken.Add(field);
            return value;
        }

        /// <summary>Marks a field taken; false when it already was.</summary>
        internal bool Take(string field)
        {
            return _taken.Add(field);
        }

        internal void Row(string labelKey, string? value, bool advanced = false, uint? target = null)
        {
            Add(ClassicRecordWords.Get(labelKey), value, advanced, target);
        }

        /// <summary>A row labeled by the data (a property's own name).</summary>
        internal void DataRow(string label, string? value, uint? target)
        {
            Add(label, value, false, target);
        }

        internal void List(string labelKey, List<RecordDetailListItem> items)
        {
            DataList(ClassicRecordWords.Get(labelKey), items);
        }

        /// <summary>A list labeled by the data (a container's path).</summary>
        internal void DataList(string label, List<RecordDetailListItem> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            _entries.Add(new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.List,
                Label = label,
                Items = items,
                ExpandByDefault = items.Count <= ClassicRecordViewBuilder.ExpandedListLength
            });
        }

        internal RecordDetailModel Build()
        {
            var unread = _record.Fields.Where(pair => !_taken.Contains(pair.Key)).ToList();
            if (unread.Count > 0)
            {
                Section(ClassicRecordWords.Fields);
                foreach (var (key, value) in unread)
                {
                    Add(ClassicRecordViewBuilder.SpacedWords(key), ValueText(value), false, null);
                }
            }

            Close();
            return RecordDetailHelpers.Model(_record.RecordType, _record.FormId, _record.EditorId, _record.FullName,
                _sections);
        }

        private void Add(string label, string? value, bool advanced, uint? target)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            _entries.Add(new RecordDetailEntry
            {
                Kind = target is null ? RecordDetailEntryKind.Scalar : RecordDetailEntryKind.Link,
                Label = label,
                Value = value,
                LinkedFormId = target,
                IsAdvanced = advanced
            });
        }

        private void Close()
        {
            if (_entries.Count > 0)
            {
                _sections.Add(RecordDetailHelpers.Section(_title, _entries));
            }

            _entries = [];
        }
    }
}
