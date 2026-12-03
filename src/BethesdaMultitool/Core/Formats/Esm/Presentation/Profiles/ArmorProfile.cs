using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     The ARMO presentation profile — reproduces <see cref="RecordDetailBuilders.BuildArmor" />'s three
///     sections (Identity / Stats / Presentation) from a schema-decoded tree. For FNV this is byte-for-byte
///     equivalent to the typed builder (proven by <c>ArmorProfileParityTests</c>); for the other games it
///     produces the same sectioned shape from their (differing) tree — the FNV-specific stat <em>values</em>
///     (DT/DR/biped flags/equipment type) are best-effort elsewhere, like NPC's Level/SPECIAL.
///     <para>
///         Two schema quirks: the generator can't descend ARMO's <c>Male → Biped Model</c> group, so MODL
///         arrives as a top-level <em>raw</em> node (read its bytes as the model path). DNAM's DR/DT and the
///         DATA/BMDT structs decode as ordinary struct children, read and clamped exactly as the typed
///         <see cref="Parsing.Handlers.ArmorDefenseData" /> + <see cref="GameStatNormalizer" /> do.
///     </para>
///     <para>
///         Fallout 4 and Fallout 76 take their own branch (FO4-PROFILES, 2026-10-29; A1 and A2 in
///         docs/formats/fallout4-record-profiles-20261029.md): the armor rating is FNAM's u16 at +0 (unscaled:
///         the x0.01 arm below form version 68 has no retail record), weight, value and health are DATA's, the
///         typed resistances are DAMA's (Fallout 76: its stored bytes), and there is no DNAM or BMDT to read. No
///         other game reaches that branch.
///     </para>
///     <para>
///         Oblivion takes its own branch (OB-WEAP-SHOW, 2026-11-17; <see cref="OblivionItemProfileFields" />):
///         the armor rating (DATA's stored u16 divided by 100, as xEdit shows it), value, health
///         and weight, the BMDT flags, the script, the enchantment and its points and the model and icon
///         paths; no Damage Threshold or Resistance.
///         No other game reaches that branch.
///     </para>
///     <para>
///         Skyrim takes its own branch (SK-VIEWS-2, 2026-11-30; <see cref="SkyrimItemProfileFields" />): the armor
///         rating (DNAM's stored number divided by 100, as xEdit shows it; the Xbox 360 master's u16), value, weight,
///         the BODT or BOD2 armor type and slots, race, template, enchantment, armatures and world models. Before, it
///         took the reading above: "DR" and "DT" (Skyrim's DNAM is the rating), so Damage Threshold 0.0 and Damage
///         Resistance 0 on every armor, with no rating, armor type or armature.
///         No other game reaches that branch.
///     </para>
/// </summary>
internal sealed class ArmorProfile : IRecordProfile
{
    public string RecordType => "ARMO";

    internal static RecordDetailEntry GeneralFlags(byte flags, BethesdaGame game)
    {
        var stored = $"0x{flags:X2}";
        return RecordDetailHelpers.Scalar("General Flags",
            game == BethesdaGame.Fallout3 && (flags & 0x10) != 0 ? $"{stored} (0x10 cleared on load)" : stored);
    }

