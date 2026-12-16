using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes AI process state (BaseProcess through HighProcess inheritance chain).
/// </summary>
internal static class ProcessDecoder
{
    /// <summary>
    ///     Dispatches process state decoding by process level.
    ///     Returns true if fully parsed, false if aborted (remaining bytes consumed as blob).
    ///     Process levels: 0=High, 1=MiddleHigh, 2=MiddleLow, 3=Low, 4=Base (maybe).
    /// </summary>
    internal static bool DecodeProcessState(ref FormDataReader r, DecodedFormData result, byte processLevel, uint flags)
    {
        if (!r.HasData(4)) return true; // nothing to parse

        // Each level calls its parent first, then writes its own fields.
        // We decode in inheritance order: Base → Low → MiddleLow → MiddleHigh → High
        var ok = processLevel switch
        {
            0x00 => HighProcessDecoder.DecodeHighProcess(ref r, result, flags),
            0x01 => HighProcessDecoder.DecodeMiddleHighProcess(ref r, result, flags),
            0x02 => DecodeMiddleLowProcess(ref r, result, flags),
            0x03 => DecodeLowProcess(ref r, result, flags),
            _ => false // unknown process level
        };

        if (!ok && r.Remaining > 0)
        {
            // Couldn't fully parse — consume remaining as blob
            FormFieldWriter.AddRawBlobField(ref r, result, "PROCESS_STATE_TAIL",
                $"Remaining process state (undecoded, level {processLevel})");
        }

        return ok;
    }

    /// <summary>
    ///     Decodes BaseProcess::SaveGame_v2 fields.
    ///     Decompilation: 3 × uint32 + ActorPackage::SaveGame.
    /// </summary>
#pragma warning disable S1172 // flags reserved for future conditional decoding
    internal static bool DecodeBaseProcess(ref FormDataReader r, DecodedFormData result, uint _flags)
#pragma warning restore S1172
    {
        // 3 × uint32 (at struct offsets +0x1C, +0x20, +0x24)
        FormFieldWriter.AddUInt32Field(ref r, result, "BASE_PROC_1C");
        FormFieldWriter.AddUInt32Field(ref r, result, "BASE_PROC_20");
        FormFieldWriter.AddUInt32Field(ref r, result, "BASE_PROC_24");

        return ActorPackageDecoder.Read(ref r, result, "BASE_PROC_PACKAGE");
    }

    /// <summary>
    ///     Decodes LowProcess::SaveGame_v2 fields.
    ///     Inherits BaseProcess, then adds: 1B + uint32 + RefID + 3×uint32 + 1B + uint16 +
    ///     CombatTimer(2 floats) + conditional RefID + 4 RefIDs + vsval RefID list +
    ///     conditional modifier list (bit 21).
    /// </summary>
    internal static bool DecodeLowProcess(ref FormDataReader r, DecodedFormData result, uint flags)
    {
        if (!DecodeBaseProcess(ref r, result, flags)) return false;

        // Own fields
        FormFieldWriter.AddByteField(ref r, result, "LOW_PROC_30"); // +0x30
        FormFieldWriter.AddUInt32Field(ref r, result, "LOW_PROC_A4"); // +0xA4
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_34"); // +0x34
        FormFieldWriter.AddUInt32Field(ref r, result, "LOW_PROC_58"); // +0x58
        FormFieldWriter.AddUInt32Field(ref r, result, "LOW_PROC_A8"); // +0xA8
        FormFieldWriter.AddUInt32Field(ref r, result, "LOW_PROC_AC"); // +0xAC
        FormFieldWriter.AddByteField(ref r, result, "LOW_PROC_B0"); // +0xB0
        FormFieldWriter.AddUInt16Field(ref r, result, "LOW_PROC_50"); // +0x50

        // CombatTimer::SaveGame — 2 floats (timer value adjusted by global game time, + duration)
        FormFieldWriter.AddFloatField(ref r, result, "LOW_PROC_COMBAT_TIMER");
        FormFieldWriter.AddFloatField(ref r, result, "LOW_PROC_COMBAT_DURATION");

        // 5 RefIDs (+0x40 conditional, +0x44, +0x48, +0x4C, +0x54)
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_40");
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_44");
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_48");
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_4C");
        FormFieldWriter.AddRefIdField(ref r, result, "LOW_PROC_REF_54");

        // vsval-counted list of RefIDs (linked list at +0x6C)
        SharedFieldDecoder.DecodeVsvalRefIdList(ref r, result, "LOW_PROC_REFID_LIST");

        // Conditional modifier list: bit 21 (0x00200000) of changeFlags
        if (FormFieldWriter.HasFlag(flags, 0x00200000))
        {
            ActorDecoder.DecodeActorValueModifierList(ref r, result, "ACTOR_DAMAGE_MODIFIERS");
        }

        return true;
    }

    /// <summary>
    ///     Decodes MiddleLowProcess::SaveGame_v2 fields.
    ///     Inherits LowProcess, then adds: uint32 + conditional modifier list (bit 20).
    /// </summary>
    internal static bool DecodeMiddleLowProcess(ref FormDataReader r, DecodedFormData result, uint flags)
    {
        if (!DecodeLowProcess(ref r, result, flags)) return false;

        // Own fields
        FormFieldWriter.AddUInt32Field(ref r, result, "MIDLOW_PROC_B4"); // +0xB4

        // Conditional modifier list: bit 20 (0x00100000) of changeFlags
        if (FormFieldWriter.HasFlag(flags, 0x00100000))
        {
            ActorDecoder.DecodeActorValueModifierList(ref r, result, "ACTOR_TEMP_MODIFIERS");
        }

        return true;
    }
}
