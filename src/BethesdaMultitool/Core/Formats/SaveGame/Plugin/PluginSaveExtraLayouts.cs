using System.Globalization;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     How each extra of a Skyrim or Fallout 4 save is stored, and the reading of it.
///     <para>
///         The names and the order come from the games' own writers (<c>ExtraDataList::SaveGame</c> in TESV.exe and the
///         Fallout 4 beta of the symbol files). A layout names its values one by one: <c>R</c> a record, <c>b</c> a
///         byte, <c>c</c> a signed byte, <c>h</c>/<c>H</c> an int16 or uint16, <c>i</c>/<c>u</c> an int32 or uint32,
///         <c>f</c> a float, <c>s</c> a text, <c>12x</c> that many bytes whose meaning is not read, <c>[..]</c> a list
///         behind a variable-size count, <c>{..}</c> one behind a uint32 count. <c>v</c> is a variable-size count alone,
///         <c>*</c> a counted run of bytes, <c>P</c> a person record with its flags, <c>D</c> a display name and
///         <c>A</c> an arrow stuck in something.
///     </para>
///     <para>
///         Measured December 15, 2026 over whole references: 295,865 of 295,870 in Skyrim saves and 396,267 of 396,562
///         in Fallout 4 saves end exactly at their last byte. Extras without a layout (a conveyor's start action, a
///         workshop's power grid, the packages of people at work) hold structures of their own and end the reading.
///     </para>
/// </summary>
internal static class PluginSaveExtraLayouts
{
    private const int NoName = -2;

    private static readonly Dictionary<byte, (string Name, string Layout)> Skyrim = new()
    {
        [0x16] = ("Worn", ""),
        [0x17] = ("WornLeft", ""),
        [0x18] = ("PackageStartLocation", "Rfff4x"),
        [0x19] = ("Package", "RR4xbbb"),
        [0x1B] = ("RunOncePacks", "[Rb]"),
        [0x1C] = ("ReferenceHandle", "R"),
        [0x1D] = ("Follower", ""),
        [0x1E] = ("LevCreaModifier", "i"),
        [0x1F] = ("Ghost", "b"),
        [0x21] = ("Ownership", "R"),
        [0x22] = ("Global", "R"),
        [0x23] = ("Rank", "i"),
        [0x24] = ("Count", "h"),
        [0x25] = ("Health", "f"),
        [0x27] = ("TimeLeft", "4x"),
        [0x28] = ("Charge", "f"),
        [0x2A] = ("Lock", "bbR8x"),
        [0x2B] = ("Teleport", "ffffffbR"),
        [0x2C] = ("MapMarker", "b"),
        [0x2D] = ("LeveledCreature", "RRP"),
        [0x2E] = ("LeveledItem", "5x"),
        [0x2F] = ("Scale", "f"),
        [0x31] = ("MagicCaster", "4xR8xR4xRR"),
        [0x32] = ("MagicTarget", "R[Rbv*]"),
        [0x34] = ("PlayerCrimeList", "[8x]"),
        [0x38] = ("ItemDropper", "R"),
        [0x3D] = ("CannotWear", ""),
        [0x3E] = ("Poison", "Ru"),
        [0x44] = ("FriendHits", "[4x]"),
        [0x45] = ("HeadingTarget", "R"),
        [0x48] = ("StartingWorldOrCell", "R"),
        [0x49] = ("Hotkey", "c"),
        [0x4C] = ("InfoGeneralTopic", "s5xRRRR"),
        [0x4D] = ("HasNoRumors", "b"),
        [0x4F] = ("TerminalState", "bb"),
        [0x53] = ("ActivateRefChildren", "4x"),
        [0x54] = ("CanTalkToPlayer", "b"),
        [0x55] = ("ObjectHealth", "f"),
        [0x58] = ("ModelSwap", "R4x"),
        [0x59] = ("Radius", "f"),
        [0x5B] = ("FactionChanges", "[Rb]Rb"),
        [0x5C] = ("DismemberedLimbs", "11xR[4x[R]]"),
        [0x5D] = ("ActorCause", "4x"),
        [0x65] = ("CombatStyle", "R"),
        [0x68] = ("OpenCloseActivateRef", "R"),
        [0x6A] = ("Ammo", "R4x"),
        [0x6F] = ("SayTopicInfoOnceADay", "[R8x]"),
        [0x70] = ("EncounterZone", "R"),
        [0x71] = ("SayToTopicInfo", "Rb4xR[ss9xRRRb]2xRRRR"),
        [0x78] = ("GuardedRefData", "[R5x]"),
        [0x85] = ("AshPileRef", "R"),
        [0x87] = ("FollowerSwimBreadcrumbs", "fffR4x[fffRfffRb]"),
        [0x88] = ("AliasInstanceArray", "[R4x]"),
        [0x8C] = ("PromotedRef", "[R]"),
        [0x8E] = ("OutfitItem", "R"),
        [0x92] = ("SceneData", "R"),
        [0x95] = ("FromAlias", "R4x"),
        [0x96] = ("ShouldWear", "b"),
        [0x98] = ("AttachedArrows3D", "[A56]4x"),
        [0x99] = ("TextDisplayData", "RRiD"),
        [0x9B] = ("Enchantment", "RH"),
        [0x9C] = ("Soul", "b"),
        [0x9D] = ("ForcedTarget", "R"),
        [0x9F] = ("UniqueID", "Hu"),
        [0xA0] = ("Flags", "4x"),
        [0xA1] = ("RefrPath", "88x"),
        [0xA4] = ("ForcedLandingMarker", "R"),
        [0xA9] = ("Interaction", "4xRRb"),
        [0xAF] = ("ScriptedAnimDependence", "{R4x}"),
        [0xB0] = ("CachedScale", "ff")
    };

