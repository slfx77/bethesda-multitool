using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     The NPC_ presentation profile — reproduces <see cref="RecordDetailBuilders.BuildNpc" />'s nine
///     sections from a schema-decoded tree, so every game's NPC renders with FNV-quality curation. For FNV
///     this is byte-for-byte equivalent to the typed builder (proven by the parity test); for the other
///     games it produces the same sectioned shape from their (differing) tree. Reuses the exact same
///     <see cref="RecordDetailHelpers" /> factories so empty-entry/empty-section filtering matches.
///     <para>
///         Three FNV fields sit behind a union / dynamic array in the schema and so arrive as a raw tail
///         child: ACBS Level, DATA Attributes (SPECIAL), DNAM Skill Values — read via leading bytes. CNTO
///         (inventory) isn't expanded by the generator, so each entry is a top-level raw node decoded here
///         (FormID + count). SPECIAL/Skills are FNV/FO3-only (other games' stat models differ — omitted).
///     </para>
///     <para>
///         Fallout 4 and Fallout 76 replace the level and Actor Flags rows (FO4-PROFILES, 2026-10-29; N1 to N3 and
///         F3 in docs/formats/fallout4-record-profiles-20261029.md): ACBS is copied raw, the PC level multiplier
///         (flag bit 7) is the stored level x 0.001 in Fallout 4 (GetLevel; Fallout 76's scale is not read), the
///         flags are shown in hex, the template-use flags by the PDB's names, and Fallout 4 names the rows a
///         template replaces (TPTA entry, else TPLT) without resolving the template. No other game reaches it.
///     </para>
///     <para>
///         Oblivion takes its own branch (OB-ACTOR-SHOW, 2026-11-17; <see cref="OblivionActorProfileFields" />): its
///         16-byte ACBS (the flags by Oblivion's names, Female among them, and the level or level offset by the PC
///         Level Offset flag), its 33-byte DATA (health, the 21 skills, the eight attributes), hair, eyes, AIDT, the
///         spells, inventory, AI packages and factions. No other game reaches that branch.
///     </para>
///     <para>
///         Fallout 3 and New Vegas show the ACBS Template Flags after the Actor Flags, by the names the Actor details
///         give (TEMPLATE-FLAGS-PANEL, <see cref="RecordDetailHelpers.TemplateFlags" />), as the typed builder does;
///         no row at 0. The Template link (TPLT) was every game's already. No other game gains the row.
///     </para>
///     <para>
///         Skyrim (the original, Special Edition and Xbox 360 masters) keeps the default branch with three of its own
///         readings (SK-VIEWS-2, 2026-11-30). With ACBS flag 0x80 (PC Level Mult; 454 actors of each master) the Level
///         union holds the multiplier (xEdit's wbACBSLevelDecider), so the rows are Fallout 76's: "Level (encoded)",
///         "Minimum Level" and "Maximum Level" from the schema's "Calc min level" and "Calc max level", with no scale
///         (TESV.exe is not read; xEdit divides by 1000). Before, every such actor showed its encoded multiplier as its
///         "Level" (Lydia's 1000). Actor details (ActorInspector) leave these three rows out of their schema rows: they
///         state the same values unevaluated. The hair color is the HCLF link to a CLFM (2,657 actors), not New
///         Vegas's HCLR color, which Skyrim does not store. The CNTO inventory is read in the record's byte order
///         (<see cref="SkyrimRecordByteOrder" />): read little-endian, none of the Xbox 360 master's 3,474 inventories
///         that pair with PC's listed PC's FormIDs and counts. Actor and template flags stay unshown, as before.
///     </para>
/// </summary>
internal sealed class NpcProfile : IRecordProfile
{
    private static readonly string[] SpecialNames =
        ["Strength", "Perception", "Endurance", "Charisma", "Intelligence", "Agility", "Luck"];

    public string RecordType => "NPC_";

