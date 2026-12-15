using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Handlers for complex ExtraDataList type codes. Each method returns a display
///     string on success, or null to signal abort (insufficient data).
///     Methods ending in "Partial" always signal abort after reading a known prefix.
/// </summary>
internal static class ExtraDataTypeHandlers
{
    // ── Multi-field structured types ──────────────────────────────────

    internal static string? DecodeInfoGeneralTopic(ref FormDataReader r)
    {
        // Written by the topic itself (0x82667250): its text, five bytes and four records.
        if (!r.HasData(2)) return null;
        var length = r.ReadUInt16();
        r.TrySkipPipe();
        if (!r.HasData(length)) return null;
        var text = length > 0 ? r.ReadString(length) : "";
        if (length > 0) r.TrySkipPipe();
        for (var index = 0; index < 5; index++)
        {
            if (!r.HasData(1)) return null;
            r.ReadByte();
            r.TrySkipPipe();
        }

        var records = new SaveRefId[4];
        for (var index = 0; index < records.Length; index++)
        {
            if (!r.HasData(3)) return null;
            records[index] = r.ReadRefId();
            r.TrySkipPipe();
        }

        return $"InfoGeneralTopic: \"{text}\", {string.Join(", ", records)}";
    }

    internal static string? DecodePackageStartLocation(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var ownerRef = r.ReadRefId();
        r.TrySkipPipe();
        float x = 0, y = 0, z = 0;
        if (r.HasData(12))
        {
            x = r.ReadFloat();
            y = r.ReadFloat();
            z = r.ReadFloat();
            r.TrySkipPipe();
        }

        var extra = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        return $"PackageStartLocation: {ownerRef}, ({x:F1},{y:F1},{z:F1}), 0x{extra:X8}";
    }

    internal static string? DecodePackage(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var ownerRef = r.ReadRefId();
        r.TrySkipPipe();
        var rankRef = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        var data = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        var b1 = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        var b2 = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        var b3 = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        return $"Package: {ownerRef}, {rankRef}, Data=0x{data:X8}, {b1}/{b2}/{b3}";
    }

    internal static string? DecodeLock(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var b1 = r.ReadByte();
        r.TrySkipPipe();
        var b2 = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        var refId = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        var v1 = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        var v2 = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        return $"Lock: Level={b1}, Flags=0x{b2:X2}, Key={refId}, 0x{v1:X8}, 0x{v2:X8}";
    }

    internal static string? DecodeSecuritronFace(ref FormDataReader r)
    {
        if (!r.HasData(2)) return null;
        var len1 = r.ReadUInt16();
        r.TrySkipPipe();
        var s1 = len1 > 0 && r.HasData(len1) ? r.ReadString(len1) : "";
        r.TrySkipPipe();
        var len2 = r.HasData(2) ? r.ReadUInt16() : (ushort)0;
        r.TrySkipPipe();
        var s2 = len2 > 0 && r.HasData(len2) ? r.ReadString(len2) : "";
        r.TrySkipPipe();
        return $"SecuritronFace: \"{s1}\", \"{s2}\"";
    }

    internal static string? DecodeMagicCaster(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var ref1 = r.ReadRefId();
        r.TrySkipPipe();
        var ref2 = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        var ref3 = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        return $"MagicCaster: {ref1}, {ref2}, {ref3}";
    }

    internal static string? DecodeRefIdUInt32(ref FormDataReader r, string label)
    {
        if (!r.HasData(3)) return null;
        var refId = r.ReadRefId();
        r.TrySkipPipe();
        var val = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        return $"{label}: {refId}, 0x{val:X8}";
    }

    internal static string? DecodeSayToTopicInfo(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var ref1 = r.ReadRefId();
        r.TrySkipPipe();
        var ref2 = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        var b = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        return $"SayToTopicInfo: {ref1}, {ref2}, {b}";
    }

    internal static string? DecodeLeveledItem(ref FormDataReader r)
    {
        if (!r.HasData(4)) return null;
        var val = r.ReadUInt32();
        r.TrySkipPipe();
        var b = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        return $"LeveledItem: 0x{val:X8}, {b}";
    }

    internal static string? DecodeTerminalState(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var b1 = r.ReadByte();
        r.TrySkipPipe();
        var b2 = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        return $"TerminalState: {b1}, {b2}";
    }

    // ── List types (vsval count + repeated entries) ──────────────────

    internal static string? DecodeRunOncePackages(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(3); j++)
        {
            r.ReadRefId();
            r.TrySkipPipe();
            if (r.HasData(1))
            {
                r.ReadByte();
                r.TrySkipPipe();
            }
        }

