using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     FALL.EXE's person flats, one rule for the RMB and the RDB scenes (B5, read from FALL.EXE 1.07 and the 1.0 CD and
///     independently verified, 2026-10-09): a flat that becomes a kind-8 person object (sub_845f1) is drawn like a flat, its
///     own texture at its own position, unless FLATS.CFG gives that texture the '?' flag while the options word has bit 2,
///     which the scenes' default state (a location entered in play, no DAGGER.GRD) does not have.
/// </summary>
/// <remarks>
///     <para>
///         Which flats: an RMB block flat whose word at +0xE (its faction) is not 0 (<see cref="RmbEvidence" />; retail: the
///         74 witches of the 14 covens and the shrines' old man, 75 flats in 15 blocks), and an RDB flat outside TEXTURE.199
///         whose byte +0xA is 0x1D (<see cref="RdbEvidence" />; retail: 79 flats in 9 S blocks). The person replaces the flat
///         one to one and is drawn exactly like a flat of its kind (<see cref="DrawEvidence" />), so each scene places it as
///         the flat's own billboard under the flat's identity and keeps a persons row with its faction.
///     </para>
///     <para>
///         When it is hidden (<see cref="GateEvidence" />, <see cref="DaggerfallPersonGate" />): sub_845f1 zeroes the
///         person's texture when FLATS.CFG's entry for it has the '?' flag and the options word has bit 2. Bit 2 is set when
///         DAGGER.GRD exists, and in effect while a location is built during a save load (the options pointer is stale then
///         and reads a word with bit 2 set). A texture FLATS.CFG does not list makes the gate read byte 6 of linear address
///         0. The scenes show the default state, every person drawn, and say which ones the gate would hide.
///     </para>
/// </remarks>
internal static class DaggerfallPersonFlats
{
    /// <summary>The person rule.</summary>
    public const string RuleId = "bmt.daggerfall.persons/1";

    /// <summary>The byte +0xA of an RDB flat that makes it a person.</summary>
    public const byte RdbPersonAction = 0x1D;

    /// <summary>The kind FALL.EXE gives a person object.</summary>
    public const int ObjectKind = 8;

    /// <summary>The evidence of the RMB persons.</summary>
    public const string RmbEvidence =
        "read from FALL.EXE 1.07 and independently verified (B5, 2026-10-09, TestOutput/fall-exe-dungeon-199-person-" +
        "flats-re-20261009 and -verify): sub_1e928 (0x1EAE4..0x1EB2C) hands a block flat whose word +0xE is not 0 to " +
        "sub_845f1 (its texture word and that word as the faction, ecx = 0), copies the flat's composed position (X0 + x, " +
        "H + y, Z0 + z) into the new object and zeroes the flat's texture word, and the misc-flat draw loop skips such a " +
        "flat (0x83DA6); retail: 75 flats, 74 TEXTURE.179 witches in WITCAA00..13 and the TEXTURE.181 #2 old man of " +
        "SHRIAA00, factions 419..432 and 813";

    /// <summary>The evidence of the RDB persons.</summary>
    public const string RdbEvidence =
        "read from FALL.EXE 1.07 (B5, the verifier's listing of rdb_parse_objects): an RDB flat outside TEXTURE.199 whose " +
        "byte +0xA is 0x1D goes to sub_845f1 (0x3659A..0x365DB: its texture word, the faction byte +4 | byte +5 << 8, " +
        "ecx = 0); the person's payload takes the faction at +0 and, from word +2, bit 0x20 of its byte +2 for bit 0x10 and " +
        "bit 0x10 for bit 0x20 (0x365E3..0x3663E); the RDB flat lift applies to it as to every created flat; retail: 79 " +
        "flats of 79 distinct records in 9 S blocks, all in loaded lists";

    /// <summary>The evidence of how a person is drawn.</summary>
    public const string DrawEvidence =
        "read (B5, verified): sub_845f1 with ecx = 0 creates a kind-8 person (0x84711) with a 3-byte payload, a counter-A " +
        "serial and the texture word at +0x1B (a faction of 0 takes 0x187D30[region]); sub_830c7's kind-8 branch " +
        "(0x8352A..0x83592) skips texture words 0 and 0xFFFF and otherwise calls sub_154d00(x, y, z, texture, frame -1, " +
        "mode 4, 0x100), the arguments a misc flat outside TEXTURE.210 gets by day and by night (scale base 0x100, " +
        "brightness 0), with no time test; kind 8 has no handler in sub_7d819, so a person never moves; frame -1 animates " +
        "the record, where the scene shows frame 0";

    /// <summary>The evidence of the FLATS.CFG gate.</summary>
    public const string GateEvidence =
        "read and measured (B5 verifier): sub_845f1 zeroes the person's texture when the FLATS.CFG entry's byte +6 has bit " +
        "1 and the options word [[0x195BF8]] has bit 2 (0x84756..0x84782); sub_503ad sets bit 1 for a flag line starting " +
        "with '?' (0x5043F..0x5044B); game_init (0x4F397..0x4F3AA) and sub_7a983 (0x7AE0A..0x7AE31) set bit 2 when " +
        "DAGGER.GRD exists, which neither the Steam nor the pilot tree holds; in the city capture the 41 of 379 persons " +
        "whose texture was zeroed are exactly the 41 '?' ones (0 of the other 338), because a location built while a save " +
        "loads reads the options word through the stale pointer [0x195BF8] (words 0x4157 and the free fill 0x9696, bit 2 " +
        "set) until sub_7a02a re-points it (0x7A164); for a texture FLATS.CFG does not list, sub_504d8 returns 0 and the " +
        "gate reads byte 6 of linear address 0, the real-mode interrupt table (0x70 under DOSBox-X, bit 1 clear)";