    private static readonly Dictionary<byte, (string Name, string Layout)> Fallout4 = new()
    {
        [0x0C] = ("Keywords", "[R][b]"),
        [0x17] = ("EssentialProtected", "bb"),
        [0x18] = ("PackageStartLocation", "Rfff4x"),
        [0x19] = ("Package", "RR4xbbb"),
        [0x1B] = ("RunOncePacks", "[Rb]"),
        [0x1C] = ("ReferenceHandles", "RR"),
        [0x1D] = ("Follower", ""),
        [0x1E] = ("LevCreaModifier", "i"),
        [0x1F] = ("Ghost", "b"),
        [0x21] = ("Ownership", "RRb"),
        [0x22] = ("Global", "R"),
        [0x23] = ("Rank", "i"),
        [0x24] = ("Count", "h"),
        [0x25] = ("Health", "f"),
        [0x26] = ("RangedDistOverride", "8x"),
        [0x27] = ("TimeLeft", "4x"),
        [0x28] = ("Charge", "f"),
        [0x2A] = ("Lock", "bbR4x"),
        [0x2B] = ("Teleport", "ffffffbR"),
        [0x2C] = ("MapMarker", "b"),
        [0x2D] = ("LeveledCreature", "RRRRRRRRRRRRRRRP"),
        [0x2E] = ("LeveledItem", "4x"),
        [0x2F] = ("Scale", "f"),
        [0x31] = ("MagicCaster", "4xR8xR4xRR"),
        [0x32] = ("MagicTarget", "R[Rbv*]"),
        [0x34] = ("PlayerCrimeList", "[8x]"),
        [0x35] = ("ObjectInstance", "H{Rbbb}"),
        [0x38] = ("ItemDropper", "R"),
        [0x3D] = ("CannotWear", ""),
        [0x3E] = ("Poison", "Ru"),
        [0x44] = ("FriendHits", "[4x]"),
        [0x45] = ("HeadingTarget", "R"),
        [0x48] = ("StartingWorldOrCell", "R"),
        [0x49] = ("Favorite", "c"),
        [0x4D] = ("HasNoRumors", "b"),
        [0x50] = ("LinkedRef", "[RR]"),
        [0x53] = ("ActivateRefChildren", "4x"),
        [0x54] = ("CanTalkToPlayer", "b"),
        [0x55] = ("ObjectHealth", "f"),
        [0x58] = ("ModelSwap", "R4x"),
        [0x59] = ("Radius", "f"),
        [0x5B] = ("FactionChanges", "[Rb]Rb"),
        [0x5C] = ("DismemberedLimbs", "11xR[9xs[R4x]]"),
        [0x5D] = ("ActorCause", "4x"),
        [0x65] = ("CombatStyle", "R"),
        [0x67] = ("Primitive", "4xfff16x"),
        [0x68] = ("OpenCloseActivateRef", "R"),
        [0x6A] = ("Ammo", "i"),
        [0x6F] = ("SayTopicInfoOnceADay", "[R8x]"),
        [0x70] = ("EncounterZone", "R"),
        [0x71] = ("SayToTopicInfo", "Rb4xR4x[ssbRRRb2xRb]2xRRRRbRR"),
        [0x78] = ("GuardedRefData", "[R9x]"),
        [0x79] = ("CreatureAwakeSound", "8x"),
        [0x82] = ("RadioRepeater", "R9x"),
        [0x85] = ("AshPileRef", "R"),
        [0x87] = ("FollowerSwimBreadcrumbs", "fffR4x[fffRfffRb]"),
        [0x88] = ("AliasInstanceArray", "[R4x]"),
        [0x89] = ("Location", "R"),
        [0x8B] = ("LocationRefType", "R"),
        [0x8C] = ("PromotedRef", "[R]"),
        [0x8E] = ("OutfitItem", "R"),
        [0x92] = ("SceneData", "R"),
        [0x95] = ("FromAlias", "R4x"),
        [0x98] = ("AttachedArrows3D", "[A60]4x"),
        [0x99] = ("TextDisplayData", "RRiHD[sR]"),
        [0x9B] = ("Enchantment", "RH"),
        [0x9C] = ("Soul", "b"),
        [0x9D] = ("ForcedTarget", "R"),
        [0x9F] = ("UniqueID", "HR"),
        [0xA0] = ("Flags", "4x"),
        [0xA1] = ("RefrPath", "88x"),
        [0xA4] = ("ForcedLandingMarker", "R"),
        [0xA9] = ("Interaction", "4xRRb"),
        [0xAC] = ("AttachRef", "R"),
        [0xAF] = ("ScriptedAnimDependence", "{R4x}"),
        [0xB0] = ("CachedScale", "ff"),
        [0xB4] = ("BendableSplineParams", "24x"),
        [0xBB] = ("PowerArmor", "Rb"),
        [0xBD] = ("InputEnableLayer", "4x"),
        [0xC0] = ("RadioReceiver", "9xR"),
        [0xC1] = ("CulledBone", "[s]"),
        [0xC2] = ("ActorValueStorage", "[Rf][Rfff]"),
        [0xC3] = ("DirectAtTarget", "R"),
        [0xC4] = ("ActivateText", "R"),
        [0xC6] = ("ObjectBreakable", "[4x]"),
        [0xC8] = ("IgnoredAttractKeywords", "[R]"),
        [0xC9] = ("ModRank", "i"),
        [0xCD] = ("Type 205", ""),
        [0xCE] = ("Type 206", ""),
        [0xCF] = ("AnimSounds", "[ss4x]"),
        [0xD0] = ("PowerLinks", "[R4x]"),
        [0xD3] = ("InvestedGold", "i"),
        [0xD5] = ("VoiceType", "R")
    };

