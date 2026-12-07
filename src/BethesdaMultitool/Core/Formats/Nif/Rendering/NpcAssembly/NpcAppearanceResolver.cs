using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Stable façade for NPC appearance scanning and resolution.
/// </summary>
internal sealed class NpcAppearanceResolver
{
    private readonly NpcAppearanceFactory _appearanceFactory;
    private readonly NpcAppearanceIndex _index;

    private NpcAppearanceResolver(NpcAppearanceIndex index)
    {
        _index = index;
        _appearanceFactory = new NpcAppearanceFactory(index);
    }

    /// <summary>
    ///     A resolver over no records, for a source whose actors another composer owns: a Morrowind source
    ///     (MW-ACTORS-VIEW), whose actors MorrowindActorSource composes from the TES3 records, so no Morrowind actor
    ///     ever enters the TES4-family appearance factory.
    /// </summary>
    internal static NpcAppearanceResolver Empty(BethesdaGame game) => new(new NpcAppearanceIndex { Game = game });

    public int NpcCount => _index.Npcs.Count;

    public int CreatureCount => _index.Creatures.Count;

    public int RaceCount => _index.Races.Count;

    /// <summary>The game family established while the appearance index was decoded.</summary>
    internal BethesdaGame Game => _index.Game;

    internal IReadOnlyDictionary<uint, LoadOrderRecordVersion> Sources => _index.Sources;

    /// <summary>Requires the selected physical NPC and its authored VTCK winner; a voice directory never chooses an actor.</summary>
    internal string GetOriginalSkyrimSpeechVoice(uint npcFormId, LoadOrderSelectionView selection)
    {
        if (_index.Game != BethesdaGame.Skyrim || selection.Records.Game != BethesdaGame.Skyrim ||
            !_index.Npcs.TryGetValue(npcFormId, out var npc) || npc.TemplateFormId is > 0 ||
            npc.VoiceTypeFormId is not { } voice || !_index.Sources.TryGetValue(npcFormId, out var source) ||
            !selection.Index.Records.TryGetValue(npcFormId, out var actorIdentity) ||
            actorIdentity.DeletedByWinner || actorIdentity.TypeConflict || actorIdentity.HasAmbiguousWinningRecords ||
            actorIdentity.Winner.Signature != "NPC_" || actorIdentity.Winner.Offset != source.Offset ||
            !string.Equals(actorIdentity.Winner.FilePath, source.FilePath, StringComparison.OrdinalIgnoreCase) ||
            !selection.Index.Records.TryGetValue(voice, out var voiceIdentity) || voiceIdentity.DeletedByWinner ||
            voiceIdentity.TypeConflict || voiceIdentity.HasAmbiguousWinningRecords || voiceIdentity.Winner.Signature != "VTYP" ||
            !selection.Records.FormIdToEditorId.TryGetValue(voice, out var editorId) || string.IsNullOrWhiteSpace(editorId))
        {
            throw new NotSupportedException("The selected original Skyrim actor has no unambiguous source-bound voice type.");
        }
        return editorId;
    }

    /// <summary>Names the single input already supplied by the caller; selected multi-plugin identities stay intact.</summary>
    internal void DescribeSingleSource(string sourcePath)
    {
        if (_index.Sources.Count != 0) return;
        foreach (var (id, owner) in _index.StoredOwners.ToArray())
        {
            var named = owner with { FilePath = Path.GetFullPath(sourcePath), Plugin = Path.GetFileName(sourcePath) };
            _index.StoredOwners[id] = named;
            if (_index.Creatures.TryGetValue(id, out var creature))
                _index.Creatures[id] = creature with { AssetOwner = named };
        }
    }

    internal BethesdaMultitool.Core.Assets.AssetRecordOwner WeaponAssetOwner(WeapScanEntry weapon)
    {
        var ids = _index.Weapons.Where(pair => ReferenceEquals(pair.Value, weapon)).Select(pair => pair.Key).ToArray();
        return ids.Length == 1 ? _index.Owner(ids[0], "WEAP") :
            BethesdaMultitool.Core.Assets.AssetRecordOwner.Unavailable("WEAP", null);
    }

