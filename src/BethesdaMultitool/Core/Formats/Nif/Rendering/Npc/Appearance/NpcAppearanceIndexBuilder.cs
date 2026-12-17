using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Scans an ESM once and builds the <see cref="NpcAppearanceIndex" /> of all appearance-relevant record types.</summary>
internal static class NpcAppearanceIndexBuilder
{
    internal static NpcAppearanceIndex Build(
        byte[] esmData,
        bool bigEndian,
        Action<NpcAppearanceIndexBuildTiming>? timingSink = null,
        CancellationToken cancellationToken = default,
        LocalizedStringTables? localizedStrings = null,
        string? sourcePath = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var format = PluginFormat.Detect(esmData);
        var scanTimer = Stopwatch.StartNew();
        var records = EsmRecordParser.ScanAllRecords(esmData, bigEndian, format);
        scanTimer.Stop();
        timingSink?.Invoke(new NpcAppearanceIndexBuildTiming(
            "record-descriptor-rescan",
            scanTimer.Elapsed,
            records.Count,
            0,
            esmData.LongLength));

        var game = sourcePath is null
            ? format.Game
            : GameDetector.DetectFromBytes(esmData, Path.GetFileName(sourcePath)).Game;
        var index = new NpcAppearanceIndex { Game = game, SourcePluginIsMaster = IsMasterPlugin(esmData) };
        var isLocalized = IsLocalizedPlugin(esmData);
        var sourceHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(esmData));
        var decodeTimer = Stopwatch.StartNew();
        var decodedRecords = 0;
        long decodedBytes = 0;

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsAppearanceRecord(record.Signature, index.Game))
            {
                continue;
            }

            decodedRecords++;
            decodedBytes += record.DataSize;
            ProcessRecord(index, esmData, bigEndian, record, localizedStrings, isLocalized);
            RetainOwner(index, record.FormId, new("StoredBytes", record.Signature, record.FormId,
                null, null, null, record.Offset, record.Flags, sourceHash));
        }

        decodeTimer.Stop();
        timingSink?.Invoke(new NpcAppearanceIndexBuildTiming(
            "appearance-record-decode",
            decodeTimer.Elapsed,
            records.Count,
            decodedRecords,
            decodedBytes));

        return index;
    }

    /// <summary>
    ///     Builds the appearance index from the record descriptors retained by the ESM analysis pass.
    ///     Only appearance-relevant record payloads are read through the session-owned mapping; the
    ///     whole plugin is neither copied nor traversed a second time.
    /// </summary>
    internal static NpcAppearanceIndex Build(
        IMemoryAccessor esmAccessor,
        long esmLength,
        IReadOnlyList<DetectedMainRecord> analyzedRecords,
        bool bigEndian,
        BethesdaGame game,
        Action<NpcAppearanceIndexBuildTiming>? timingSink = null,
        CancellationToken cancellationToken = default,
        LocalizedStringTables? localizedStrings = null,
        bool? isLocalized = null)
    {
        ArgumentNullException.ThrowIfNull(esmAccessor);
        ArgumentNullException.ThrowIfNull(analyzedRecords);
        cancellationToken.ThrowIfCancellationRequested();

        // The analysis session has already resolved the game from the plugin header and master
        // list. Keep that authoritative identity: HEDR alone cannot distinguish every member of
        // the 24-byte-header family. The prefix probe is only for synthetic/legacy callers that
        // have no analyzed game identity.
        var resolvedGame = game != BethesdaGame.Unknown
            ? game
            : DetectPluginFormat(esmAccessor, esmLength).Game;
        // Both descriptor scanners omit TES4 itself. Read only its fixed prefix, once, not
        // another record traversal, so missing tables cannot make IDs look like inline text.
        var header = ReadPluginHeader(esmAccessor, esmLength, isLocalized is null);
        var index = new NpcAppearanceIndex
        {
            Game = resolvedGame,
            SourcePluginIsMaster = header is not null && IsMasterPlugin(header)
        };
        var localized = isLocalized ?? (header is not null && IsLocalizedPlugin(header));
        var decodeTimer = Stopwatch.StartNew();
        var decodedRecords = 0;
        long decodedBytes = 0;

        foreach (var analyzedRecord in analyzedRecords)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsAppearanceRecord(analyzedRecord.RecordType, index.Game))
            {
                continue;
            }
            if (!TryReadLocalRecord(
                    esmAccessor,
                    esmLength,
                    analyzedRecord,
                    out var recordData,
                    out var record))
            {
                if (index.Game == BethesdaGame.Skyrim && analyzedRecord.RecordType == "DOBJ")
                    index.HasUnresolvedDefaultObjects = true;
                if (index.Game == BethesdaGame.Skyrim && analyzedRecord.RecordType == "AMMO")
                {
                    index.Ammunition[analyzedRecord.FormId] = new OriginalSkyrimAmmoScanEntry
                    {
                        FormId = analyzedRecord.FormId,
                        PreparationIssues = ["Skyrim AMMO payload is unavailable from its selected descriptor."]
                    };
                    RetainOwner(index, analyzedRecord.FormId, new("MappedRecord", analyzedRecord.RecordType,
                        analyzedRecord.FormId, null, null, null, analyzedRecord.Offset, analyzedRecord.Flags));
                }
                if (index.Game == BethesdaGame.Skyrim && analyzedRecord.RecordType == "GMST")
                {
                    index.QuiverSettings[analyzedRecord.FormId] = new OriginalSkyrimQuiverSettingScanEntry
                    {
                        FormId = analyzedRecord.FormId,
                        PreparationIssues = ["Skyrim GMST payload is unavailable; a quiver-limit override cannot be excluded."]
                    };
                    RetainOwner(index, analyzedRecord.FormId, new("MappedRecord", analyzedRecord.RecordType,
                        analyzedRecord.FormId, null, null, null, analyzedRecord.Offset, analyzedRecord.Flags));
                }
                continue;
            }

            decodedRecords++;
            decodedBytes += analyzedRecord.DataSize;
            ProcessRecord(index, recordData, bigEndian, record, localizedStrings, localized);
            RetainOwner(index, record.FormId, new("MappedRecord", record.Signature, record.FormId,
                null, null, null, analyzedRecord.Offset, record.Flags));
        }

        decodeTimer.Stop();
        timingSink?.Invoke(new NpcAppearanceIndexBuildTiming(
            "appearance-record-decode",
            decodeTimer.Elapsed,
            analyzedRecords.Count,
            decodedRecords,
            decodedBytes));
        return index;
    }

    /// <summary>Reads the localized bit only from an original TES4/4SET plugin header.</summary>
    internal static bool IsLocalizedPlugin(ReadOnlySpan<byte> header)
    {
        if (header.Length < 12) return false;
        var bigEndian = header.StartsWith("4SET"u8);
        if (!bigEndian && !header.StartsWith("TES4"u8)) return false;
        var flags = bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(header[8..12])
            : BinaryPrimitives.ReadUInt32LittleEndian(header[8..12]);
        return (flags & 0x80) != 0;
    }

    /// <summary>
    ///     Reads the master bit (0x1) only from an original TES4/4SET plugin header. Anything else, a memory image
    ///     included, is not a master, so the Fallout facemod lookup finds no master owner there.
    /// </summary>
    /// <param name="header">At least the first 12 bytes of the plugin.</param>
    /// <returns>Whether the plugin header carries the master flag.</returns>
    internal static bool IsMasterPlugin(ReadOnlySpan<byte> header)
    {
        if (header.Length < 12)
        {
            return false;
        }

        var bigEndian = header.StartsWith("4SET"u8);
        if (!bigEndian && !header.StartsWith("TES4"u8))
        {
            return false;
        }

        var flags = bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(header[8..12])
            : BinaryPrimitives.ReadUInt32LittleEndian(header[8..12]);
        return (flags & 0x1) != 0;
    }

    /// <summary>
    ///     Reads the fixed 12-byte TES4/4SET prefix one time, for both the master and the localized flag.
    /// </summary>
    /// <param name="accessor">The plugin bytes.</param>
    /// <param name="length">The plugin length in bytes.</param>
    /// <param name="localizedFlagNeeded">
    ///     True when the caller did not supply the localized flag. A short read then fails instead of guessing that
    ///     the names are inline.
    /// </param>
    /// <returns>The header, or null when the plugin is shorter than 12 bytes or the read came up short.</returns>
    private static byte[]? ReadPluginHeader(IMemoryAccessor accessor, long length, bool localizedFlagNeeded)
    {
        if (length < 12)
        {
            return null;
        }

        var header = new byte[12];
        if (accessor.ReadArray(0, header, 0, header.Length) == header.Length)
        {
            return header;
        }

        if (localizedFlagNeeded)
        {
            throw new InvalidDataException("Could not read the plugin header needed to interpret NPC names.");
        }

        return null;
    }

    private static void RetainOwner(NpcAppearanceIndex index, uint id, BethesdaMultitool.Core.Assets.AssetRecordOwner owner)
    {
        if (index.StoredOwners.ContainsKey(id))
            owner = owner with { Status = "AmbiguousStoredOccurrence", RecordOffset = null };
        index.StoredOwners[id] = owner;
        if (index.Creatures.TryGetValue(id, out var creature))
            index.Creatures[id] = creature with { AssetOwner = owner };
    }

    private static bool TryReadLocalRecord(
        IMemoryAccessor accessor,
        long esmLength,
        DetectedMainRecord source,
        out byte[] recordData,
        out AnalyzerRecordInfo record)
    {
        recordData = [];
        record = null!;

        var headerSize = source.HeaderSize;
        var dataSize = (long)source.DataSize;
        var dataStart = source.Offset + headerSize;
        if (headerSize <= 0 ||
            source.Offset < 0 ||
            dataStart < source.Offset ||
            dataSize < 0 ||
            dataStart > esmLength ||
            dataSize > esmLength - dataStart ||
            dataSize > int.MaxValue - headerSize)
        {
            return false;
        }

        // The scanners consume payload bytes through NpcRecordDataReader, whose existing contract
        // expects a record-relative header. Leave that small prefix zeroed and read only the payload;
        // no scanner observes header bytes, and compressed payloads still follow the same decoder.
        recordData = new byte[headerSize + (int)dataSize];
        var bytesRead = accessor.ReadArray(dataStart, recordData, headerSize, (int)dataSize);
        if (bytesRead != dataSize)
        {
            recordData = [];
            return false;
        }

        record = new AnalyzerRecordInfo
        {
            Signature = source.RecordType,
            FormId = source.FormId,
            Flags = source.Flags,
            DataSize = source.DataSize,
            Offset = 0,
            TotalSize = checked((uint)(headerSize + dataSize)),
            RecordHeaderSize = headerSize
        };
        return true;
    }

    private static PluginFormat DetectPluginFormat(IMemoryAccessor accessor, long esmLength)
    {
        var prefixLength = (int)Math.Min(esmLength, 64);
        if (prefixLength <= 0)
        {
            return PluginFormat.Fnv;
        }

        var prefix = new byte[prefixLength];
        return accessor.ReadArray(0, prefix, 0, prefixLength) == prefixLength
            ? PluginFormat.Detect(prefix)
            : PluginFormat.Fnv;
    }

    internal static bool IsAppearanceRecord(string signature, BethesdaGame game = BethesdaGame.Unknown)
    {
        return signature is
            "NPC_" or "CREA" or "RACE" or "HAIR" or "EYES" or "HDPT" or
            "ARMO" or "CLOT" or "ARMA" or "WEAP" or "PACK" or "IDLE" or
            "FLST" or "LVLI" or "LVLN" or "CSTY" or "OTFT" ||
            (game == BethesdaGame.Skyrim && signature is "TXST" or "EQUP" or "DOBJ" or "AMMO" or "GMST" or "SPEL" or "MGEF" or "RFCT" or "ARTO" or "EFSH") ||
            (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && signature == "TXST") ||
            (game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && signature is "MSWP" or "DFOB") ||
            (game == BethesdaGame.Fallout4 && signature == "CLFM");
    }

    private static void ProcessRecord(
        NpcAppearanceIndex index,
        byte[] esmData,
        bool bigEndian,
        AnalyzerRecordInfo record,
        LocalizedStringTables? localizedStrings,
        bool isLocalized)
    {
        if (index.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 &&
            FalloutActorAppearanceRecordScanner.Process(index, esmData, bigEndian, record, localizedStrings, isLocalized))
        {
            return;
        }

        switch (record.Signature)
        {
            case "NPC_":
                AddIfPresent(index.Npcs, record.FormId,
                    NpcRecordScanner.Process(esmData, bigEndian, record, index.Game, localizedStrings, isLocalized));
                break;
            case "CREA":
                AddIfPresent(index.Creatures, record.FormId,
                    CreatureRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "RACE":
                AddIfPresent(index.Races, record.FormId, RaceRecordScanner.Process(esmData, bigEndian, record, index.Game));
                break;
            case "HAIR":
                AddIfPresent(index.Hairs, record.FormId, HairRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "EYES":
                AddIfPresent(index.Eyes, record.FormId, EyesRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "HDPT":
                AddIfPresent(index.HeadParts, record.FormId,
                    HeadPartRecordScanner.Process(esmData, bigEndian, record, index.Game));
                break;
            case "ARMO":
            case "CLOT":
                AddIfPresent(index.Armors, record.FormId,
                    ArmorRecordScanner.Process(esmData, bigEndian, record, index.Game));
                break;
            case "ARMA":
                AddIfPresent(index.ArmorAddons, record.FormId,
                    ArmorAddonRecordScanner.Process(esmData, bigEndian, record, index.Game));
                break;
            case "TXST" when index.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas:
                AddIfPresent(index.TextureSets, record.FormId,
                    TextureSetRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "EQUP" when index.Game == BethesdaGame.Skyrim:
                index.EquipSlots[record.FormId] = OriginalSkyrimEquipmentSourceScanner.ReadSlot(esmData, bigEndian, record);
                break;
            case "DOBJ" when index.Game == BethesdaGame.Skyrim:
                index.DefaultObjects[record.FormId] = OriginalSkyrimEquipmentSourceScanner.ReadDefaults(esmData, bigEndian, record);
                break;
            case "OTFT" when index.Game == BethesdaGame.Skyrim:
                AddIfPresent(index.Outfits, record.FormId,
                    FormListRecordScanner.Process(esmData, bigEndian, record, "INAM"));
                break;
            case "WEAP":
                AddIfPresent(index.Weapons, record.FormId,
                    WeaponRecordScanner.Process(esmData, bigEndian, record, index.Game));
                break;
            case "AMMO" when index.Game == BethesdaGame.Skyrim:
                index.Ammunition[record.FormId] = OriginalSkyrimAmmoRecordScanner.Process(esmData, bigEndian, record);
                break;
            case "GMST" when index.Game == BethesdaGame.Skyrim:
                AddIfPresent(index.QuiverSettings, record.FormId,
                    OriginalSkyrimAmmoRecordScanner.ProcessQuiverSetting(esmData, bigEndian, record));
                break;
            case "SPEL" or "MGEF" or "RFCT" or "ARTO" or "EFSH" when index.Game == BethesdaGame.Skyrim:
                ProcessAbilityRecord(index, esmData, bigEndian, record);
                break;
            case "PACK":
                AddIfPresent(index.Packages, record.FormId, PackageRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "IDLE":
            {
                var idle = IdleRecordScanner.Process(esmData, bigEndian, record);
                AddIfPresent(index.Idles, record.FormId, idle);
                if (idle?.ParentIdleFormId is uint parentIdleFormId)
                {
                    if (!index.IdleChildrenByParent.TryGetValue(parentIdleFormId, out var children))
                    {
                        children = [];
                        index.IdleChildrenByParent[parentIdleFormId] = children;
                    }

                    children.Add(record.FormId);
                }

                break;
            }
            case "FLST":
                AddIfPresent(index.FormLists, record.FormId,
                    FormListRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "LVLI":
                AddLeveledList(
                    index.LeveledItemRecords,
                    index.LeveledItems,
                    record.FormId,
                    LeveledListRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "LVLN":
                AddLeveledList(
                    index.LeveledNpcRecords,
                    index.LeveledNpcs,
                    record.FormId,
                    LeveledListRecordScanner.Process(esmData, bigEndian, record));
                break;
            case "CSTY":
                AddIfPresent(index.CombatStyles, record.FormId,
                    CombatStyleRecordScanner.Process(esmData, bigEndian, record));
                break;
        }
    }

    private static void ProcessAbilityRecord(NpcAppearanceIndex index, byte[] esmData, bool bigEndian, AnalyzerRecordInfo record)
    {
        switch (record.Signature)
        {
            case "SPEL":
                AddIfPresent(index.Abilities, record.FormId, SkyrimAbilityRecordScanner.Spell(esmData, bigEndian, record));
                break;
            case "MGEF":
                AddIfPresent(index.EffectScripts, record.FormId, SkyrimAbilityRecordScanner.MagicEffect(esmData, bigEndian, record));
                if (SkyrimAbilityRecordScanner.MagicEffectGlow(esmData, bigEndian, record) is { } shader)
                {
                    index.EffectGlows[record.FormId] = shader;
                }

                break;
            case "EFSH":
                AddIfPresent(index.BodyGlows, record.FormId, SkyrimBodyGlowScanner.Read(esmData, bigEndian, record));
                break;
            case "ARTO":
                AddIfPresent(index.ArtModels, record.FormId, SkyrimAbilityRecordScanner.ArtObject(esmData, bigEndian, record));
                break;
            case "RFCT" when SkyrimAbilityRecordScanner.VisualEffect(esmData, bigEndian, record) is { } art:
                index.VisualEffectArt[record.FormId] = art;
                break;
        }
    }

    private static void AddIfPresent<TValue>(
        Dictionary<uint, TValue> index,
        uint formId,
        TValue? value)
        where TValue : class
    {
        if (value != null)
        {
            index[formId] = value;
        }
    }

    private static void AddIfPresent(
        Dictionary<uint, List<uint>> index,
        uint formId,
        List<uint>? value)
    {
        if (value != null)
        {
            index[formId] = value;
        }
    }

    private static void AddLeveledList(
        Dictionary<uint, LeveledListScanEntry> detailedIndex,
        Dictionary<uint, List<uint>> flattenedIndex,
        uint formId,
        LeveledListScanEntry? value)
    {
        if (value == null)
        {
            return;
        }

        detailedIndex[formId] = value;
        if (value.Entries.Count > 0)
        {
            flattenedIndex[formId] = value.Entries.Select(static entry => entry.FormId).ToList();
        }
    }
}

internal sealed record NpcAppearanceIndexBuildTiming(
    string Stage,
    TimeSpan Elapsed,
    int RecordsVisited,
    int RecordsDecoded,
    long BytesRead);
