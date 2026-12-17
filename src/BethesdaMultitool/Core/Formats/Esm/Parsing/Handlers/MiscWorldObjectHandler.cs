using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

internal sealed class MiscWorldObjectHandler(RecordParserContext context) : RecordHandlerBase(context)
{
    #region Activators

    /// <summary>
    ///     Parse all Activator (ACTI) records.
    /// </summary>
    internal List<ActivatorRecord> ParseActivators()
    {
        var activators = ParseRecordList("ACTI", 4096,
            ParseActivatorFromAccessor,
            record => new ActivatorRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeOverlayRecords(
            activators,
            [0x15],
            record => record.FormId,
            static (reader, entry) => reader.ReadRuntimeActivator(entry),
            MergeActivator,
            "activators");

        return activators;
    }

    private ActivatorRecord? ParseActivatorFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new ActivatorRecord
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
        ObjectBounds? bounds = null;
        uint? script = null;
        uint? activationSound = null;
        uint? radioStation = null;
        uint? waterType = null;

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
                case "MODT" when sub.DataLength > 0:
                    textureHashData = subData.ToArray();
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "SCRI" when sub.DataLength == 4:
                    script = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "SNAM" when sub.DataLength == 4:
                    activationSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "RNAM" when sub.DataLength == 4:
                    radioStation = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "WNAM" when sub.DataLength == 4:
                    waterType = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
            }
        }

        return new ActivatorRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            TextureHashData = textureHashData,
            Bounds = bounds,
            Script = script != 0 ? script : null,
            ActivationSoundFormId = activationSound != 0 ? activationSound : null,
            RadioStationFormId = radioStation != 0 ? radioStation : null,
            WaterTypeFormId = waterType != 0 ? waterType : null,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    #endregion

    #region Lights

    /// <summary>
    ///     Parse all Light (LIGH) records.
    /// </summary>
    internal List<LightRecord> ParseLights()
    {
        var lights = ParseRecordList("LIGH", 2048,
            ParseLightFromAccessor,
            record => new LightRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeOverlayRecords(
            lights,
            [0x1E],
            record => record.FormId,
            static (reader, entry) => reader.ReadRuntimeLight(entry),
            MergeLight,
            "lights");

        return lights;
    }

    private LightRecord? ParseLightFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new LightRecord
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
        byte[]? textureHashData = null;
        ObjectBounds? bounds = null;
        var light = default(LightData);
        float? fade = null;
        uint? soundFormId = null;
        uint? script = null;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        Context.FormIdToEditorId[record.FormId] = editorId;
                    }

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
                case "ICON":
                    iconPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "FNAM" when sub.DataLength == 4:
                    fade = record.IsBigEndian
                        ? BinaryPrimitives.ReadSingleBigEndian(subData)
                        : BinaryPrimitives.ReadSingleLittleEndian(subData);
                    break;
                case "SNAM" when sub.DataLength == 4:
                    soundFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "SCRI" when sub.DataLength == 4:
                    script = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "DATA" when sub.DataLength >= LightData.SmallestLength:
                    light = LightData.Read(subData, record.IsBigEndian, Context.Game);
                    break;
            }
        }

        return new LightRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            TextureHashData = textureHashData,
            IconPath = iconPath,
            Fade = fade,
            SoundFormId = soundFormId,
            Script = script,
            Bounds = bounds,
            Duration = light.Duration,
            Radius = light.Radius,
            Color = light.Color,
            Flags = light.Flags,
            FalloffExponent = light.FalloffExponent,
            Fov = light.Fov,
            NearDistance = light.NearDistance,
            FlickerSpeed = light.FlickerSpeed,
            FlickerAmount = light.FlickerAmount,
            FlickerMovement = light.FlickerMovement,
            Value = light.Value,
            Weight = light.Weight,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    #endregion

    #region Doors

    /// <summary>
    ///     Parse all Door (DOOR) records.
    /// </summary>
    internal List<DoorRecord> ParseDoors()
    {
        var doors = ParseRecordList("DOOR", 2048,
            ParseDoorFromAccessor,
            record => new DoorRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                FullName = Context.FindFullNameNear(record.Offset),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeOverlayRecords(
            doors,
            [0x1C],
            record => record.FormId,
            static (reader, entry) => reader.ReadRuntimeDoor(entry),
            MergeDoor,
            "doors");

        return doors;
    }

    private DoorRecord? ParseDoorFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new DoorRecord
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
        ObjectBounds? bounds = null;
        uint? script = null;
        uint? openSound = null;
        uint? closeSound = null;
        uint? loopSound = null;
        byte flags = 0;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        Context.FormIdToEditorId[record.FormId] = editorId;
                    }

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
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
                case "SCRI" when sub.DataLength == 4:
                    script = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "SNAM" when sub.DataLength == 4:
                    openSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "ANAM" when sub.DataLength == 4:
                    closeSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "BNAM" when sub.DataLength == 4:
                    loopSound = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
                case "FNAM" when sub.DataLength == 1:
                    flags = subData[0];
                    break;
            }
        }

        return new DoorRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            TextureHashData = textureHashData,
            Bounds = bounds,
            Script = script != 0 ? script : null,
            OpenSoundFormId = openSound != 0 ? openSound : null,
            CloseSoundFormId = closeSound != 0 ? closeSound : null,
            LoopSoundFormId = loopSound != 0 ? loopSound : null,
            Flags = flags,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    private static ActivatorRecord MergeActivator(ActivatorRecord esm, ActivatorRecord runtime)
    {
        return esm with
        {
            EditorId = esm.EditorId ?? runtime.EditorId,
            FullName = esm.FullName ?? runtime.FullName,
            ModelPath = esm.ModelPath ?? runtime.ModelPath,
            Bounds = esm.Bounds ?? runtime.Bounds,
            Script = esm.Script ?? runtime.Script,
            ActivationSoundFormId = esm.ActivationSoundFormId ?? runtime.ActivationSoundFormId,
            RadioStationFormId = esm.RadioStationFormId ?? runtime.RadioStationFormId,
            WaterTypeFormId = esm.WaterTypeFormId ?? runtime.WaterTypeFormId,
            Offset = esm.Offset != 0 ? esm.Offset : runtime.Offset,
            IsBigEndian = esm.IsBigEndian || runtime.IsBigEndian
        };
    }

    private static LightRecord MergeLight(LightRecord esm, LightRecord runtime)
    {
        return esm with
        {
            EditorId = esm.EditorId ?? runtime.EditorId,
            FullName = esm.FullName ?? runtime.FullName,
            ModelPath = esm.ModelPath ?? runtime.ModelPath,
            Bounds = esm.Bounds ?? runtime.Bounds,
            Duration = esm.Duration != 0 ? esm.Duration : runtime.Duration,
            Radius = esm.Radius != 0 ? esm.Radius : runtime.Radius,
            Color = esm.Color != 0 ? esm.Color : runtime.Color,
            Flags = esm.Flags != 0 ? esm.Flags : runtime.Flags,
            FalloffExponent = esm.FalloffExponent is not 0f ? esm.FalloffExponent : runtime.FalloffExponent,
            Fov = esm.Fov is not 0f ? esm.Fov : runtime.Fov,
            Value = esm.Value != 0 ? esm.Value : runtime.Value,
            Weight = esm.Weight is not 0f ? esm.Weight : runtime.Weight,
            Offset = esm.Offset != 0 ? esm.Offset : runtime.Offset,
            IsBigEndian = esm.IsBigEndian || runtime.IsBigEndian
        };
    }

    private static DoorRecord MergeDoor(DoorRecord esm, DoorRecord runtime)
    {
        return esm with
        {
            EditorId = esm.EditorId ?? runtime.EditorId,
            FullName = esm.FullName ?? runtime.FullName,
            ModelPath = esm.ModelPath ?? runtime.ModelPath,
            Bounds = esm.Bounds ?? runtime.Bounds,
            Script = esm.Script ?? runtime.Script,
            OpenSoundFormId = esm.OpenSoundFormId ?? runtime.OpenSoundFormId,
            CloseSoundFormId = esm.CloseSoundFormId ?? runtime.CloseSoundFormId,
            LoopSoundFormId = esm.LoopSoundFormId ?? runtime.LoopSoundFormId,
            Flags = esm.Flags != 0 ? esm.Flags : runtime.Flags,
            Offset = esm.Offset != 0 ? esm.Offset : runtime.Offset,
            IsBigEndian = esm.IsBigEndian || runtime.IsBigEndian
        };
    }

    #endregion

    #region Debris

    /// <summary>
    ///     Parse all Debris (DEBR) records.
    /// </summary>
    internal List<DebrisRecord> ParseDebris()
    {
        var debris = ParseAccessorOnly("DEBR", 1024, ParseDebrisFromAccessor);

        Context.MergeRuntimeRecords(debris, 0x52, d => d.FormId,
            (reader, entry) => reader.ReadRuntimeDebris(entry), "debris");

        return debris;
    }

    private DebrisRecord? ParseDebrisFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return null;
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        var variantCount = 0;
        var variants = new List<DebrisVariantData>();
        var modelPaths = new List<string>();

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            switch (sub.Signature)
            {
                case "EDID":
                    editorId =
                        EsmStringUtils.ReadNullTermString(data.AsSpan(sub.DataOffset, sub.DataLength));
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        Context.FormIdToEditorId[record.FormId] = editorId;
                    }

                    break;
                case "DATA":
                    variantCount++;
                    if (TryParseDebrisVariantData(data.AsSpan(sub.DataOffset, sub.DataLength)) is { } variant)
                    {
                        variants.Add(variant);
                        if (!string.IsNullOrEmpty(variant.ModelPath))
                        {
                            modelPaths.Add(variant.ModelPath);
                        }
                    }

                    break;
                case "MODL":
                {
                    var path =
                        EsmStringUtils.ReadNullTermString(data.AsSpan(sub.DataOffset, sub.DataLength));
                    if (!string.IsNullOrEmpty(path))
                    {
                        modelPaths.Add(path);
                    }

                    break;
                }
            }
        }

        return new DebrisRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            VariantCount = variantCount,
            Variants = variants,
            ModelPaths = modelPaths,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    private static DebrisVariantData? TryParseDebrisVariantData(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
        {
            return null;
        }

        var terminatorOffset = data[1..].IndexOf((byte)0);
        if (terminatorOffset < 0)
        {
            return null;
        }

        var pathLength = terminatorOffset;
        var flagOffset = 1 + pathLength + 1;
        if (flagOffset >= data.Length)
        {
            return null;
        }

        var modelPath = Encoding.Latin1.GetString(data.Slice(1, pathLength));
        return new DebrisVariantData(data[0], modelPath, data[flagOffset]);
    }

    #endregion
}
