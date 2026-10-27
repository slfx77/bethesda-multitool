using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The streams an Oblivion PSP boot executable loads once at boot and never releases, in load order, as read from that
///     executable, with the pack directory that names its build.
/// </summary>
/// <param name="Build">The build's date, as the corpus names it.</param>
/// <param name="DirectorySha256">
///     The SHA-256 of the build's pack directory, lower-case hex (<see cref="OblivionPspArchive.DirectorySha256" />).
/// </param>
/// <param name="LoadOrder">The persistent streams, pack entry names in the order the boot loads them.</param>
/// <param name="BootImage">The boot executable the list was read from, its path on the UMD.</param>
/// <param name="BootImageSha256">That executable's SHA-256, for provenance only (nothing reads it at run time).</param>
/// <param name="Source">Where the list and the find rule were read: the addresses in that executable.</param>
internal sealed record OblivionPspPersistentStreamList(
    string Build,
    string DirectorySha256,
    IReadOnlyList<string> LoadOrder,
    string BootImage,
    string BootImageSha256,
    string Source);

/// <summary>
///     The Oblivion PSP builds whose persistent stream lists are read from their boot executables, each keyed by its pack's
///     directory SHA-256 (<see cref="OblivionPspArchive.DirectorySha256" />): the texture chain of a recognized pack
///     searches those streams after the zone's own dictionaries (<see cref="OblivionPspTextureChain" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Read</b> in all six builds (TestOutput/psp-2006-11-21-textures-20261026: investigator, binding verifier
///         claims C1 to C20 and V1 to V8; TestOutput/psp-persistent-lists-20261026: investigators, binding verifier claims
///         re-1 to re-25 and V-1 to V-7; docs/formats/oblivion-psp-texture-binding-20261026.md). The boot's init loads each
///         listed stream once and marks it persistent (byte +0x3C = 1; in 2006-6-9 byte +0x18 of its smaller, 0x1C-byte
///         stream object, re-5). The release walk and the deferred-release adder test the mark first and skip a marked
///         stream, and a zone unload releases zone streams only, so the dictionaries stay live for the whole game (C11,
///         re-7; 2007-4-27's owner-destructor release sites are not traced, and no 2007-4-27 binding depends on its
///         persistent streams). 2006-11-21 boots from EBOOT.BIN (0x141DC0, called once from init 0x141F50), 2007-1-11
///         from BOOT.BIN (0x14D80C, through the wrapper 0x14D7E4), the other four from EBOOT.BIN, each loader run as game
///         code with its gates admitting every listed stream (<see cref="OblivionPspPersistentStreamList.Source" />). Every
///         listed stream ships in its pack and holds one dictionary; those of 2007-4-27's PlayerAnimations, Biped and
///         ThirdPerson and of each listed Quests hold no raster.
///     </para>
///     <para>
///         <b>Recognition.</b> The list belongs to the boot executable, which the adapter does not read at run time. One UMD
///         pairs one executable with one pack (Inferred), so a pack names its build by its directory (the header as stored,
///         the record table and the name table), which an extracted tree and its UMD image share. The six corpus packs have
///         six distinct directories (2007-1-31 and 2007-2-1, alike in every world, placed and material figure, differ by 32
///         bytes), and the table holds all six; a pack outside it (none in the corpus) keeps the own-entry rule, Assumed.
///     </para>
///     <para>
///         ⚠ A row admits the Unbound outcome for its pack (a name no searched dictionary holds is drawn untextured "as the
///         game draws it"), and that rests on a measurement of the pack, not on a rule BMT applies: no non-zone,
///         non-persistent stream (class templates, UI) holds a name the chain leaves unbound (design D3).
///         OblivionPspWorldRetailTests pins it for 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1
///         (UnboundNames_NoClassOrUiStreamHoldsThem); it is vacuous for 2006-6-9 and 2007-4-27, whose chains leave no name
///         unbound (NoNameIsUnbound_WhereD3IsVacuous). Add a row only with that measurement.
///     </para>
/// </remarks>
internal sealed class OblivionPspPersistentStreamTable
{
    /// <summary>Creates a table; tests build their own.</summary>
    /// <param name="lists">The rows.</param>
    public OblivionPspPersistentStreamTable(IReadOnlyList<OblivionPspPersistentStreamList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        Lists = lists;
    }