    internal static NpcAppearanceResolver Build(PluginLoadOrder order, LoadOrderRecordIndex selection,
        CancellationToken cancellationToken = default) =>
        new(NpcAppearanceSelection.Build(order, selection, cancellationToken));

    /// <summary>Scans an ESM and builds a resolver over its NPC/creature/race/weapon records.</summary>
    public static NpcAppearanceResolver Build(byte[] esmData, bool bigEndian)
    {
        return Build(esmData, bigEndian, null, default);
    }

    /// <summary>
    ///     Scans one loaded plugin using its filename and master list to distinguish game families
    ///     with overlapping header versions, retaining its stored record identities and source path.
    /// </summary>
    /// <param name="esmData">The already loaded plugin bytes; the source file is not read again.</param>
    /// <param name="bigEndian">Whether the loaded plugin uses big-endian record values.</param>
    /// <param name="sourcePath">The plugin path used for game identification and record ownership.</param>
    /// <returns>The appearance resolver for the supplied standalone source.</returns>
    /// <exception cref="ArgumentException">The source path is null, empty, or whitespace.</exception>
    internal static NpcAppearanceResolver Build(byte[] esmData, bool bigEndian, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var resolver = new NpcAppearanceResolver(
            NpcAppearanceIndexBuilder.Build(esmData, bigEndian, sourcePath: sourcePath));
        resolver.DescribeSingleSource(sourcePath);
        return resolver;
    }

    internal static NpcAppearanceResolver Build(
        byte[] esmData,
        bool bigEndian,
        Action<NpcAppearanceIndexBuildTiming>? timingSink,
        CancellationToken cancellationToken,
        LocalizedStringTables? localizedStrings = null)
    {
        var index = NpcAppearanceIndexBuilder.Build(
            esmData,
            bigEndian,
            timingSink,
            cancellationToken,
            localizedStrings);
        return new NpcAppearanceResolver(index);
    }

    /// <summary>
    ///     Builds from the descriptor index and memory mapping retained by the ESM analysis session,
    ///     avoiding a second whole-file read and flat record traversal when the Actors tab opens.
    /// </summary>
    internal static NpcAppearanceResolver Build(
        IMemoryAccessor esmAccessor,
        long esmLength,
        IReadOnlyList<DetectedMainRecord> analyzedRecords,
        bool bigEndian,
        BethesdaGame game,
        Action<NpcAppearanceIndexBuildTiming>? timingSink = null,
        CancellationToken cancellationToken = default,
        LocalizedStringTables? localizedStrings = null)
    {
        var index = NpcAppearanceIndexBuilder.Build(
            esmAccessor,
            esmLength,
            analyzedRecords,
            bigEndian,
            game,
            timingSink,
            cancellationToken,
            localizedStrings);
        return new NpcAppearanceResolver(index);
    }

    /// <summary>Resolves an NPC by FormID, using exact generated inventory when supplied, or returns null for a missing NPC.</summary>
    public NpcAppearance? ResolveHeadOnly(
        uint formId,
        string pluginName,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        if (!_index.Npcs.TryGetValue(formId, out var npc))
        {
            return null;
        }

        return _appearanceFactory.Build(formId, npc, pluginName, previewPlayerLevel, generation);
    }

    /// <summary>Resolves the head-only appearance of every NPC, optionally skipping unnamed ones.</summary>
    public List<NpcAppearance> ResolveAllHeadOnly(
        string pluginName,
        bool filterNamed = false,
        ushort? previewPlayerLevel = null)
    {
        var results = new List<NpcAppearance>();
        foreach (var (formId, npc) in _index.Npcs)
        {
            if (filterNamed && string.IsNullOrEmpty(npc.FullName))
            {
                continue;
            }

            results.Add(_appearanceFactory.Build(formId, npc, pluginName, previewPlayerLevel));
        }

        return results;
    }

