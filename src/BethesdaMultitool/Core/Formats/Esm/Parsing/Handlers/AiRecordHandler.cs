using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

internal sealed class AiRecordHandler(RecordParserContext context) : RecordHandlerBase(context)
{
    /// <summary>
    ///     Parse all AI Package (PACK) records from the scan result.
    ///     Only extracts location data (PLDT) needed for NPC spawn resolution.
    /// </summary>
    internal List<PackageRecord> ParsePackages()
    {
        var packages = ParseRecordList("PACK", 16384,
            (record, buffer) => ParsePackageFromAccessor(record, buffer),
            record => new PackageRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });

        Context.MergeRuntimeRecords(packages, 0x49, p => p.FormId,
            (reader, entry) => reader.ReadRuntimePackage(entry), "packages");

        return packages;
    }

    private PackageRecord ParsePackageFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new PackageRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        PackageData? packageData = null;
        PackageSchedule? schedule = null;
        PackageUseWeaponData? useWeaponData = null;
        PackageDialogueData? dialogueData = null;
        PackageIdleCollection? idleCollection = null;
        PackageLocation? location = null;
        PackageLocation? location2 = null;
        PackageTarget? target = null;
        PackageTarget? target2 = null;
        var conditions = new List<DialogueCondition>();
        var conditionStrings = new ConditionStringSiblingBinder();
        var isRepeatable = false;
        var isStartingLocationLinkedRef = false;
        var hasEatMarker = false;
        var hasUseItemMarker = false;
        var hasAmbushMarker = false;
        uint? combatStyleFormId = null;
        PackageEventActionBuilder? currentEventAction = null;
        PackageEventActionBuilder? onBeginBuilder = null;
        PackageEventActionBuilder? onEndBuilder = null;
        PackageEventActionBuilder? onChangeBuilder = null;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);
            if (conditionStrings.TryConsume(sub.Signature, subData))
            {
                continue;
            }

            if (TryStartEventAction(sub.Signature, out var eventKind))
            {
                currentEventAction = new PackageEventActionBuilder(eventKind);
                switch (eventKind)
                {
                    case PackageEventActionKind.OnBegin:
                        onBeginBuilder = currentEventAction;
                        break;
                    case PackageEventActionKind.OnEnd:
                        onEndBuilder = currentEventAction;
                        break;
                    case PackageEventActionKind.OnChange:
                        onChangeBuilder = currentEventAction;
                        break;
                }

                continue;
            }

            if (currentEventAction is not null
                && PackageEventActionBuilder.IsEventPayloadSubrecord(sub.Signature))
            {
                currentEventAction.ApplySubrecord(sub.Signature, subData, record.IsBigEndian);
                continue;
            }

            currentEventAction = null;

            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    break;
                // >= 5, not >= 10: General Flags (4) + Type (1) are the only required members —
                // see ParsePackageData. Retail ships 8-byte PKDTs.
                case "PKDT" when sub.DataLength >= 5:
                    packageData = ParsePackageData(subData, record.IsBigEndian);
                    break;
                case "PSDT" when sub.DataLength >= 8:
                    schedule = ParsePackageSchedule(subData, record.IsBigEndian);
                    break;
                case "PKW3" when sub.DataLength >= 24:
                    useWeaponData = ParsePackageUseWeaponData(subData, record.IsBigEndian);
                    break;
                case "PKDD" when sub.DataLength >= 24:
                    dialogueData = ParsePackageDialogueData(subData, record.IsBigEndian);
                    break;
                case "PLDT" when sub.DataLength >= 12:
                    location ??= ParsePackageLocation(subData, record.IsBigEndian);
                    break;
                case "PLD2" when sub.DataLength >= 12:
                    location2 ??= ParsePackageLocation(subData, record.IsBigEndian);
                    break;
                case "PTDT" when sub.DataLength >= 16:
                    target ??= ParsePackageTarget(subData, record.IsBigEndian);
                    break;
                case "PTD2" when sub.DataLength >= 16:
                    target2 ??= ParsePackageTarget(subData, record.IsBigEndian);
                    break;
                case "CTDA":
                    if (CtdaParser.TryDecode(subData, record.IsBigEndian, out var packageCondition, out _))
                    {
                        conditions.Add(packageCondition);
                        conditionStrings.Begin(conditions);
                    }

                    break;
                // >= 1: the one-byte form (Repeatable only) is legal and retail ships it — the
                // BE->LE registry already carries a PKPT/PACK schema at length 1 for exactly that
                // reason. Requiring 2 dropped the subrecord and reported those packages as
                // non-repeating.
                case "PKPT" when sub.DataLength >= 1:
                    (isRepeatable, isStartingLocationLinkedRef) = ParsePatrolData(subData);
                    break;
                case "PKED":
                    hasEatMarker = true;
                    break;
                case "PUID":
                    hasUseItemMarker = true;
                    break;
                case "PKAM":
                    hasAmbushMarker = true;
                    break;
                case "IDLF" when sub.DataLength >= 1:
                    idleCollection = (idleCollection ?? new PackageIdleCollection()) with { Flags = subData[0] };
                    break;
                case "IDLC" when sub.DataLength >= 1:
                    idleCollection = (idleCollection ?? new PackageIdleCollection()) with { Count = subData[0] };
                    break;
                case "IDLT" when sub.DataLength >= 4:
                    idleCollection = (idleCollection ?? new PackageIdleCollection()) with
                    {
                        TimerCheckForIdle = ReadSingle(subData, record.IsBigEndian)
                    };
                    break;
                case "IDLA" when sub.DataLength >= 4:
                    idleCollection = (idleCollection ?? new PackageIdleCollection()) with
                    {
                        IdleAnimationFormIds = ParseFormIdArray(subData, record.IsBigEndian)
                    };
                    break;
                case "CNAM" when sub.DataLength == 4:
                    combatStyleFormId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                    break;
            }
        }

        return new PackageRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            Data = packageData,
            Schedule = schedule,
            UseWeaponData = useWeaponData,
            DialogueData = dialogueData,
            IdleCollection = idleCollection,
            Location = location,
            Location2 = location2,
            Target = target,
            Target2 = target2,
            Conditions = conditions,
            IsRepeatable = isRepeatable,
            IsStartingLocationLinkedRef = isStartingLocationLinkedRef,
            HasEatMarker = hasEatMarker,
            HasUseItemMarker = hasUseItemMarker,
            HasAmbushMarker = hasAmbushMarker,
            OnBegin = onBeginBuilder?.Build(
                editorId, record.FormId, Context.GetEditorId, Context.MinidumpInfo is not null, Context.Game),
            OnEnd = onEndBuilder?.Build(
                editorId, record.FormId, Context.GetEditorId, Context.MinidumpInfo is not null, Context.Game),
            OnChange = onChangeBuilder?.Build(
                editorId, record.FormId, Context.GetEditorId, Context.MinidumpInfo is not null, Context.Game),
            CombatStyleFormId = combatStyleFormId,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse PKDT subrecord. Layout from PDB PACKAGE_DATA:
    ///     [0-3] iPackFlags (uint32) — endian-dependent
    ///     [4]   cPackType (byte) — no endian swap
    ///     [5]   unused
    ///     [6-7] iFOBehaviorFlags (uint16) — endian-dependent
    ///     [8-9] iPackageSpecificFlags (uint16) — endian-dependent
    ///     [10-11] unknown
    ///     <para>
    ///         <b>Only the first five bytes are required.</b> xEdit declares this as
    ///         <c>wbStruct(PKDT, 'General', […], cpNormal, True, nil, 2)</c> — the trailing 2 is the
    ///         required-element count, so a record may stop after General Flags and Type. Retail
    ///         FalloutNV.esm ships 8-byte PKDTs (no type-specific flags, no trailing unused), and
    ///         demanding 12 — or even 10 — dropped the subrecord whole, leaving those packages typed
    ///         as the "AI Package" fallback instead of Find/Travel/…
    ///     </para>
    /// </summary>
    internal static PackageData ParsePackageData(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        var generalFlags = isBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data)
            : BinaryPrimitives.ReadUInt32LittleEndian(data);

        var type = data[4];

        return new PackageData
        {
            Type = type,
            GeneralFlags = generalFlags,
            FalloutBehaviorFlags = ReadOptionalUInt16(data, 6, isBigEndian),
            TypeSpecificFlags = ReadOptionalUInt16(data, 8, isBigEndian),
            HasFullFlagLayout = data.Length == 12
        };
    }

    /// <summary>
    ///     Read a little/big-endian ushort at <paramref name="offset" />, or 0 when the subrecord
    ///     stopped before it — which is legal for every PKDT member past Type.
    /// </summary>
    private static ushort ReadOptionalUInt16(ReadOnlySpan<byte> data, int offset, bool isBigEndian)
    {
        if (offset + 2 > data.Length)
        {
            return 0;
        }

        return isBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data[offset..])
            : BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
    }

    /// <summary>Detect and zero out uninitialized memory patterns in 32-bit flags.</summary>
    internal static uint SanitizeFlags32(uint value)
    {
        // 0xCDCDCDCD = MS CRT debug heap uninitialized fill
        if (value == 0xCDCDCDCD)
        {
            return 0;
        }

        return value;
    }

    /// <summary>Detect and zero out uninitialized memory patterns in 16-bit flags.</summary>
    internal static ushort SanitizeFlags16(ushort value)
    {
        // High byte 0xCD or 0xCC indicates uninitialized/partially-overwritten heap memory.
        // Patterns seen: 0xCDCD, 0xCDC5, 0xCDD1, 0xCDF5, 0xCC21, 0xCC31
        var highByte = value >> 8;
        if (highByte is 0xCD or 0xCC)
        {
            return 0;
        }

        return value;
    }

    /// <summary>
    ///     Parse PKPT subrecord (2 bytes). Layout from PDB PACK_PATROL_DATA:
    ///     [0] bRepeatable (bool byte)
    ///     [1] bStartingLocationAtLinkedRef (bool byte)
    /// </summary>
    internal static (bool IsRepeatable, bool IsStartingLocationLinkedRef) ParsePatrolData(
        ReadOnlySpan<byte> data)
    {
        // The second byte is optional — xEdit's full form pads it as Unused(1) and retail records
        // routinely stop after Repeatable.
        return (data[0] != 0, data.Length >= 2 && data[1] != 0);
    }

    /// <summary>
    ///     Parse PKDD subrecord (24 bytes). Layout from PDB PACK_DIALOGUE_DATA:
    ///     float fFov, FormID iTopicID, three bool bytes, float distance,
    ///     bool bSayTo, uint trigger type.
    /// </summary>
    internal static PackageDialogueData ParsePackageDialogueData(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        return new PackageDialogueData
        {
            Fov = ReadSingle(data, isBigEndian),
            TopicFormId = RecordParserContext.ReadFormId(data[4..], isBigEndian),
            NoHeadtracking = data[8] != 0,
            DoNotControlTarget = data[9] != 0,
            SpeakerMoveTalk = data[10] != 0,
            DistanceStartTalking = ReadSingle(data[12..], isBigEndian),
            SayTo = data[16] != 0,
            TriggerType = isBigEndian
                ? BinaryPrimitives.ReadUInt32BigEndian(data[20..])
                : BinaryPrimitives.ReadUInt32LittleEndian(data[20..])
        };
    }

    /// <summary>
    ///     Parse PSDT subrecord (8 bytes). Bytes 0-3 are single bytes (no endian swap).
    ///     Duration at [4..8] is int32 (endian-dependent, in hours).
    /// </summary>
    internal static PackageSchedule ParsePackageSchedule(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        var duration = isBigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data[4..])
            : BinaryPrimitives.ReadInt32LittleEndian(data[4..]);

        return new PackageSchedule
        {
            Month = (sbyte)data[0],
            DayOfWeek = (sbyte)data[1],
            Date = (sbyte)data[2],
            Time = (sbyte)data[3],
            Duration = duration
        };
    }

    internal static PackageUseWeaponData ParsePackageUseWeaponData(
        ReadOnlySpan<byte> data,
        bool isBigEndian)
    {
        var burstCount = isBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data[6..])
            : BinaryPrimitives.ReadUInt16LittleEndian(data[6..]);
        var volleyShotsMin = isBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data[8..])
            : BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        var volleyShotsMax = isBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data[10..])
            : BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
        var volleyWaitMin = isBigEndian
            ? BinaryPrimitives.ReadSingleBigEndian(data[12..])
            : BinaryPrimitives.ReadSingleLittleEndian(data[12..]);
        var volleyWaitMax = isBigEndian
            ? BinaryPrimitives.ReadSingleBigEndian(data[16..])
            : BinaryPrimitives.ReadSingleLittleEndian(data[16..]);
        var weaponFormId = isBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data[20..])
            : BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);

        return new PackageUseWeaponData
        {
            AlwaysHit = data[0] != 0,
            DoNoDamage = data[1] != 0,
            Crouch = data[2] != 0,
            HoldFire = data[3] != 0,
            VolleyFire = data[4] != 0,
            RepeatFire = data[5] != 0,
            BurstCount = burstCount,
            VolleyShotsMin = volleyShotsMin,
            VolleyShotsMax = volleyShotsMax,
            VolleyWaitMin = volleyWaitMin,
            VolleyWaitMax = volleyWaitMax,
            WeaponFormId = weaponFormId != 0 ? weaponFormId : null
        };
    }

    /// <summary>
    ///     Parse PTDT/PTD2 subrecord (12 or 16 bytes).
    ///     [0]=Type, [1-3]=pad, [4-7]=FormID/Union, [8-11]=CountDistance, [12-15]=AcquireRadius.
    ///     <para>
    ///         Only the first twelve bytes are required: xEdit declares the struct with a required-element
    ///         count of 3 (Type, Target, Count / Distance), so the trailing float is optional and reads as 0
    ///         when the subrecord stops before it. The type is one byte plus three pad bytes that Xbox 360
    ///         stores unswapped, so it is <c>data[0]</c> in both byte orders; the union and the numbers follow
    ///         the subrecord's byte order. Whether the union is a FormID depends on the type — see
    ///         <c>PackageReferenceIntegrity.TargetTypeIsFormId</c>.
    ///     </para>
    /// </summary>
    internal static PackageTarget ParsePackageTarget(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        var type = data[0];

        var formIdOrType = isBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data[4..])
            : BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);

        var countDistance = isBigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data[8..])
            : BinaryPrimitives.ReadInt32LittleEndian(data[8..]);

        var acquireRadius = data.Length >= 16
            ? ReadSingle(data[12..], isBigEndian)
            : 0f;

        return new PackageTarget
        {
            Type = type,
            FormIdOrType = formIdOrType,
            CountDistance = countDistance,
            AcquireRadius = acquireRadius
        };
    }

    /// <summary>
    ///     Parse all Idle Animation (IDLE) records.
    /// </summary>
    internal List<IdleAnimationRecord> ParseIdleAnimations()
    {
        var idles = ParseAccessorOnly("IDLE", 1024, ParseIdleAnimationFromAccessor);

        Context.MergeRuntimeRecords(idles, 0x48, i => i.FormId,
            (reader, entry) => reader.ReadRuntimeIdleAnimation(entry), "idle animations");

        return idles;
    }

    private IdleAnimationRecord? ParseIdleAnimationFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return null;
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null, modelPath = null;
        uint parentIdle = 0, previousIdle = 0;
        byte animData = 0, loopMin = 0, loopMax = 0, flagsEx = 0;
        ushort replayDelay = 0;
        var conditionCount = 0;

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
                case "MODL":
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "ANAM" when sub.DataLength >= 8:
                {
                    if (SubrecordSchemaView.TryRead("ANAM", "IDLE", subData, record.IsBigEndian) is { } v)
                    {
                        parentIdle = v.UInt32("Parent");
                        previousIdle = v.UInt32("Previous");
                    }

                    break;
                }
                case "DATA" when sub.DataLength is 8 or 6:
                {
                    if (SubrecordSchemaView.TryRead("DATA", "IDLE", subData, record.IsBigEndian) is { } v)
                    {
                        animData = v.Byte("AnimData");
                        loopMin = v.Byte("LoopMin");
                        loopMax = v.Byte("LoopMax");
                        replayDelay = v.UInt16("ReplayDelay");
                        flagsEx = v.Byte("FlagsEx");
                    }

                    break;
                }
                case "CTDA":
                    conditionCount++;
                    break;
            }
        }

        return new IdleAnimationRecord
        {
            FormId = record.FormId,
            EditorId = editorId ?? Context.GetEditorId(record.FormId),
            ModelPath = modelPath,
            ParentIdleFormId = parentIdle,
            PreviousIdleFormId = previousIdle,
            AnimData = animData,
            LoopMin = loopMin,
            LoopMax = loopMax,
            ReplayDelay = replayDelay,
            FlagsEx = flagsEx,
            ConditionCount = conditionCount,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Parse PLDT/PLD2 subrecord (12 bytes). [0]=Type, [1-3]=pad, [4-7]=Union, [8-11]=Radius.
    ///     <para>
    ///         The type is one byte plus three pad bytes that Xbox 360 stores unswapped, so it is
    ///         <c>data[0]</c> in both byte orders; the union and the radius follow the subrecord's byte order.
    ///         Whether the union is a FormID depends on the type — see
    ///         <c>PackageReferenceIntegrity.LocationTypeIsFormId</c>. Requires at least 12 bytes; callers
    ///         gate on the length.
    ///     </para>
    /// </summary>
    internal static PackageLocation ParsePackageLocation(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        var type = data[0];
        var union = isBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data[4..])
            : BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var radius = isBigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data[8..])
            : BinaryPrimitives.ReadInt32LittleEndian(data[8..]);

        return new PackageLocation
        {
            Type = type,
            Union = union,
            Radius = radius
        };
    }

    private static bool TryStartEventAction(string signature, out PackageEventActionKind kind)
    {
        switch (signature)
        {
            case "POBA":
                kind = PackageEventActionKind.OnBegin;
                return true;
            case "POEA":
                kind = PackageEventActionKind.OnEnd;
                return true;
            case "POCA":
                kind = PackageEventActionKind.OnChange;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    private static List<uint> ParseFormIdArray(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        var ids = new List<uint>(data.Length / 4);
        for (var offset = 0; offset + 4 <= data.Length; offset += 4)
        {
            ids.Add(RecordParserContext.ReadFormId(data[offset..], isBigEndian));
        }

        return ids;
    }

    private static float ReadSingle(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        return isBigEndian
            ? BinaryPrimitives.ReadSingleBigEndian(data)
            : BinaryPrimitives.ReadSingleLittleEndian(data);
    }

    private sealed class PackageEventActionBuilder(PackageEventActionKind kind)
    {
        private readonly List<DialogueResultScriptParser.DialogueResultScriptBuilder> _blocks = [];
        private DialogueResultScriptParser.DialogueResultScriptBuilder? _currentBlock;

        private uint _idleFormId;
        private uint _topicFormId;

        internal static bool IsEventPayloadSubrecord(string signature)
        {
            return signature is "INAM" or "TNAM" or "SCHR" or "SCDA" or "SCTX" or "SCRO"
                or "SLSD" or "SCVR" or "SCRV" or "NEXT";
        }

        internal void ApplySubrecord(string signature, ReadOnlySpan<byte> data, bool isBigEndian)
        {
            if (_currentBlock is not null)
            {
                _currentBlock.SerializedLocals.ObserveSubrecord(signature, data, isBigEndian);
            }
            else if (signature is "SLSD" or "SCVR")
            {
                _currentBlock = DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                _currentBlock.SerializedLocals.ObserveSubrecord(signature, data, isBigEndian);
            }

            switch (signature)
            {
                case "INAM" when data.Length >= 4:
                    _idleFormId = RecordParserContext.ReadFormId(data, isBigEndian);
                    break;
                case "TNAM" when data.Length >= 4:
                    _topicFormId = RecordParserContext.ReadFormId(data, isBigEndian);
                    break;
                case "SCHR":
                    _currentBlock = DialogueResultScriptParser.StartSerializedResultScript(
                        _blocks, _currentBlock, data, isBigEndian);
                    break;
                case "SCTX":
                {
                    var sourceText = EsmStringUtils.ReadNullTermString(data);
                    _currentBlock ??= DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                    DialogueResultScriptParser.AttachSourceText(_currentBlock, sourceText);

                    break;
                }
                case "SCDA":
                    _currentBlock ??= DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                    DialogueResultScriptParser.AttachCompiledData(_currentBlock, data);
                    _currentBlock.IsBigEndianBytecode = isBigEndian;
                    break;
                case "SCRO":
                    _currentBlock ??= DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                    if (data.Length < 4)
                    {
                        _currentBlock.IsAmbiguous = true;
                    }
                    else
                    {
                        _currentBlock.ReferencedObjects.Add(
                            RecordParserContext.ReadFormId(data, isBigEndian));
                    }

                    break;
                case "SLSD":
                    break;
                case "SCVR":
                    break;
                case "SCRV":
                    _currentBlock ??= DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                    if (data.Length < 4)
                    {
                        _currentBlock.IsAmbiguous = true;
                    }
                    else
                    {
                        var variableIndex = RecordParserContext.ReadFormId(data, isBigEndian);
                        _currentBlock.ReferencedObjects.Add(0x80000000 | variableIndex);
                    }

                    break;
                case "NEXT":
                    _currentBlock ??= DialogueResultScriptParser.StartImplicitResultScript(_blocks);
                    _currentBlock.SerializedLocals.Complete();
                    _currentBlock.HasNextSeparator = true;
                    _currentBlock = null;
                    break;
            }
        }

        internal PackageEventAction Build(
            string? editorId,
            uint packageFormId,
            Func<uint, string?> resolveFormName,
            bool isDmpDerived,
            BethesdaGame game)
        {
            _currentBlock?.SerializedLocals.Complete();

            return new PackageEventAction
            {
                Kind = kind,
                IdleFormId = _idleFormId,
                TopicFormId = _topicFormId,
                Scripts = DialogueResultScriptParser.BuildResultScripts(
                    _blocks, editorId, packageFormId, resolveFormName, isDmpDerived, game: game)
            };
        }
    }
}
