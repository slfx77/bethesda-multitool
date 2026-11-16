using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.RecordDetailHelpers;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

/// <summary>
///     The Morrowind views of a WEAP and an ARMO: the stored WPDT / AODT values with xEdit's labels (weights and
///     speeds with two decimals, the rest as stored), the script and enchantment as links, and an armor's body parts
///     as links to their BODY records. A data subrecord of another length than the layout says so.
/// </summary>
internal static class Tes3ItemViews
{
    private const int WeaponDataLength = 32;
    private const int ArmorDataLength = 24;

    internal static RecordDetailModel BuildWeapon(GenericEsmRecord record, Tes3IdIndex ids)
    {
        var identity = Tes3ViewEntries.Identity(record, ids);
        var weapon = record.Tes3?.Weapon;
        if (weapon is null)
        {
            return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
                [Section("Identity", identity)]);
        }

        identity.Add(Scalar("Type", weapon.Type is { } type ? Tes3RecordLabels.WeaponType(type) : null));
        identity.Add(Tes3ViewEntries.Link("Script", weapon.Script, Tes3ReferenceFields.Scripts, ids));
        identity.Add(Tes3ViewEntries.Link("Enchantment", weapon.Enchantment, Tes3ReferenceFields.Enchantments, ids));
        identity.Add(Scalar("Model", weapon.Model));
        identity.Add(Scalar("Icon", weapon.Icon));

        List<RecordDetailEntry> data = [Scalar("Data", LayoutNote(weapon.DataLength, WeaponDataLength))];
        if (weapon.DataLength == WeaponDataLength)
        {
            data =
            [
                Scalar("Weight", Tes3ViewEntries.TwoDecimals(weapon.Weight)),
                Scalar("Value", Tes3ViewEntries.Number(weapon.Value)),
                Scalar("Health", Tes3ViewEntries.Number(weapon.Health)),
                Scalar("Speed", Tes3ViewEntries.TwoDecimals(weapon.Speed)),
                Scalar("Reach", Tes3ViewEntries.TwoDecimals(weapon.Reach)),
                Scalar("Enchanting Charge", Tes3ViewEntries.Number(weapon.EnchantingCharge)),
                Scalar("Chop", Tes3ViewEntries.Range(weapon.ChopMinimum, weapon.ChopMaximum)),
                Scalar("Slash", Tes3ViewEntries.Range(weapon.SlashMinimum, weapon.SlashMaximum)),
                Scalar("Thrust", Tes3ViewEntries.Range(weapon.ThrustMinimum, weapon.ThrustMaximum)),
                Scalar("Flags", weapon.Flags is { } flags
                    ? Tes3RecordLabels.Flags(flags, Tes3RecordLabels.WeaponFlags)
                    : null)
            ];
        }

        return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
        [
            Section("Identity", identity),
            Section("Data", data)
        ]);
    }

    internal static RecordDetailModel BuildArmor(GenericEsmRecord record, Tes3IdIndex ids)
    {
        var identity = Tes3ViewEntries.Identity(record, ids);
        var armor = record.Tes3?.Armor;
        if (armor is null)
        {
            return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
                [Section("Identity", identity)]);
        }

        identity.Add(Scalar("Type", armor.Type is { } type ? Tes3RecordLabels.ArmorType(type) : null));
        identity.Add(Tes3ViewEntries.Link("Script", armor.Script, Tes3ReferenceFields.Scripts, ids));
        identity.Add(Tes3ViewEntries.Link("Enchantment", armor.Enchantment, Tes3ReferenceFields.Enchantments, ids));
        identity.Add(Scalar("Model", armor.Model));
        identity.Add(Scalar("Icon", armor.Icon));

        List<RecordDetailEntry> data = [Scalar("Data", LayoutNote(armor.DataLength, ArmorDataLength))];
        if (armor.DataLength == ArmorDataLength)
        {
            data =
            [
                Scalar("Weight", Tes3ViewEntries.TwoDecimals(armor.Weight)),
                Scalar("Value", Tes3ViewEntries.Number(armor.Value)),
                Scalar("Health", Tes3ViewEntries.Number(armor.Health)),
                Scalar("Enchanting Charge", Tes3ViewEntries.Number(armor.EnchantingCharge)),
                Scalar("Armor Rating", Tes3ViewEntries.Number(armor.ArmorRating))
            ];
        }

        var parts = new List<RecordDetailListItem>();
        foreach (var part in armor.Parts)
        {
            var name = Tes3RecordLabels.BodyPart(part.BodyPart);
            parts.Add(Tes3ViewEntries.ListLink($"{name} (male)", part.Male, Tes3ReferenceFields.BodyParts, ids));
            if (!string.IsNullOrEmpty(part.Female))
            {
                parts.Add(Tes3ViewEntries.ListLink($"{name} (female)", part.Female, Tes3ReferenceFields.BodyParts,
                    ids));
            }
        }

        return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
        [
            Section("Identity", identity),
            Section("Data", data),
            ListSection("Body Parts", parts)
        ]);
    }

    private static string LayoutNote(int length, int layout)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{length} bytes (not the {layout}-byte layout)");
    }
}
