using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     The scanned ESM record tables (NPCs, creatures, races, head parts, etc.) keyed by FormID that the appearance
///     resolver looks up.
/// </summary>
internal sealed class NpcAppearanceIndex
{
    public BethesdaGame Game { get; init; } = BethesdaGame.Unknown;

    internal Dictionary<uint, LoadOrderRecordVersion> Sources { get; } = [];
    internal Dictionary<string, string> SourceHashes { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<uint, BethesdaMultitool.Core.Assets.AssetRecordOwner> StoredOwners { get; } = [];

    /// <summary>
    ///     Single-plugin index: whether that plugin's TES4 header carries the master flag (0x1). The Fallout 3 and New
    ///     Vegas facemod lookup needs a master-flagged file that contains the face owner's record.
    /// </summary>
    internal bool SourcePluginIsMaster { get; set; }

    /// <summary>
    ///     Load-order index, Fallout 3 and New Vegas only: every file that contains each NPC_ record, in load order,
    ///     with its master flag, for the facemod owner rule (the last master-flagged file).
    /// </summary>
    internal Dictionary<uint, IReadOnlyList<FalloutFaceModSourceFile>> NpcSourceFiles { get; } = [];

    internal BethesdaMultitool.Core.Assets.AssetRecordOwner Owner(uint? id, string signature)
    {
        if (id is { } value && Sources.TryGetValue(value, out var source))
            return BethesdaMultitool.Core.Assets.AssetRecordOwner.Selected(source, SourceHashes.GetValueOrDefault(source.FilePath));
        if (id is { } local && StoredOwners.TryGetValue(local, out var stored)) return stored;
        return BethesdaMultitool.Core.Assets.AssetRecordOwner.Unavailable(signature, id);
    }

    public Dictionary<uint, NpcScanEntry> Npcs { get; } =
        new();

    public Dictionary<uint, CreatureScanEntry> Creatures { get; } =
        new();

    public Dictionary<uint, RaceScanEntry> Races { get; } =
        new();

    public Dictionary<uint, HairScanEntry> Hairs { get; } =
        new();

    public Dictionary<uint, EyesScanEntry> Eyes { get; } =
        new();

    public Dictionary<uint, HdptScanEntry> HeadParts { get; } =
        new();

    public Dictionary<uint, ArmoScanEntry> Armors { get; } =
        new();

    public Dictionary<uint, ArmaAddonScanEntry> ArmorAddons { get; } =
        new();

    public Dictionary<uint, List<uint>> Outfits { get; } = new();
    /// <summary>Record-local Fallout 4 / Fallout 76 appearance limitations retained instead of accepting incomplete fields.</summary>
    internal Dictionary<uint, IReadOnlyList<string>> FalloutActorIssues { get; } = new();
    internal Dictionary<uint, uint> Fallout4NpcHairColorIds { get; } = new();
    internal Dictionary<uint, Fallout4HairColorSource?> Fallout4HairColors { get; } = new();
    /// <summary>Fallout 4 and 76 material swap records; null for one that changes nothing.</summary>
    internal Dictionary<uint, MaterialSwapTable?> MaterialSwaps { get; } = new();

    /// <summary>Fallout 4 and 76: the form each default object names (DFOB DATA), by the object's editor ID.</summary>
    internal Dictionary<string, uint> FalloutDefaultObjects { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<uint, OriginalSkyrimEquipSlot> EquipSlots { get; } = new();
    public Dictionary<uint, OriginalSkyrimDefaultObjects> DefaultObjects { get; } = new();
    internal bool HasUnresolvedDefaultObjects { get; set; }
    public Dictionary<uint, TextureSetRecord> TextureSets { get; } = new();

    public Dictionary<uint, WeapScanEntry> Weapons { get; } =
        new();

    /// <summary>Original-Skyrim AMMO model declarations, including unusable records with explicit preparation issues.</summary>
    public Dictionary<uint, OriginalSkyrimAmmoScanEntry> Ammunition { get; } = new();

    /// <summary>Authored quiver-limit settings and unreadable GMSTs that prevent assuming the original default.</summary>
    public Dictionary<uint, OriginalSkyrimQuiverSettingScanEntry> QuiverSettings { get; } = new();

    /// <summary>Skyrim: the magic effects of each permanent ability.</summary>
    internal Dictionary<uint, IReadOnlyList<uint>> Abilities { get; } = [];

    /// <summary>Skyrim: the scripts of each magic effect that has one.</summary>
    internal Dictionary<uint, IReadOnlyList<SkyrimEffectScript>> EffectScripts { get; } = [];

    /// <summary>Skyrim: the effect shader that each magic effect keeps on the person while it lasts.</summary>
    internal Dictionary<uint, uint> EffectGlows { get; } = [];

    /// <summary>Skyrim: the glow of each effect shader that has one.</summary>
    internal Dictionary<uint, BethesdaBodyGlow> BodyGlows { get; } = [];

    /// <summary>Skyrim: the art object of each visual effect.</summary>
    internal Dictionary<uint, uint> VisualEffectArt { get; } = [];

    /// <summary>Skyrim: the model of each art object.</summary>
    internal Dictionary<uint, string> ArtModels { get; } = [];

    public Dictionary<uint, PackageScanEntry> Packages { get; } =
        new();

    public Dictionary<uint, IdleScanEntry> Idles { get; } =
        new();

    public Dictionary<uint, List<uint>> IdleChildrenByParent { get; } =
        new();

    public Dictionary<uint, List<uint>> FormLists { get; } =
        new();

    public Dictionary<uint, List<uint>> LeveledItems { get; } =
        new();

    /// <summary>Full LVLI metadata used when an engine-family-specific preview context is available.</summary>
    public Dictionary<uint, LeveledListScanEntry> LeveledItemRecords { get; } =
        new();

    public Dictionary<uint, List<uint>> LeveledNpcs { get; } =
        new();

    /// <summary>Full LVLN metadata retained alongside the legacy flattened template lookup.</summary>
    public Dictionary<uint, LeveledListScanEntry> LeveledNpcRecords { get; } =
        new();

    public Dictionary<uint, CstyEntry> CombatStyles { get; } =
        new();
}
