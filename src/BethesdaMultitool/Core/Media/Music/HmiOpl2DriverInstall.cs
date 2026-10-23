using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The FM driver's three inputs from a Daggerfall install's DAGGER directory: HMIMDRV.386's fmmidi.com image,
///     MELODIC.BNK and DRUM.BNK, each behind its SHA-256 allowlist (Steam 1.07 and the 1.0 CD ship the same three
///     files). Read at run time, never copied (DESIGN.md R4).
/// </summary>
/// <param name="Image">fmmidi.com's image (<see cref="HmiDriverImage" />).</param>
/// <param name="Melodic">MELODIC.BNK, the first bank the driver loads.</param>
/// <param name="Drum">DRUM.BNK, the second.</param>
internal sealed record HmiOpl2DriverInstall(HmiDriverImage Image, AdlibBank Melodic, AdlibBank Drum)
{
    /// <summary>
    ///     Reads the three files from <paramref name="daggerDirectory" /> (<see cref="SelectInstallFile" /> matches
    ///     each name), refusing a missing directory (<see cref="DirectoryNotFoundException" />), a missing file (<see
    ///     cref="FileNotFoundException" />), a name two files match (<see cref="IOException" />) and any file whose
    ///     SHA-256 is not allowlisted (<see cref="NotSupportedException" />).
    /// </summary>
    public static HmiOpl2DriverInstall Load(string daggerDirectory)
    {
        if (!Directory.Exists(daggerDirectory))
        {
            throw new DirectoryNotFoundException($"The FM driver's DAGGER directory {daggerDirectory} does not exist.");
        }

        var files = Directory.GetFiles(daggerDirectory);
        var image = HmiDriverImage.FromInstallFile(ReadInstallFile(files, daggerDirectory, HmiDriverImage.FileName));
        var melodic = AdlibBank.FromInstallFile(ReadInstallFile(files, daggerDirectory, AdlibBank.MelodicFileName),
            AdlibBank.MelodicFileName);
        var drum = AdlibBank.FromInstallFile(ReadInstallFile(files, daggerDirectory, AdlibBank.DrumFileName),
            AdlibBank.DrumFileName);
        return new HmiOpl2DriverInstall(image, melodic, drum);
    }

    /// <summary>
    ///     The one path among <paramref name="paths" /> whose file name equals <paramref name="name" /> ignoring case
    ///     (ordinal), whatever order the file system lists them in: none is a <see cref="FileNotFoundException" />, and
    ///     two (case variants, possible on a case-sensitive file system) an <see cref="IOException" />, since picking
    ///     one would depend on the listing order.
    /// </summary>
    public static string SelectInstallFile(IEnumerable<string> paths, string directory, string name)
    {
        var matches = paths
            .Where(p => string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
        return matches.Count switch
        {
            0 => throw new FileNotFoundException($"The FM driver needs {name} in {directory}.", name),
            1 => matches[0],
            _ => throw new IOException(
                $"{directory} holds {matches.Count} files named {name} in different cases " +
                $"({string.Join(", ", matches.Select(static p => Path.GetFileName(p)))}): refused rather than one " +
                "picked by listing order."),
        };
    }

    /// <summary>Plays <paramref name="messages" /> from a fresh driver (<see cref="HmiOpl2Driver.Play" />).</summary>
    public HmiOpl2Driver Play(IReadOnlyList<HmiPlayedMessage> messages)
    {
        return HmiOpl2Driver.Play(Image, Melodic, Drum, messages);
    }

    private static byte[] ReadInstallFile(string[] files, string directory, string name)
    {
        return File.ReadAllBytes(SelectInstallFile(files, directory, name));
    }
}
