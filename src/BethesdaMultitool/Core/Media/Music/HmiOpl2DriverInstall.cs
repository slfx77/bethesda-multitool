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
    /// <summary>Original container identity only after its actual bytes passed the production allowlist.</summary>
    public string? DriverContainerSha256 { get; init; }
    /// <summary>
    ///     Reads the three files from <paramref name="daggerDirectory" /> (<see cref="SelectInstallFile" /> matches
    ///     each name), refusing a missing directory (<see cref="DirectoryNotFoundException" />), a missing file (<see
    ///     cref="FileNotFoundException" />), a name two files match (<see cref="IOException" />) and any file whose
    ///     SHA-256 is not allowlisted (<see cref="NotSupportedException" />).
    /// </summary>
    public static HmiOpl2DriverInstall Load(string daggerDirectory, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(daggerDirectory))
        {
            throw new DirectoryNotFoundException($"The FM driver's DAGGER directory {daggerDirectory} does not exist.");
        }

        var files = Directory.GetFiles(daggerDirectory);
        cancellationToken.ThrowIfCancellationRequested();
        var image = HmiDriverImage.FromInstallFile(ReadInstallFile(files, daggerDirectory, HmiDriverImage.FileName, cancellationToken));
        var melodic = AdlibBank.FromInstallFile(ReadInstallFile(files, daggerDirectory, AdlibBank.MelodicFileName, cancellationToken),
            AdlibBank.MelodicFileName);
        var drum = AdlibBank.FromInstallFile(ReadInstallFile(files, daggerDirectory, AdlibBank.DrumFileName, cancellationToken),
            AdlibBank.DrumFileName);
        return new HmiOpl2DriverInstall(image, melodic, drum) { DriverContainerSha256 = HmiDriverImage.InstallSha256 };
    }

    /// <summary>
    /// Resolves only the original source's own DAGGER directory: a DAGGER root, its ARENA2 directory/song/archive,
    /// or a game root with a direct DAGGER/DF/DAGGER child. Never searches another installed game or a global cache.
    /// </summary>
    public static HmiOpl2DriverInstall LoadForSource(string sourcePath, CancellationToken cancellationToken = default)
    {
        return Load(DirectoryForSource(sourcePath), cancellationToken);
    }

    /// <summary>The bounded source-relative location, independently testable without copyrighted driver bytes.</summary>
    internal static string DirectoryForSource(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullPath = Path.GetFullPath(sourcePath);
        var root = Directory.Exists(fullPath) ? fullPath : Path.GetDirectoryName(fullPath)!;
        if (string.Equals(Path.GetFileName(root), "ARENA2", StringComparison.OrdinalIgnoreCase))
            root = Path.GetDirectoryName(root)!;
        if (Directory.Exists(Path.Combine(root, "DAGGER"))) root = Path.Combine(root, "DAGGER");
        else if (Directory.Exists(Path.Combine(root, "DF", "DAGGER"))) root = Path.Combine(root, "DF", "DAGGER");
        return root;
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

    private static byte[] ReadInstallFile(string[] files, string directory, string name, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(SelectInstallFile(files, directory, name));
        if (stream.Length > 1024 * 1024)
            throw new NotSupportedException($"{name} exceeds the bounded FM install-data size (1 MiB).");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException($"{name} changed length while its FM data was read.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }
}