    /// <summary>The state the scenes show.</summary>
    public const string DefaultState =
        "every person drawn: a location entered in play with no DAGGER.GRD (the options word 0x7F02, bit 2 clear, in SAVE0, " +
        "SAVE4 and both captures)";

    /// <summary>Whether an RDB flat is a person: outside TEXTURE.199, byte +0xA 0x1D.</summary>
    /// <param name="flat">The flat resource.</param>
    /// <returns>True for a person.</returns>
    public static bool IsRdbPerson(DaggerfallRdbFlatResource flat)
    {
        return flat.TextureArchive != DaggerfallRdbMarkers.Archive && flat.Action == RdbPersonAction;
    }

    /// <summary>Reads FLATS.CFG once for a scene through the read's companion resolver.</summary>
    /// <param name="owner">The scene occurrence whose companions resolve.</param>
    /// <param name="context">The read context.</param>
    /// <param name="cancellationToken">Cancels resolution and the read.</param>
    /// <returns>The table, or why it was not read.</returns>
    public static DaggerfallFlatsConfigLookup ReadConfig(ModelSourceItem owner, ModelReadContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        var files = new XnGineCompanionFiles(owner, context, DaggerfallFlatsConfig.MaximumBytes, cancellationToken);
        if (files.TryRead(DaggerfallFlatsConfig.FileName, out var reason) is not { } file)
        {
            return new DaggerfallFlatsConfigLookup(null, reason ?? DaggerfallFlatsConfig.FileName + " was not read", null);
        }

        return DaggerfallFlatsConfig.TryParse(file.Bytes, out var config, out var parseReason)
            ? new DaggerfallFlatsConfigLookup(config, null, file.Sha256)
            : new DaggerfallFlatsConfigLookup(null, parseReason, file.Sha256);
    }

    /// <summary>What the FLATS.CFG gate does with a texture (see <see cref="DaggerfallPersonGate" />).</summary>
    /// <param name="lookup">The scene's FLATS.CFG.</param>
    /// <param name="archive">The person's TEXTURE file.</param>
    /// <param name="record">The person's record.</param>
    /// <returns>The gate.</returns>
    public static DaggerfallPersonGate Gate(DaggerfallFlatsConfigLookup lookup, int archive, int record)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        if (lookup.Config is not { } config)
        {
            return DaggerfallPersonGate.Unknown;
        }

        if (!config.TryGet(archive, record, out var entry))
        {
            return DaggerfallPersonGate.Unlisted;
        }

        return entry.Parental ? DaggerfallPersonGate.Parental : DaggerfallPersonGate.Never;
    }

    /// <summary>
    ///     A person's FLATS.CFG facts for its persons row: whether its texture is listed, the entry's caption and flags, the
    ///     gate and when it hides the person.
    /// </summary>
    /// <param name="lookup">The scene's FLATS.CFG.</param>
    /// <param name="archive">The person's TEXTURE file.</param>
    /// <param name="record">The person's record.</param>
    /// <returns>The facts.</returns>
    public static JsonObject Facts(DaggerfallFlatsConfigLookup lookup, int archive, int record)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        var gate = Gate(lookup, archive, record);
        DaggerfallFlatsConfigEntry? entry = null;
        if (lookup.Config is { } config && config.TryGet(archive, record, out var found))
        {
            entry = found;
        }

        return new JsonObject
        {
            ["listed"] = lookup.Config is null ? null : JsonValue.Create(entry is not null),
            ["caption"] = entry?.Caption,
            ["flags"] = entry?.Flags,
            ["gate"] = gate.ToString(),
            ["hiddenWhen"] = HiddenWhen(gate, lookup.Reason)
        };
    }

    /// <summary>When the gate hides a person, as one line.</summary>
    /// <param name="gate">The gate.</param>
    /// <param name="reason">Why FLATS.CFG was not read, for <see cref="DaggerfallPersonGate.Unknown" />.</param>
    /// <returns>The line.</returns>
    public static string HiddenWhen(DaggerfallPersonGate gate, string? reason)
    {
        return gate switch
        {
            DaggerfallPersonGate.Never => "never: FLATS.CFG lists the texture without the '?' flag",
            DaggerfallPersonGate.Parental =>
                "FLATS.CFG's '?' flag: hidden when DAGGER.GRD exists or when the location is built while a save loads " +
                "(the stale options pointer), drawn when the location is entered in play",
            DaggerfallPersonGate.Unlisted =>
                "FLATS.CFG does not list the texture: the gate reads byte 6 of linear address 0, the real-mode interrupt " +
                "table (0x70 under DOSBox-X, bit 1 clear, so never hidden there; on another machine that byte decides)",
            _ => "not known: " + (reason ?? "FLATS.CFG was not read") + "; drawn in the default state either way"
        };
    }
}

/// <summary>The FLATS.CFG a scene's persons were looked up in (<see cref="DaggerfallPersonFlats.ReadConfig" />).</summary>
/// <param name="Config">The table, or null when it was not read.</param>
/// <param name="Reason">Why it was not read, or null.</param>
/// <param name="Sha256">The SHA-256 of the bytes read, or null when none were.</param>
internal sealed record DaggerfallFlatsConfigLookup(DaggerfallFlatsConfig? Config, string? Reason, string? Sha256)
{
    /// <summary>The lookup of a scene that holds no person, which reads nothing.</summary>
    public static DaggerfallFlatsConfigLookup NotNeeded { get; } =
        new(null, "the scene holds no person, so FLATS.CFG was not read", null);
}
