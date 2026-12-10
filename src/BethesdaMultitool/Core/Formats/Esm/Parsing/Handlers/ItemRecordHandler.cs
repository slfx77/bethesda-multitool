using System.Buffers;
using System.Buffers.Binary;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Handles parsing of KEYM, ARMO, MISC, and CONT records
///     from ESM data and runtime structs.
/// </summary>
internal sealed class ItemRecordHandler(RecordParserContext context) : RecordHandlerBase(context)
{
    /// <summary>
    ///     Parse all Key records from the scan result.
    /// </summary>
    internal List<KeyRecord> ParseKeys()
    {
        var keys = ParseRecordList("KEYM", 1024,
            ParseKeyFromAccessor,
            record => new KeyRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeOverlayRecords(keys, [0x2E], k => k.FormId,
            (reader, entry) => reader.ReadRuntimeKey(entry),
            MergeKeyRuntimeData,
            "keys");

        return keys;
    }

    private KeyRecord? ParseKeyFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new KeyRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        string? iconPath = null;
        string? messageIconPath = null;
        byte[]? textureHashData = null;
        var value = 0;
        float weight = 0;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);
            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "FULL":
                    fullName = Context.ReadFullName(subData);
                    break;
                case "MODL":
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "ICON":
                    iconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MICO":
                    messageIconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MODT" when sub.DataLength > 0:
                    textureHashData = subData.ToArray();
                    break;
                case "DATA" when sub.DataLength >= 8:
                {
                    if (SubrecordSchemaView.TryRead("DATA", "KEYM", subData, record.IsBigEndian) is { } v)
                    {
                        value = v.Int32("Value");
                        weight = v.Float("Weight");
                    }

                    break;
                }
            }
        }

        if (!string.IsNullOrEmpty(editorId))
        {
            Context.FormIdToEditorId[record.FormId] = editorId;
        }

        if (!string.IsNullOrEmpty(fullName))
        {
            Context.FormIdToFullName[record.FormId] = fullName;
        }

        return new KeyRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            IconPath = iconPath,
            MessageIconPath = messageIconPath,
            TextureHashData = textureHashData,
            Value = value,
            Weight = weight,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    internal static bool IsModernArmorAddonReference(BethesdaGame game, ReadOnlySpan<byte> data)
    {
        // A real NIF path cannot fit in four bytes. Restrict the overload to formats whose generated
        // schemas define ARMO.MODL as an ARMA reference, keeping legacy TES4/Fallout MODL strings intact.
        return data.Length == sizeof(uint) &&
               game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76;
    }

    private static KeyRecord MergeKeyRuntimeData(KeyRecord existing, KeyRecord runtime)
    {
        return existing with
        {
            EditorId = existing.EditorId ?? runtime.EditorId,
            FullName = existing.FullName ?? runtime.FullName,
            ModelPath = existing.ModelPath ?? runtime.ModelPath,
            Value = existing.Value != 0 ? existing.Value : runtime.Value,
            Weight = Math.Abs(existing.Weight) > float.Epsilon ? existing.Weight : runtime.Weight,
            Offset = existing.Offset != 0 ? existing.Offset : runtime.Offset,
            IsBigEndian = existing.IsBigEndian || runtime.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse all Armor records from the scan result.
    /// </summary>
    internal List<ArmorRecord> ParseArmor()
    {
        var armor = ParseRecordList("ARMO", 4096, ParseArmorFromAccessor,
            record => new ArmorRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeRecords(armor, 0x18, a => a.FormId,
            (reader, entry) => reader.ReadRuntimeArmor(entry), "armor");

        return armor;
    }

    private ArmorRecord? ParseArmorFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new ArmorRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        string? maleWorldModelPath = null;
        string? femaleWorldModelPath = null;
        uint? scriptFormId = null;
        string? iconPath = null;
        string? messageIconPath = null;
        byte[]? textureHashData = null;
        ObjectBounds? bounds = null;
        var value = 0;
        var health = 0;
        float weight = 0;
        float damageThreshold = 0;
        var damageResistance = 0;
        uint bipedFlags = 0;
        byte generalFlags = 0;
        var equipmentType = EquipmentType.None;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "FULL":
                    fullName = Context.ReadFullName(subData);
                    break;
                // Skyrim/FO4/FO76 overload ARMO MODL as a four-byte ARMA FormID. Treating that
                // little-endian ID as a C string created paths such as "J.\x01", which the world
                // renderer then attempted to open as NIFs. Legacy ARMO records use MODL for the
                // worn/biped model; retain that field without confusing an armature reference for it.
                case "MODL" when !IsModernArmorAddonReference(Context.Game, subData):
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "SCRI" when sub.DataLength == 4:
                    scriptFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                // Across the TES4+ ARMO layouts, MOD2/MOD4 are the male/female dropped-world
                // models. A placed ARMO must use one of these instead of its skinned biped mesh.
                case "MOD2":
                    maleWorldModelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MOD4":
                    femaleWorldModelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "ICON":
                    iconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MICO":
                    messageIconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MODT" when sub.DataLength > 0:
                    textureHashData = subData.ToArray();
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "DATA" when sub.DataLength >= 12:
                {
                    if (SubrecordSchemaView.TryRead("DATA", "ARMO", subData, record.IsBigEndian) is { } v)
                    {
                        value = v.Int32("Value");
                        health = v.Int32("Health");
                        weight = v.Float("Weight");
                    }

                    break;
                }
                case "DNAM" when sub.DataLength >= 2:
                    (damageResistance, damageThreshold) = ArmorDefenseData.Read(subData, record.IsBigEndian);
                    break;
                case "BMDT" when sub.DataLength >= 8:
                {
                    if (SubrecordSchemaView.TryRead("BMDT", null, subData, record.IsBigEndian) is { } v)
                    {
                        bipedFlags = v.UInt32("BipedFlags");
                        generalFlags = v.Byte("GeneralFlags");
                    }

                    break;
                }
                case "ETYP" when sub.DataLength == 4:
                {
                    var etypValue = record.IsBigEndian
                        ? BinaryPrimitives.ReadInt32BigEndian(subData)
                        : BinaryPrimitives.ReadInt32LittleEndian(subData);
                    if (etypValue >= -1 && etypValue <= 13)
                    {
                        equipmentType = (EquipmentType)etypValue;
                    }

                    break;
                }
            }
        }

        return new ArmorRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            WorldModelPath = maleWorldModelPath ?? femaleWorldModelPath,
            ScriptFormId = scriptFormId,
            IconPath = iconPath,
            MessageIconPath = messageIconPath,
            TextureHashData = textureHashData,
            Bounds = bounds,
            Value = value,
            Health = health,
            Weight = weight,
            DamageThreshold = damageThreshold,
            DamageResistance = damageResistance,
            BipedFlags = bipedFlags,
            GeneralFlags = generalFlags,
            EquipmentType = equipmentType,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse all Misc Item records from the scan result.
    /// </summary>
    internal List<MiscItemRecord> ParseMiscItems()
    {
        var miscItems = ParseRecordList("MISC", 4096, ParseMiscItemFromAccessor,
            record => new MiscItemRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeRecords(miscItems, 0x1F, m => m.FormId,
            (reader, entry) => reader.ReadRuntimeMiscItem(entry), "misc items");

        return miscItems;
    }

    private MiscItemRecord? ParseMiscItemFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new MiscItemRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        string? iconPath = null;
        string? messageIconPath = null;
        byte[]? textureHashData = null;
        ObjectBounds? bounds = null;
        uint? scriptFormId = null;
        var value = 0;
        float weight = 0;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "FULL":
                    fullName = Context.ReadFullName(subData);
                    break;
                case "MODL":
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "ICON":
                    iconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MICO":
                    messageIconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MODT" when sub.DataLength > 0:
                    textureHashData = subData.ToArray();
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "DATA" when sub.DataLength >= 8:
                {
                    if (SubrecordSchemaView.TryRead("DATA", "MISC", subData, record.IsBigEndian) is { } v)
                    {
                        value = v.Int32("Value");
                        weight = v.Float("Weight");
                    }

                    break;
                }
                case "SCRI" when sub.DataLength == 4:
                    scriptFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
            }
        }

        return new MiscItemRecord
        {
            FormId = record.FormId,
            ScriptFormId = scriptFormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            IconPath = iconPath,
            MessageIconPath = messageIconPath,
            TextureHashData = textureHashData,
            Bounds = bounds,
            Value = value,
            Weight = weight,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse all Container records from the scan result.
    /// </summary>
    internal List<ContainerRecord> ParseContainers()
    {
        var containerRecords = Context.GetRecordListByType("CONT");
        var containers = new List<ContainerRecord>(containerRecords.Count);

        // Track FormIDs from ESM records to avoid duplicates when merging runtime data
        var esmFormIds = new HashSet<uint>();

        if (Context.Accessor == null)
        {
            // Without accessor, use basic parsing (no CNTO parsing)
            foreach (var record in containerRecords)
            {
                containers.Add(new ContainerRecord
                {
                    FormId = record.FormId,
                    EditorId = Context.GetEditorId(record.FormId),
                    FullName = Context.FindFullNameNear(record.Offset),
                    Offset = record.Offset,
                    IsBigEndian = record.IsBigEndian
                });
                esmFormIds.Add(record.FormId);
            }
        }
        else
        {
            // With accessor, read full record data for CNTO subrecord parsing
            var buffer = ArrayPool<byte>.Shared.Rent(16384);
            try
            {
                foreach (var record in containerRecords)
                {
                    var container = ParseContainerFromAccessor(record, buffer);
                    if (container != null)
                    {
                        containers.Add(container);
                        esmFormIds.Add(container.FormId);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        // Merge containers from runtime struct reading
        if (Context.RuntimeReader != null)
        {
            // Enrich ESM containers with runtime contents (current game state)
            var runtimeEnrichments = new Dictionary<uint, ContainerRecord>();
            foreach (var entry in Context.ScanResult.RuntimeEditorIds)
            {
                if (entry.FormType != 0x1B || !esmFormIds.Contains(entry.FormId))
                {
                    continue;
                }

                var rtc = Context.RuntimeReader.ReadRuntimeContainer(entry);
                if (rtc != null && rtc.Contents.Count > 0)
                {
                    runtimeEnrichments[entry.FormId] = rtc;
                }
            }

            if (runtimeEnrichments.Count > 0)
            {
                for (var i = 0; i < containers.Count; i++)
                {
                    if (runtimeEnrichments.TryGetValue(containers[i].FormId, out var rtc))
                    {
                        containers[i] = containers[i] with
                        {
                            Contents = rtc.Contents,
                            Flags = rtc.Flags,
                            ModelPath = containers[i].ModelPath ?? rtc.ModelPath,
                            Script = containers[i].Script ?? rtc.Script
                        };
                    }
                }

                Logger.Instance.Debug(
                    $"  [Semantic] Enriched {runtimeEnrichments.Count} ESM containers with runtime contents");
            }

            // Add runtime-only containers (not in ESM)
            var runtimeCount = 0;
            foreach (var entry in Context.ScanResult.RuntimeEditorIds)
            {
                if (entry.FormType != 0x1B || esmFormIds.Contains(entry.FormId))
                {
                    continue;
                }

                var container = Context.RuntimeReader.ReadRuntimeContainer(entry);
                if (container != null)
                {
                    containers.Add(container);
                    runtimeCount++;
                }
            }

            if (runtimeCount > 0)
            {
                Logger.Instance.Debug(
                    $"  [Semantic] Added {runtimeCount} containers from runtime struct reading " +
                    $"(total: {containers.Count}, ESM: {esmFormIds.Count})");
            }
        }

        return containers;
    }

    private ContainerRecord? ParseContainerFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new ContainerRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        byte[]? textureHashData = null;
        uint? script = null;
        uint? openSound = null;
        uint? openSoundLoop = null;
        uint? closeSound = null;
        byte flags = 0;
        var weight = 0f;
        var contents = new List<InventoryItem>();
        ObjectBounds? bounds = null;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "FULL":
                    fullName = Context.ReadFullName(subData);
                    break;
                case "MODL":
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MODT" when sub.DataLength > 0:
                    textureHashData = subData.ToArray();
                    break;
                case "SCRI" when sub.DataLength == 4:
                    script = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "DATA" when sub.DataLength >= 5:
                    // CONT DATA: byte Flags(0) + float Weight(1, packed/unaligned)
                    flags = subData[0];
                    weight = record.IsBigEndian
                        ? BinaryPrimitives.ReadSingleBigEndian(subData[1..])
                        : BinaryPrimitives.ReadSingleLittleEndian(subData[1..]);
                    break;
                case "SNAM" when sub.DataLength == 4:
                    openSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "QNAM" when sub.DataLength == 4:
                    openSoundLoop = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "RNAM" when sub.DataLength == 4:
                    closeSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "CNTO" when sub.DataLength >= 8:
                {
                    if (SubrecordSchemaView.TryRead("CNTO", null, subData, record.IsBigEndian) is { } v)
                    {
                        var itemFormId = v.UInt32("Item");
                        var count = v.Int32("Count");
                        contents.Add(new InventoryItem(itemFormId, count));
                    }

                    break;
                }
                case "COED" when sub.DataLength >= 12 && contents.Count > 0:
                {
                    // COED applies to the immediately preceding CNTO. Layout: FormID Owner(0) +
                    // uint32 GlobalOrRank(4) + float ItemCondition(8). Replace the last item
                    // with a copy that carries ownership data.
                    var owner = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    var globalOrRank = record.IsBigEndian
                        ? BinaryPrimitives.ReadUInt32BigEndian(subData[4..])
                        : BinaryPrimitives.ReadUInt32LittleEndian(subData[4..]);
                    var condition = record.IsBigEndian
                        ? BinaryPrimitives.ReadSingleBigEndian(subData[8..])
                        : BinaryPrimitives.ReadSingleLittleEndian(subData[8..]);
                    var last = contents[^1];
                    contents[^1] = last with
                    {
                        OwnerFormId = owner != 0 ? owner : null,
                        GlobalOrRank = globalOrRank,
                        ItemCondition = condition
                    };
                    break;
                }
            }
        }

        return new ContainerRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            TextureHashData = textureHashData,
            Script = script,
            OpenSoundFormId = openSound,
            OpenSoundLoopFormId = openSoundLoop,
            CloseSoundFormId = closeSound,
            Flags = flags,
            Weight = weight,
            Contents = contents,
            Bounds = bounds,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }
}
