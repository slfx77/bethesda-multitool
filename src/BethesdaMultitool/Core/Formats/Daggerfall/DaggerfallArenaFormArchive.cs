using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The 1995 Daggerfall demos' <c>ARCH3D.BSA</c> and <c>DAGGER.SND</c>, which are not yet XnGine BSAs but Arena's
///     container (<see cref="ArenaBsaParser" />): a u16 count, the payloads from offset 2, and 18-byte NAMED records at
///     the end of the file. The entry's identity, a number in the XnGine form, is spelled in its name.
///     <para>
///         Measured 2026-10-14 on the October and November 1995 demos: <c>ARCH3D.BSA</c> holds 192 and 252 records,
///         every one named five decimal digits, three characters and <c>.3D</c> (<c>55004DOR.3D</c> ...
///         <c>99900ARO.3D</c>); <c>DAGGER.SND</c> holds 103, named <c>001</c> to <c>103</c>. All four tile exactly
///         (payloads end where the records begin) with every compression flag 0, and read as XnGine BSAs they are
///         refused: their type words are <c>0x3276</c> (the "v2" of the first mesh's tag) and <c>0x7F7F</c> (the
///         first samples). The readers below take the XnGine form first, as <c>ArchiveProbe</c> does, so a retail
///         archive never reaches the Arena form.
///     </para>
/// </summary>
internal static class DaggerfallArenaFormArchive
{
    /// <summary>
    ///     The entries of an Arena-form archive at <paramref name="path" />, each id parsed from its name by
    ///     <paramref name="idOfName" />; null when the file is an XnGine BSA or does not tile as the Arena form, so the
    ///     caller's XnGine read reports it as before.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     An entry name <paramref name="idOfName" /> refuses (<paramref name="nameRule" /> says what it expects), or a
    ///     compression flag, which no 1995 entry sets.
    /// </exception>
    public static IReadOnlyList<XnGineBsaEntry>? TryRead(string path, Func<string, uint?> idOfName, string nameRule)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(idOfName);
        if (XnGineBsaParser.TryProbe(path) || !ArenaBsaParser.TryProbe(path))
        {
            return null;
        }

        var archive = ArenaBsaParser.Parse(path);
        var entries = new List<XnGineBsaEntry>(archive.Entries.Count);
        foreach (var entry in archive.Entries)
        {
            if (entry.Flag != 0)
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(path)}' entry '{entry.Name}' sets compression flag 0x{entry.Flag:X4}; " +
                    "no Arena-form Daggerfall entry is compressed.");
            }

            var id = idOfName(entry.Name) ??
                     throw new InvalidDataException(
                         $"'{Path.GetFileName(path)}' is an Arena-form archive, but its entry '{entry.Name}' is not " +
                         $"{nameRule}.");
            entries.Add(new XnGineBsaEntry(entry.Name, id, entry.Offset, entry.Size, false));
        }

        return entries;
    }
}
