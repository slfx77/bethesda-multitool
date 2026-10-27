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
///         <b>Read</b> (TestOutput/psp-2006-11-21-textures-20261026: investigator, binding verifier claims C1 to C20 and V1
///         to V8; docs/formats/oblivion-psp-texture-binding-20261026.md). The boot's init loads each listed stream once and
///         marks it persistent (byte +0x3C = 1); no play-time release path reaches a marked stream, so its dictionaries stay
///         live for the whole game (C11). 2006-11-21 boots from EBOOT.BIN (0x141DC0, called once from init 0x141F50),
///         2007-1-11 from BOOT.BIN (0x14D80C, through the wrapper 0x14D7E4); every listed stream ships in its pack and
///         holds one dictionary.
///     </para>
///     <para>
///         <b>Recognition.</b> The list belongs to the boot executable, which the adapter does not read at run time. One UMD
///         pairs one executable with one pack (Inferred), so a pack names its build by its directory (the header as stored,
///         the record table and the name table), which an extracted tree and its UMD image share. The six corpus packs have
///         six distinct directories (2007-1-31 and 2007-2-1, alike in every world, placed and material figure, differ by 32
///         bytes). Every other pack keeps the own-entry rule: 2006-6-9, 2007-1-31, 2007-2-1 and 2007-4-27, whose lists are
///         not read.
///     </para>
///     <para>
///         ⚠ A row admits the Unbound outcome for its pack (a name no searched dictionary holds is drawn untextured "as the
///         game draws it"), and that rests on a measurement of the pack, not on a rule BMT applies: no non-zone,
///         non-persistent stream (class templates, UI) holds a name the chain leaves unbound (design D3), which
///         OblivionPspWorldRetailTests pins for both rows. Add a row only with that measurement.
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

    /// <summary>The two builds whose lists are read: 2006-11-21 and 2007-1-11.</summary>
    public static OblivionPspPersistentStreamTable Retail { get; } = new(
    [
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
            "0x2185FC, AddTexture 0x218AC8, current cleared 0xB3B54, zone change 0x8BE0C, purge 0x185FBC")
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