        return $"RunOncePackages: {listCount} entries";
    }

    internal static string? DecodeFollowers(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(3); j++)
        {
            r.ReadRefId();
            r.TrySkipPipe();
        }

        return $"Follower: {listCount} entries";
    }

    internal static string? DecodeFactionChanges(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(3); j++)
        {
            r.ReadRefId();
            r.TrySkipPipe();
            if (r.HasData(1))
            {
                r.ReadByte();
                r.TrySkipPipe();
            }
        }

        return $"FactionChanges: {listCount} entries";
    }

    internal static string? DecodePlayerCrimeList(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(8); j++)
        {
            r.ReadUInt32();
            r.TrySkipPipe();
            r.ReadUInt32();
            r.TrySkipPipe();
        }

        return $"PlayerCrimeList: {listCount} entries";
    }

    internal static string? DecodeSayOnceADayTopics(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(11); j++)
        {
            r.ReadRefId();
            r.TrySkipPipe();
            r.ReadUInt32();
            r.TrySkipPipe();
            r.ReadUInt32();
            r.TrySkipPipe();
        }

        return $"SayOnceADayTopicInfo: {listCount} entries";
    }

    internal static string? DecodeGuardedRefs(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var listCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < listCount && r.HasData(3); j++)
        {
            r.ReadRefId();
            r.TrySkipPipe();
        }

        return $"GuardedRefData: {listCount} entries";
    }

    // ── Complex structured types ──────────────────────────────────────

    internal static string? DecodeDismemberedLimbs(ref FormDataReader r)
    {
        if (!r.HasData(14)) return null;
        var anU16 = r.ReadUInt16();
        r.TrySkipPipe();
        var anU32A = r.ReadUInt32();
        r.TrySkipPipe();
        var anU32B = r.ReadUInt32();
        r.TrySkipPipe();
        var anByte = r.ReadByte();
        r.TrySkipPipe();
        var anRef = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();

        var outerCount = r.HasData(1) ? r.ReadVsval() : 0;
        r.TrySkipPipe();

        for (var j = 0; j < outerCount && r.HasData(4); j++)
        {
            // 3 individual bytes
            r.ReadByte();
            r.TrySkipPipe();
            r.ReadByte();
            r.TrySkipPipe();
            r.ReadByte();
            r.TrySkipPipe();
            // conditional byte (version > 15, always present for FNV)
            if (r.HasData(1))
            {
                r.ReadByte();
                r.TrySkipPipe();
            }

            // vsval inner count + RefIDs
            var innerCount = r.HasData(1) ? r.ReadVsval() : 0;
            r.TrySkipPipe();
            for (var k = 0; k < innerCount && r.HasData(3); k++)
            {
                r.ReadRefId();
                r.TrySkipPipe();
            }
        }

        return
            $"DismemberedLimbs: {anU16}, 0x{anU32A:X8}/0x{anU32B:X8}, {anByte}, {anRef}, {outerCount} limb(s)";
    }

    internal static string? DecodeScript(ref FormDataReader r)
    {
        // ExtraDataList::SaveGame_v2 line 6497: RefID + ScriptLocals::SaveGame
        if (!r.HasData(3)) return null;

        var refId = r.ReadRefId();
        r.TrySkipPipe();
        if (!r.HasData(1))
        {
            return $"Script: {refId}";
        }

        var slVarCount = r.ReadVsval();
        r.TrySkipPipe();
        for (var j = 0; j < slVarCount && r.HasData(4); j++)
        {
            var varIdx = r.ReadUInt32();
            r.TrySkipPipe();
            if ((varIdx & 0x80000000) != 0)
            {
                // Ref variable: 3B RefID
                if (r.HasData(3))
                {
                    r.ReadRefId();
                    r.TrySkipPipe();
                }
            }
            else
            {
                // Value variable: 8B double
                if (r.HasData(8))
                {
                    r.ReadBytes(8);
                    r.TrySkipPipe();
                }
            }
        }

        // hasEventData byte
        var hasEvent = r.HasData(1) ? r.ReadByte() : (byte)0;
        r.TrySkipPipe();
        if (hasEvent != 0 && r.HasData(8))
        {
            r.ReadBytes(8);
            r.TrySkipPipe(); // 8B event data
        }

        // scriptFlag byte
        if (r.HasData(1))
        {
            r.ReadByte();
            r.TrySkipPipe();
        }

        return $"Script: {refId}, {slVarCount} script var(s)";
    }

    /// <summary>
    ///     Decodes LeveledCreature extra: 2 RefIDs + nested flags.
    ///     Returns (displayValue, shouldAbort). Non-zero nested flags trigger virtual dispatch.
    /// </summary>
    internal static (string display, bool abort) DecodeLeveledCreature(ref FormDataReader r)
    {
        if (!r.HasData(3)) return ("", true);

        var ref1 = r.ReadRefId();
        r.TrySkipPipe();
        var ref2 = r.HasData(3) ? r.ReadRefId() : default;
        r.TrySkipPipe();
        var nestedFlags = r.HasData(4) ? r.ReadUInt32() : 0;
        r.TrySkipPipe();
        if (nestedFlags != 0)
        {
            return (
                $"LeveledCreature: {ref1}, {ref2}, nestedFlags=0x{nestedFlags:X8} (virtual dispatch follows)",
                true);
        }

        return ($"LeveledCreature: {ref1}, {ref2}, nestedFlags=0 (no nested data)", false);
    }

    // ── Partial-decode types (always abort after reading known prefix) ──

    internal static string? DecodeMagicTargetPartial(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var refId = r.ReadRefId();
        r.TrySkipPipe();
        return $"MagicTarget: {refId} (partial — sub-function data follows)";
    }

    internal static string? DecodeTrespassPackagePartial(ref FormDataReader r)
    {
        if (!r.HasData(3)) return null;
        var refId = r.ReadRefId();
        r.TrySkipPipe();
        return $"TrespassPackage: {refId} (partial — virtual dispatch follows)";
    }

    internal static string? DecodePackageDataPartial(ref FormDataReader r)
    {
        if (!r.HasData(1)) return null;
        var val = r.ReadByte();
        r.TrySkipPipe();
        return $"PackageData: {val} (partial — virtual dispatch follows)";
    }

    // ── Type name lookup ──────────────────────────────────────────────

    /// <summary>
    ///     Returns a readable name for an ExtraDataList type code. The names follow the EXTRA_* constants in the
    ///     symbols of the 2010-8-22 and 2011-2-15 executables. An item with <c>Worn</c> is equipped.
    /// </summary>
    internal static string ExtraTypeName(byte type)
    {
        return type switch
        {
            0x0D => "Script",
            0x16 => "Worn",
            0x18 => "PackageStartLocation",
            0x19 => "Package",
            0x1A => "TrespassPackage",
            0x1B => "RunOncePackages",
            0x1C => "ReferencePointer",
            0x1D => "Follower",
            0x1E => "LeveledCreatureModifier",
            0x1F => "Ghost",
            0x21 => "Ownership",
            0x22 => "Global",
            0x23 => "Rank",
            0x24 => "Count",
            0x25 => "Health",
            0x26 => "Uses",
            0x27 => "TimeLeft",
            0x28 => "Charge",
            0x2A => "Lock",
            0x2B => "Teleport",
            0x2C => "MapMarker",
            0x2E => "LeveledCreature",
            0x2F => "LeveledItem",
            0x30 => "Scale",
            0x32 => "MagicCaster",
            0x33 => "MagicTarget",
            0x35 => "PlayerCrimeList",
            0x39 => "ItemDropper",
            0x3C => "MerchantContainer",
            0x3E => "CannotWear",
            0x3F => "Poison",
            0x45 => "FriendHits",
            0x46 => "HeadTrackTarget",
            0x49 => "StartingWorldOrCell",
            0x4A => "HotKey",
            0x4D => "InfoGeneralTopic",
            0x4E => "NoRumors",
            0x50 => "TerminalState",
            0x54 => "ActivateRefChildren",
            0x55 => "TalkingActor",
            0x56 => "ObjectHealth",
            0x5B => "ModelSwap",
            0x5C => "Radius",
            0x5D => "Radiation",
            0x5E => "FactionChanges",
            0x5F => "DismemberedLimbs",
            0x60 => "ActorCause",
            0x6C => "OpenCloseActivateRef",
            0x6E => "Ammo",
            0x70 => "PackageData",
            0x73 => "SayOnceADayTopicInfo",
            0x74 => "EncounterZone",
            0x75 => "SayToTopicInfo",
            0x7C => "GuardedRefData",
            0x89 => "AshPileRef",
            0x8B => "FollowerSwimBreadcrumbs",
            0x8D => "WeaponModSlots",
            0x8F => "SecuritronFace",
            0x90 => "AudioMarker",
            0x91 => "AudioBuoyMarker",
            0x92 => "SpecialRenderFlags",
            _ => $"Extra0x{type:X2}"
        };
    }
}
