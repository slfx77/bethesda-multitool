using System.Security.Cryptography;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     The identity of the three string tables <c>LocalizedStringTables.TryLoad</c> reads for a plugin, for the opt-in
///     tests whose pins hold text read from those tables (LocalizedNestedStringRetailTests and
///     QuestLogEntriesRetailTests). Such a pin also names the plugin's tables by SHA-256 and skips, as needing
///     re-measuring, when a table is not the pinned file: a depot update can replace a localization archive or the loose
///     Data\Strings and leave the plugin unchanged. The tables both tests pin are here, so a re-measure changes one place.
/// </summary>
internal static class StringTableIdentity
{
    /// <summary>
    ///     Skyrim.esm's English tables: the PC's loose Data\Strings files, byte-identical to the Xbox 360 master's
    ///     copies in Skyrim - Interface.bsa (QUEST-LOG-NESTED measure/identity.txt), so both masters pin these.
    /// </summary>
    internal static Tables Skyrim { get; } = new(
        "368306c797c48939b710a801cb76c3b1e092ab85b8a50e876595e7b76d234ef1",
        "2dcde8ac70c533fc147f2e6ff2a718c669f213578be1d894fabcedfc21a7191e",
        "fee1f4586b51071d5a99531a658109147b57a129d7d305577b8f2137bef1e727");

    /// <summary>
    ///     Skyrim Special Edition's Skyrim.esm English tables, in its Skyrim - Interface.bsa (no loose Data\Strings);
    ///     other files than the original's (SE-QUEST-LOG oracle/tables.txt, December 17, 2026).
    /// </summary>
    internal static Tables SkyrimSpecialEdition { get; } = new(
        "9eba6de4d1cf9f71816c0571b3d407f54b4251f91386233dff6b666420e17405",
        "d0466dd4dda250cf04f32f3c2b0cb3156105c3b1a379c9e5934bd93b4c0c055f",
        "61562ba3f902288ffc00d7c2234968a2fcc301894cb43dafa054eaab6904db3a");

    /// <summary>Fallout4.esm's English tables.</summary>
    internal static Tables Fallout4 { get; } = new(
        "03b8eb754db47383b8fa164bec5b70b2e11a4a6b9f89728562b7437b793ec8a5",
        "0378120d4d4cfea77f3b4caa10c5fc46680fd4246e7f88ccb676835a0bbbcb95",
        "e92c983b6860de06a6205f3ece937c0b1b2ead9cbb35ab06bf1173971950eb32");

    /// <summary>
    ///     Fallout 76's NW.esm tables, in SeventySix - Localization.ba2, as the December 11, 2026 update left them (its
    ///     .STRINGS changed, the other two did not; NW-PINS-2 oracle/tables.txt, December 17, 2026).
    /// </summary>
    internal static Tables Fallout76Nw { get; } = new(
        "eba187694f2e922fd48bd373e842ae39376516d9bfaaf8d6d8b048bb3b32783d",
        "eef467f2bf92fa089274ecf7e64ccb7c632785c8bf0efa709b3c7a4aeccf81ef",
        "34d8d4091b1a5dcc478eeab7f30585366421c3cc072315db64581f7c2814fd93");

    /// <summary>
    ///     The SHA-256 of the three tables <c>LocalizedStringTables.TryLoad</c> reads for the plugin, found the way it
    ///     finds them: one Data-folder mount, the full language name and then the two-letter code per layer ("absent"
    ///     for a table no layer holds).
    /// </summary>
    internal static Tables Of(string pluginPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;
        var stem = Path.GetFileNameWithoutExtension(pluginPath);
        using var dataFolder = GameFileSystem.OpenDataFolder(directory, registry: ArchiveHandleRegistry.Shared);
        return new Tables(Digest("STRINGS"), Digest("DLSTRINGS"), Digest("ILSTRINGS"));

        string Digest(string extension)
        {
            var bytes = dataFolder.TryReadFirstAvailable(
                [$@"Strings\{stem}_English.{extension}", $@"Strings\{stem}_en.{extension}"]);
            return bytes is null ? "absent" : Convert.ToHexStringLower(SHA256.HashData(bytes));
        }
    }

    internal sealed record Tables(string Strings, string DlStrings, string IlStrings);
}