    public RecordDetailModel Build(
        uint formId, string? editorId, string? displayName,
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver, RecordCollection? records)
    {
        if (Fallout4ProfileFields.Applies(game))
        {
            return BuildFallout4(formId, editorId, displayName, tree, game, resolver);
        }

        if (game == BethesdaGame.Oblivion)
        {
            return OblivionItemProfileFields.Armor(formId, editorId, displayName, tree, resolver);
        }

        if (game == BethesdaGame.Skyrim)
        {
            return SkyrimItemProfileFields.Armor(formId, editorId, displayName, tree, resolver,
                SkyrimRecordByteOrder.IsBigEndian(records, formId));
        }

        var (damageResistance, damageThreshold) = DefenseStats(tree);
        var data = TopBySignature(tree, "DATA");
        var bmdt = TopBySignature(tree, "BMDT");

        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                RecordDetailHelpers.Scalar("Equipment Type", EquipmentTypeName(tree))
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Damage Threshold", damageThreshold.ToString("F1")),
                RecordDetailHelpers.Scalar("Damage Resistance", damageResistance.ToString()),
                RecordDetailHelpers.Scalar("Weight", (Float(ChildByLabel(data, "Weight")) ?? 0f).ToString("F1")),
                RecordDetailHelpers.Scalar("Value", ((int)(Int(ChildByLabel(data, "Value")) ?? 0)).ToString()),
                RecordDetailHelpers.Scalar("Health", ((int)(Int(ChildByLabel(data, "Health")) ?? 0)).ToString()),
                RecordDetailHelpers.Scalar("Biped Flags",
                    $"0x{(uint)(Int(ChildByLabel(bmdt, "Biped Flags")) ?? 0):X8}"),
                GeneralFlags((byte)(Int(ChildByLabel(bmdt, "General Flags")) ?? 0), game)
            ]),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Model", ModelPath(tree)),
                RecordDetailHelpers.Scalar("Bounds", RecordDetailHelpers.FormatBounds(Bounds(tree)))
            ])
        };

        return RecordDetailHelpers.Model("ARMO", formId, editorId, displayName, sections);
    }

    // Fallout 4 and Fallout 76 (R6 and R8 of FO4-PROFILES): FNAM rating, DATA value, weight and health, DAMA.
    private static RecordDetailModel BuildFallout4(
        uint formId, string? editorId, string? displayName,
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");
        var fnam = TopBySignature(tree, "FNAM");
        var damageTypes = Fallout4ProfileFields.DamageTypes(tree, game, resolver, out var storedDamageTypes);

        return RecordDetailHelpers.Model("ARMO", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                RecordDetailHelpers.Link("Equipment Type", FormId(TopBySignature(tree, "ETYP")), resolver)
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Armor Rating",
                    Int(ChildByLabel(fnam, "Armor Rating"))?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Weight",
                    Float(ChildByLabel(data, "Weight"))?.ToString("F1", CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Value",
                    Int(ChildByLabel(data, "Value"))?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Health",
                    Int(ChildByLabel(data, "Health"))?.ToString(CultureInfo.InvariantCulture)),
                storedDamageTypes
            ]),
            damageTypes,
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Male World Model", WorldModelPath(tree, "MOD2")),
                RecordDetailHelpers.Scalar("Female World Model", WorldModelPath(tree, "MOD4")),
                RecordDetailHelpers.Scalar("Bounds", RecordDetailHelpers.FormatBounds(Bounds(tree)))
            ])
        ]);
    }

    // FO4/76 store world-model filenames in MOD2/MOD4; MODL references an armor addon instead.
    // Their nested Male/Female model groups currently remain raw nodes in the decoded tree.
    private static string? WorldModelPath(IReadOnlyList<DecodedNode> tree, string signature)
    {
        var data = Bytes(TopBySignature(tree, signature));
        return data is { Length: > 0 } ? EsmStringUtils.ReadNullTermString(data) : null;
    }

    // DNAM: DR (Int16 @0) + DT (float @4), each clamped by the same domain guard the typed handler applies.
    private static (int DamageResistance, float DamageThreshold) DefenseStats(IReadOnlyList<DecodedNode> tree)
    {
        var dnam = TopBySignature(tree, "DNAM");
        var dr = GameStatNormalizer.ArmorDamageResistance((int)(Int(ChildByLabel(dnam, "DR")) ?? 0));
        var dt = GameStatNormalizer.ArmorDamageThreshold(Float(ChildByLabel(dnam, "DT")) ?? 0f);
        return (dr, dt);
    }

    // ETYP int → EquipmentType (the typed handler accepts only -1..13), formatted via the record's name map.
    private static string EquipmentTypeName(IReadOnlyList<DecodedNode> tree)
    {
        var etyp = Int(TopBySignature(tree, "ETYP"));
        var type = etyp is >= -1 and <= 13 ? (EquipmentType)(int)etyp.Value : EquipmentType.None;
        return new ArmorRecord { EquipmentType = type }.EquipmentTypeName;
    }

    // The generator can't descend ARMO's Male→Biped Model group, so MODL stays a top-level raw node whose
    // bytes are the null-terminated model path (read exactly as the typed handler does).
    private static string? ModelPath(IReadOnlyList<DecodedNode> tree)
    {
        var modl = Bytes(TopBySignature(tree, "MODL"));
        return modl is { Length: > 0 } ? EsmStringUtils.ReadNullTermString(modl) : null;
    }

    private static ObjectBounds? Bounds(IReadOnlyList<DecodedNode> tree)
    {
        var obnd = TopBySignature(tree, "OBND");
        if (obnd is null)
        {
            return null;
        }

        return new ObjectBounds
        {
            X1 = (short)(Int(ChildByLabel(obnd, "X1")) ?? 0),
            Y1 = (short)(Int(ChildByLabel(obnd, "Y1")) ?? 0),
            Z1 = (short)(Int(ChildByLabel(obnd, "Z1")) ?? 0),
            X2 = (short)(Int(ChildByLabel(obnd, "X2")) ?? 0),
            Y2 = (short)(Int(ChildByLabel(obnd, "Y2")) ?? 0),
            Z2 = (short)(Int(ChildByLabel(obnd, "Z2")) ?? 0)
        };
    }
}