    /// <summary>The six builds whose lists are read, in date order.</summary>
    public static OblivionPspPersistentStreamTable Retail { get; } = new(
    [
        new OblivionPspPersistentStreamList("2006-6-9",
            "77c7b95552209fc179c9de1b3b8bcba5ff7e603f7e6a698da62e5013eab4fb46",
            ["GlobalStream"],
            "PSP_GAME/SYSDIR/EBOOT.BIN",
            "54ff0f44c709362d8ee8d45f08785619a6e6fa1da148124bef9c08f48f74b219",
            "EBOOT 0x131860 (stream load 0x16B498, flag +0x18 at 0x131880), the last call of init 0x131950 " +
            "(0x131CD4); find 0x1E947C, compare 0x1E93F0, FindNamed 0x1E9C4C, Create 0x1E9708, AddTexture 0x1E9BD4, " +
            "current cleared 0xC8258, zone change 0x9C060 (core 0x9BF68), purge 0x1671F4; G created 0xC9AE0, ZoneTXD " +
            "0x9B234, move into G 0xC9A80, G prune 0xC9AA4 (command 7 0x9B7C8)"),
        new OblivionPspPersistentStreamList("2006-11-21",
            "4a67f347bd06ba375c0a46057546ceba7f6e5bbba72e9d0a6ddd2c7b9202cb05",
            ["GlobalStream", "Heads", "Weapons", "Effects", "Body", "Quests"],
            "PSP_GAME/SYSDIR/EBOOT.BIN",
            "78796a01775f3284556cb9a9dd29367d2e796ed4176126244232fda0fc75f0eb",
            "EBOOT 0x141DC0, called once from init 0x141F50 (0x142354); find 0x20B390, compare 0x20B304, FindNamed " +
            "0x20BB60, Create 0x20B61C, AddTexture 0x20BAE8, current cleared 0xAD578, zone change 0x85D40, purge 0x17976C"),
        new OblivionPspPersistentStreamList("2007-1-11",
            "bc6061114f414d79e5db1969a8e3b2fd03826005948d46df53fcf35c0e3b4a46",
            [
                "GlobalStream", "CharacterCreationStream", "Journal", "JournalDependant", "Heads", "Weapons", "Effects2",
                "Body", "Body2", "Armour", "BipedArmour", "Quests"
            ],
            "PSP_GAME/SYSDIR/BOOT.BIN",
            "b5c2a82902ef5e673227c5064f493d0d3e3534bb7336122e2f8b30bc58db6d06",
            "BOOT.BIN 0x14D80C (wrapper 0x14D7E4); find 0x218370, compare 0x2182E4, FindNamed 0x218B40, Create " +
            "0x2185FC, AddTexture 0x218AC8, current cleared 0xB3B54, zone change 0x8BE0C, purge 0x185FBC"),
        new OblivionPspPersistentStreamList("2007-1-31",
            "fe13b98a0bb987b07ff4c3aa2d278acba6d2056ed84aba86c4d428a5a13bd8b3",
            [
                "GlobalStream", "CharacterCreationStream", "Journal", "JournalDependant", "Heads", "Weapons", "Effects2",
                "Body", "Body2", "Armour", "BipedArmour", "Quests"
            ],
            "PSP_GAME/SYSDIR/EBOOT.BIN",
            "ca5c94a9289ff310d7a8f9bcfdd05b9cb01f715ad50bc6d6b86822a24e67b843",
            "EBOOT 0x14DEA8 (wrapper 0x14DE80: stream load 0x18BAC4, flag +0x3C at 0x14DE98; gate 0x14DB98 " +
            "returns 1), called once from init 0x14E134 (0x14E59C); find 0x218E6C, compare 0x218DE0, FindNamed " +
            "0x21963C, Create 0x2190F8, AddTexture 0x2195C4, current cleared 0xB5BA8, zone change 0x8C328 (core " +
            "0x8C164), purge 0x1869C8"),
        new OblivionPspPersistentStreamList("2007-2-1",
            "81bc910a2313d05e482e048a031076d12938f73eb216fb0781fbe5107aa87ad2",
            [
                "GlobalStream", "CharacterCreationStream", "Journal", "JournalDependant", "Heads", "Weapons", "Effects2",
                "Body", "Body2", "Armour", "BipedArmour", "Quests"
            ],
            "PSP_GAME/SYSDIR/EBOOT.BIN",
            "8cbe17a1d5038e5849a3bb744ad748e04e312dc8adb8dcb56e2361719e427541",
            "EBOOT 0x14DF24 (wrapper 0x14DEFC: stream load 0x18BB40, flag +0x3C at 0x14DF14; gate 0x14DC14 " +
            "returns 1), called once from init 0x14E1B0 (0x14E618); find 0x218EE8, compare 0x218E5C, FindNamed " +
            "0x2196B8, Create 0x219174, AddTexture 0x219640, current cleared 0xB5C24, zone change 0x8C3A4 (core " +
            "0x8C1E0), purge 0x186A44"),
        new OblivionPspPersistentStreamList("2007-4-27",
            "c3eee00f1b2eda9f2a7481d3eb67dbe74af67e7f867da1c59dcc0ef96ad4db89",
            [
                "GlobalStream", "PlayerAnimations", "JournalDependant", "Heads", "Weapons", "Effects", "Biped",
                "ThirdPerson", "Quests"
            ],
            "PSP_GAME/SYSDIR/EBOOT.BIN",
            "240fdcea895f544a4a52a4ab32b8a1924de24aaf02fbf34a459a173bbc88e30d",
            "EBOOT 0x1C7378 (wrapper 0x1C7350: stream load 0x21713C, flag +0x3C at 0x1C7368; gate 0x1C67A8 " +
            "returns 1), called once from init 0x1C760C (0x1C7A74); find 0x2A2768 (it calls FindNamed 0x2A2F3C at " +
            "0x2A27A8, which calls the compare 0x2A26C8 at 0x2A2F7C), Create 0x2A29B8, AddTexture 0x2A2EC4, current " +
            "cleared 0x101358, zone change 0xBF388 (core 0xBF1C4), PrePurge and PostPurge 0xBE5E8")
    ]);

    /// <summary>The rows.</summary>
    public IReadOnlyList<OblivionPspPersistentStreamList> Lists { get; }

    /// <summary>The row whose directory SHA-256 equals the pack's (an ordinal compare), or null.</summary>
    /// <param name="archive">The pack.</param>
    /// <returns>The row, or null when the pack names no build whose list is read.</returns>
    public OblivionPspPersistentStreamList? Match(OblivionPspArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        foreach (var list in Lists)
        {
            if (string.Equals(list.DirectorySha256, archive.DirectorySha256, StringComparison.Ordinal))
            {
                return list;
            }
        }

        return null;
    }
}