    public RecordDetailModel Build(
        uint formId, string? editorId, string? displayName,
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver, RecordCollection? records)
    {
        if (game == BethesdaGame.Oblivion)
        {
            return OblivionActorProfileFields.Npc(formId, editorId, displayName, tree, resolver);
        }

        var isFalloutSpecial = game is BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3;
        List<RecordDetailEntry> levelAndFlags;
        if (Fallout4ProfileFields.Applies(game))
        {
            levelAndFlags = Fallout4LevelAndFlags(tree, game);
        }
        else
        {
            levelAndFlags =
            [
                .. Level(tree, game),
                RecordDetailHelpers.Scalar("Actor Flags", RecordDetailHelpers.ActorFlags(Flags(tree), game, "NPC_")),
                RecordDetailHelpers.Scalar("Template Flags", RecordDetailHelpers.TemplateFlags(
                    Int(ChildByLabel(TopBySignature(tree, "ACBS"), "Template Flags")), game))
            ];
        }

        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                RefEntry("Race", TopBySignature(tree, "RNAM"), resolver),
                RefEntry("Class", TopBySignature(tree, "CNAM"), resolver),
                RecordDetailHelpers.Scalar("Female", Female(tree)),
                .. levelAndFlags
            ]),
            RecordDetailHelpers.Section("Appearance",
            [
                RecordDetailHelpers.Link("Hair", RefValue(TopBySignature(tree, "HNAM")), resolver),
                game == BethesdaGame.Skyrim
                    ? RecordDetailHelpers.Link("Hair Color", RefValue(TopBySignature(tree, "HCLF")), resolver)
                    : RecordDetailHelpers.Scalar("Hair Color", NpcRecord.FormatHairColor(HairColor(tree))),
                RecordDetailHelpers.Link("Eyes", RefValue(TopBySignature(tree, "ENAM")), resolver),
                RecordDetailHelpers.Scalar("Height",
                    NpcFloat(TopBySignature(tree, "NAM6"), 0.1f, 10.0f)?.ToString("F2")),
                RecordDetailHelpers.Scalar("Weight",
                    NpcFloat(TopBySignature(tree, "NAM7"), 0.0f, 1000.0f)?.ToString("F1")),
                // Original Race / Face NPC / Race Preset are runtime/PDB-only (no subrecord) — null from an ESM.
                RecordDetailHelpers.Link("Original Race", null, resolver),
                RecordDetailHelpers.Link("Face NPC", null, resolver),
                RecordDetailHelpers.Scalar("Race Preset", null)
            ]),
            RecordDetailHelpers.Section("AI & Scripts",
            [
                RecordDetailHelpers.Link("Script", RefValue(TopBySignature(tree, "SCRI")), resolver),
                RecordDetailHelpers.Link("Death Item", RefValue(TopBySignature(tree, "INAM")), resolver),
                RecordDetailHelpers.Link("Voice Type", RefValue(TopBySignature(tree, "VTCK")), resolver),
                RecordDetailHelpers.Link("Template", RefValue(TopBySignature(tree, "TPLT")), resolver),
                RecordDetailHelpers.Link("Combat Style", RefValue(TopBySignature(tree, "ZNAM")), resolver)
            ]),
            RecordDetailHelpers.ListSection("Head Parts",
                RefList(TopByLabel(tree, "Head Parts")).Select(id => RecordDetailHelpers.ListLinkItem(id, resolver))
                    .ToList()),
            RecordDetailHelpers.ListSection("SPECIAL", RecordDetailHelpers.BuildStatItems(
                SpecialNames, isFalloutSpecial ? Special(tree) : null)),
            RecordDetailHelpers.ListSection("Skills",
                RecordDetailHelpers.BuildSkillItems(isFalloutSpecial ? Skills(tree) : null, resolver)),
            RecordDetailHelpers.ListSection("Factions", Factions(tree, resolver)),
            RecordDetailHelpers.ListSection("Inventory", Inventory(tree, resolver,
                game == BethesdaGame.Skyrim && SkyrimRecordByteOrder.IsBigEndian(records, formId))),
            RecordDetailHelpers.ListSection("AI Packages",
                RefList(TopByLabel(tree, "Packages")).Select(id => RecordDetailHelpers.ListLinkItem(id, resolver))
                    .ToList())
        };

        return RecordDetailHelpers.Model("NPC_", formId, editorId, displayName, sections);
    }

    // A reference entry: a FormID Link when the node carries a FormID, else a string Scalar (Morrowind's
    // RNAM/CNAM are editor-id strings, not FormIDs).
    private static RecordDetailEntry RefEntry(string label, DecodedNode? node, FormIdResolver resolver)
    {
        return RefValue(node) is { } formId
            ? RecordDetailHelpers.Link(label, formId, resolver)
            : RecordDetailHelpers.Scalar(label, Str(node));
    }

    // The FormID value of a present reference node (including 0), or null when the node is absent — so an
    // absent subrecord stays null (filtered) exactly like the typed model's uint? fields.
    private static uint? RefValue(DecodedNode? node)
    {
        return node?.RawValue as uint?;
    }

    private static IEnumerable<uint> RefList(DecodedNode? arrayNode)
    {
        return arrayNode?.Children.Select(c => c.RawValue as uint?).Where(v => v.HasValue).Select(v => v!.Value) ?? [];
    }

    // The typed model only populates Stats when the full ACBS parsed — its last field, Template Flags
    // (offset 22), is present exactly when the subrecord is the full 24 bytes that yield a non-null Stats.
    private static bool HasStats(DecodedNode? acbs)
    {
        return Int(ChildByLabel(acbs, "Template Flags")) is not null;
    }

    // ACBS Flags bit 0; "No" unless Stats is populated, mirroring (npc.Stats?.Flags ?? 0) & 1.
    private static string Female(IReadOnlyList<DecodedNode> tree)
    {
        var acbs = TopBySignature(tree, "ACBS");
        if (!HasStats(acbs))
        {
            return "No";
        }

        return ((Int(ChildByLabel(acbs, "Flags")) ?? 0) & 1) != 0 ? "Yes" : "No";
    }

    // Match the typed model's complete-ACBS admission; a partial field is not a full Stats row.
    private static uint? Flags(IReadOnlyList<DecodedNode> tree)
    {
        var acbs = TopBySignature(tree, "ACBS");
        return Int(ChildByLabel(acbs, "Template Flags")) is not null
               && Int(ChildByLabel(acbs, "Flags")) is { } flags && flags is >= 0 and <= uint.MaxValue
            ? (uint)flags
            : null;
    }

    // ACBS Level — complete ACBS only; match the typed record's stored-level presentation. Skyrim names the bounds
    // "Calc min level" and "Calc max level" and takes Fallout 76's rows for a PC level multiplier (encoded, no scale).
    private static IEnumerable<RecordDetailEntry> Level(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        var acbs = TopBySignature(tree, "ACBS");
        var complete = Int(ChildByLabel(acbs, "Template Flags")) is not null;
        if (game == BethesdaGame.Skyrim)
        {
            return Fallout4ProfileFields.ActorLevel(game, Flags(tree),
                complete ? Int(ChildByLabel(acbs, "Level")) : null,
                complete ? Int(ChildByLabel(acbs, "Calc min level")) : null,
                complete ? Int(ChildByLabel(acbs, "Calc max level")) : null);
        }

        return RecordDetailHelpers.ActorLevel(game, Flags(tree),
            complete ? Int(ChildByLabel(acbs, "Level")) : null,
            complete ? Int(ChildByLabel(acbs, "Calc min")) : null,
            complete ? Int(ChildByLabel(acbs, "Calc max")) : null);
    }

    // Fallout 4 and Fallout 76 (R7 of FO4-PROFILES): the level rows by game, the flags in hex, the template-use
    // flags by the PDB enum's names (Fallout 76: hex), and the rows a Fallout 4 template replaces.
    private static List<RecordDetailEntry> Fallout4LevelAndFlags(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        var acbs = TopBySignature(tree, "ACBS");
        var templateFlags = Int(ChildByLabel(acbs, "Template Flags"));
        var complete = templateFlags is not null;
        var flags = Flags(tree);
        var templateNames = game == BethesdaGame.Fallout4 ? Fallout4ProfileFields.TemplateUseNames : null;
        return
        [
            .. Fallout4ProfileFields.ActorLevel(game, flags,
                complete ? Int(ChildByLabel(acbs, "Level")) : null,
                complete ? Int(ChildByLabel(acbs, "Calc min level")) : null,
                complete ? Int(ChildByLabel(acbs, "Calc max level")) : null),
            RecordDetailHelpers.Scalar("Actor Flags", flags is { } value ? $"0x{value:X8}" : null),
            RecordDetailHelpers.Scalar("Template Flags", templateFlags is { } template and not 0
                ? Fallout4ProfileFields.FormatFlags((ulong)template, 4, templateNames)
                : null),
            Fallout4ProfileFields.TemplateOverrides(tree, game, templateFlags)
        ];
    }

    // HCLR is an R/G/B struct; repack to the 0x00BBGGRR uint NpcRecord.FormatHairColor expects.
    private static uint? HairColor(IReadOnlyList<DecodedNode> tree)
    {
        var hclr = TopBySignature(tree, "HCLR");
        if (hclr is null ||
            Int(ChildByLabel(hclr, "Red")) is not { } r ||
            Int(ChildByLabel(hclr, "Green")) is not { } g ||
            Int(ChildByLabel(hclr, "Blue")) is not { } b)
        {
            return null;
        }

        return (uint)((r & 0xFF) | ((g & 0xFF) << 8) | ((b & 0xFF) << 16));
    }

    // NAM6/NAM7 float with the typed clamp: NaN/Inf -> null; ~0 -> 1.0; in-range -> value, else null.
    private static float? NpcFloat(DecodedNode? node, float min, float max)
    {
        if (Float(node) is not { } value || float.IsNaN(value) || float.IsInfinity(value))
        {
            return null;
        }

        if (MathF.Abs(value) <= 0.0001f)
        {
            return 1.0f;
        }

        return value >= min && value <= max ? value : null;
    }

    // FNV/FO3 DATA: 7 SPECIAL bytes after Int32 base health, preserved as the "Attributes" raw tail. The
    // typed model only reads them when DATA == 11, i.e. exactly 7 attribute bytes.
    private static string[]? Special(IReadOnlyList<DecodedNode> tree)
    {
        var attrs = Bytes(ChildByLabel(TopBySignature(tree, "DATA"), "Attributes"));
        return attrs is { Length: 7 } ? attrs.Select(b => b.ToString()).ToArray() : null;
    }

    // FNV/FO3 DNAM: 14 skill values + 14 offsets (28 bytes), preserved whole as the "Skill Values" raw tail.
    private static byte[]? Skills(IReadOnlyList<DecodedNode> tree)
    {
        var dnam = Bytes(ChildByLabel(TopBySignature(tree, "DNAM"), "Skill Values"));
        return dnam is { Length: 28 } ? dnam[..14] : null;
    }

    private static List<RecordDetailListItem> Factions(IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var node = TopByLabel(tree, "Factions");
        if (node is null)
        {
            return [];
        }

        return node.Children.Select(elem =>
        {
            var faction = RefValue(ChildByLabel(elem, "Faction")) ?? 0;
            var rank = Int(ChildByLabel(elem, "Rank")) ?? 0;
            return new RecordDetailListItem
            {
                Label = resolver.GetBestNameWithRefChain(faction) ?? $"0x{faction:X8}",
                Value = $"Rank {rank}",
                LinkedFormId = faction
            };
        }).ToList();
    }

    // CNTO isn't expanded by the generator, so each inventory entry is a top-level raw node: FormID(4) + Count(4), read
    // in the record's byte order (big-endian only for a Skyrim Xbox 360 record; little-endian elsewhere, as before).
    private static List<RecordDetailListItem> Inventory(
        IReadOnlyList<DecodedNode> tree, FormIdResolver resolver, bool bigEndian)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var node in AllTopBySignature(tree, "CNTO"))
        {
            var bytes = Bytes(node);
            if (SkyrimRecordByteOrder.U32(bytes, 0, bigEndian) is not { } itemFormId)
            {
                continue;
            }

            var count = SkyrimRecordByteOrder.U32(bytes, 4, bigEndian) is { } stored ? unchecked((int)stored) : 0;
            items.Add(new RecordDetailListItem
            {
                Label = resolver.GetBestNameWithRefChain(itemFormId) ?? $"0x{itemFormId:X8}",
                Value = $"x{count}",
                LinkedFormId = itemFormId
            });
        }

        return items;
    }
}