    /// <summary>
    ///     Reads a list of extras into <paramref name="extras" />. Gives the type of the first one without a layout,
    ///     where the reading has to end, or null when the whole list was read.
    /// </summary>
    internal static byte? Read(PluginSaveReader reader, BethesdaGame game, List<PluginSaveExtra> extras)
    {
        var known = game == BethesdaGame.Skyrim ? Skyrim : Fallout4;
        for (var left = reader.Count(); left > 0; left--)
        {
            var type = reader.Byte();
            if (!known.TryGetValue(type, out var extra))
            {
                return type;
            }

            extras.Add(new PluginSaveExtra(type, extra.Name, ReadValues(reader, extra.Layout, game)));
        }

        return null;
    }

    private static List<object?> ReadValues(PluginSaveReader reader, ReadOnlySpan<char> layout, BethesdaGame game)
    {
        var values = new List<object?>();
        for (var at = 0; at < layout.Length; at++)
        {
            if (layout[at] is '[' or '{')
            {
                var close = Closing(layout, at);
                long count = layout[at] == '[' ? reader.Count() : reader.UInt32();
                values.Add(ReadList(reader, count, layout[(at + 1)..close], game));
                at = close;
                continue;
            }

            if (char.IsAsciiDigit(layout[at]))
            {
                // A number always has the x of skipped bytes behind it.
                values.Add(reader.Take(Number(layout, ref at)).ToArray());
                continue;
            }

            values.Add(layout[at] switch
            {
                'R' => reader.Record(),
                'b' => reader.Byte(),
                'c' => (sbyte)reader.Byte(),
                'h' => reader.Int16(),
                'H' => reader.UInt16(),
                'i' => reader.Int32(),
                'u' => reader.UInt32(),
                'f' => reader.Single(),
                'v' => reader.Count(),
                's' => reader.Text(),
                '*' => reader.Take(reader.Count()).ToArray(),
                'P' => PluginSavedPerson.Read(reader, reader.UInt32(), game),
                'D' => HasOwnName(values) ? reader.Text() : null,
                'A' => ReadArrow(reader, layout, ref at),
                var other => throw new InvalidOperationException($"'{other}' is no part of a layout.")
            });
        }

        return values;
    }