    /// <summary>
    ///     Builds an appearance from a runtime NPC record captured in a DMP, layering in any live weapon/equipment
    ///     selection.
    /// </summary>
    public NpcAppearance ResolveFromDmpRecord(
        NpcRecord npcRecord,
        string pluginName,
        NpcWeaponResolver.RuntimeWeaponSelection? runtimeWeaponSelection = null,
        NpcEquipmentResolver.RuntimeEquipmentSelection? runtimeEquipmentSelection = null,
        ushort? previewPlayerLevel = null)
    {
        return _appearanceFactory.BuildFromDmpRecord(
            npcRecord,
            pluginName,
            runtimeWeaponSelection,
            runtimeEquipmentSelection,
            previewPlayerLevel);
    }

    public IReadOnlyDictionary<uint, NpcScanEntry> GetAllNpcs()
    {
        return _index.Npcs;
    }

    public IReadOnlyDictionary<uint, CreatureScanEntry> GetAllCreatures()
    {
        return _index.Creatures;
    }

    /// <summary>Sets the creature roster of a newly built dump resolver before any viewer consumes it.</summary>
    internal void UseCapturedCreatures(IReadOnlyList<CreatureRecord> creatures)
    {
        var roster = CreatureRecordScanner.FromDump(creatures, _index.Creatures);
        _index.Creatures.Clear();
        foreach (var (formId, appearance) in roster)
            _index.Creatures.Add(formId, appearance);
    }

    public IReadOnlyDictionary<uint, RaceScanEntry> GetAllRaces()
    {
        return _index.Races;
    }

    public bool TryGetNpc(uint formId, out NpcScanEntry npc)
    {
        return _index.Npcs.TryGetValue(formId, out npc!);
    }

    /// <summary>Resolves the mesh path of a weapon by its item FormID, or <c>null</c> if unknown.</summary>
    public string? ResolveWeaponMeshPath(uint itemFormId)
    {
        return ResolveWeaponEntry(itemFormId)?.ModelPath;
    }

    /// <summary>Returns the weapon restriction imposed by the given combat-style FormID (or <c>None</c> if absent).</summary>
    public WeaponRestriction GetWeaponRestriction(uint? combatStyleFormId)
    {
        if (combatStyleFormId is { } id &&
            _index.CombatStyles.TryGetValue(id, out var csty))
        {
            return csty.Restriction;
        }

        return WeaponRestriction.None;
    }

    /// <summary>Resolves the scanned weapon entry for an item FormID, or <c>null</c> if it is not a known weapon.</summary>
    public WeapScanEntry? ResolveWeaponEntry(uint itemFormId)
    {
        if (_index.Weapons.TryGetValue(itemFormId, out var weapon))
        {
            return weapon;
        }

        return ResolveLeveledWeaponEntry(itemFormId, 3);
    }

    /// <summary>
    ///     Collects every reachable weapon for a single inventory FormId, expanding
    ///     leveled item lists. Used by selection scoring (vs <see cref="ResolveWeaponEntry" />
    ///     which returns the first match for backward compat).
    /// </summary>
    public void CollectWeaponEntries(uint itemFormId, List<WeapScanEntry> sink)
    {
        CollectWeaponEntries(itemFormId, sink, 5);
    }

    private void CollectWeaponEntries(uint formId, List<WeapScanEntry> sink, int maxDepth)
    {
        if (maxDepth <= 0)
        {
            return;
        }

        if (_index.Weapons.TryGetValue(formId, out var weapon))
        {
            sink.Add(weapon);
            return;
        }

        if (_index.LeveledItems.TryGetValue(formId, out var entries))
        {
            foreach (var entryFormId in entries)
            {
                CollectWeaponEntries(entryFormId, sink, maxDepth - 1);
            }
        }
    }

    private WeapScanEntry? ResolveLeveledWeaponEntry(uint formId, int maxDepth)
    {
        if (maxDepth <= 0)
        {
            return null;
        }

        if (!_index.LeveledItems.TryGetValue(formId, out var entries))
        {
            return null;
        }

        foreach (var entryFormId in entries)
        {
            if (_index.Weapons.TryGetValue(entryFormId, out var weapon))
            {
                return weapon;
            }

            var nested = ResolveLeveledWeaponEntry(entryFormId, maxDepth - 1);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }
}