    private static List<object?> ReadList(PluginSaveReader reader, long count, ReadOnlySpan<char> layout,
        BethesdaGame game)
    {
        if (count > reader.Left)
        {
            throw new InvalidDataException($"A list of {count} items at byte {reader.Position} is too long.");
        }

        var list = new List<object?>((int)count);
        for (; count > 0; count--)
        {
            var item = ReadValues(reader, layout, game);
            list.Add(item.Count == 1 ? item[0] : item);
        }

        return list;
    }

    /// <summary>A name of its own follows only when no message and no quest supply one.</summary>
    private static bool HasOwnName(List<object?> values) =>
        values is [SaveRefId { IsNull: true }, SaveRefId { IsNull: true }, NoName, ..];

    /// <summary>An arrow: its record, the bone it sticks in and, where there is one, its place there.</summary>
    private static SaveRefId ReadArrow(PluginSaveReader reader, ReadOnlySpan<char> layout, ref int at)
    {
        at++;
        var size = Number(layout, ref at);
        at--;
        var arrow = reader.Record();
        if (!arrow.IsNull && reader.UInt16() != ushort.MaxValue)
        {
            reader.Take(size);
        }

        return arrow;
    }

    private static int Number(ReadOnlySpan<char> layout, ref int at)
    {
        var start = at;
        while (at < layout.Length && char.IsAsciiDigit(layout[at]))
        {
            at++;
        }

        return int.Parse(layout[start..at], NumberStyles.None, CultureInfo.InvariantCulture);
    }

    private static int Closing(ReadOnlySpan<char> layout, int open)
    {
        var depth = 0;
        for (var at = open; at < layout.Length; at++)
        {
            depth += layout[at] switch { '[' or '{' => 1, ']' or '}' => -1, _ => 0 };
            if (depth == 0)
            {
                return at;
            }
        }

        throw new InvalidOperationException($"'{layout}' has an open list.");
    }
}
