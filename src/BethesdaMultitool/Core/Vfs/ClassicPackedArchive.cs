using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>A packed file found beside its container: the container's full path, the entry's listed path.</summary>
/// <param name="ContainerPath">The container's full host path, e.g. <c>...\DAGGER\ARENA2\PACKED.DAT</c>.</param>
/// <param name="EntryPath">The entry's path as the container's reader lists it, e.g. <c>ARENA2/ARCH3D.BSA</c>.</param>
internal sealed record ClassicPackedSource(string ContainerPath, string EntryPath)
{
    /// <summary>
    ///     The name a layer or companion over the packed file carries: the container's path, <c>|</c>, the entry path
    ///     as listed (forward slash), so its file name is the archive's own on every host.
    /// </summary>
    public string Label => ContainerPath + "|" + EntryPath;
}

/// <summary>
///     The one rule by which a classic reader finds an archive its install ships only inside another container
///     (<see cref="GameProfile.ClassicPackedFiles" />: the Daggerfall 1.0 CD's ARCH3D.BSA and DAGGER.SND, imploded
///     inside ARENA2\PACKED.DAT). A loose file of the archive's name in the directory always wins, and the container is
///     looked for beside where that loose file would be. The packed file is read out of the container whole, within
///     <see cref="AllowanceBytes" />, and opened in memory; it is never written to disk. The rule is game-agnostic code
///     over profile data: which file a game packs, and where, is its profile's declaration.
/// </summary>
internal static class ClassicPackedArchive
{
    /// <summary>The most bytes a packed file may decode to (the image allowance, 64 MiB).</summary>
    public const long AllowanceBytes = ImageDataRoot.ArchiveAllowanceBytes;

    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    ///     The packed source of the archive <paramref name="fileName" /> in <paramref name="directory" />: the first
    ///     profile declaration (profile order, then list order) whose entry has that file name, when the directory
    ///     holds no loose file of the name and holds that declaration's container. Null otherwise, and for a name that
    ///     holds a separator. The name is tested first, so a lookup of any other archive touches no disk.
    /// </summary>
    /// <param name="directory">The directory the loose archive would sit in (ARENA2).</param>
    /// <param name="fileName">The archive's file name, matched without regard to case.</param>
    /// <returns>The source, or null.</returns>
    public static ClassicPackedSource? Find(string directory, string fileName)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(fileName);
        if (fileName.IndexOfAny(Separators) >= 0)
        {
            return null;
        }

        foreach (var profile in GameProfiles.All)
        {
            foreach (var packed in profile.ClassicPackedFiles)
            {
                if (!string.Equals(EnginePath.FileName(packed.EntryPath), fileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!Directory.Exists(directory) || HostPath.FileExists(directory, fileName))
                {
                    // No directory, or the loose file wins.
                    return null;
                }

                var container = HostPath.TryResolveExisting(directory, EnginePath.FileName(packed.Container));
                if (container is not null && File.Exists(container))
                {
                    return new ClassicPackedSource(Path.GetFullPath(container), packed.EntryPath);
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     The reason <see cref="TryRead(ClassicPackedSource, out string)" /> gives when no archive reader opens the
    ///     container (junk, a truncated copy, a locked file, access denied): the container was never read.
    /// </summary>
    public const string ContainerUnreadReason = "no archive reader opens it";

    /// <summary>
    ///     The packed file's bytes, decoded out of its container within <see cref="AllowanceBytes" />, or null when no
    ///     archive reader opens the container or it holds no such entry.
    /// </summary>
    /// <param name="source">The packed source (<see cref="Find" />).</param>
    /// <returns>The bytes, or null.</returns>
    /// <exception cref="InvalidDataException">
    ///     The container opens but the entry does not decode, or exceeds the bound.
    /// </exception>
    public static byte[]? TryRead(ClassicPackedSource source)
    {
        return TryRead(source, out _);
    }

    /// <summary>
    ///     The packed file's bytes, as <see cref="TryRead(ClassicPackedSource)" />, with the cause of a null in words:
    ///     <see cref="ContainerUnreadReason" /> when no archive reader opens the container, or "it holds no" and the
    ///     entry's file name when the container opened and lists no such entry. The two causes are never merged: only
    ///     the second says what the container holds.
    /// </summary>
    /// <param name="source">The packed source (<see cref="Find" />).</param>
    /// <param name="failure">The cause when the result is null; null when bytes are returned.</param>
    /// <returns>The bytes, or null.</returns>
    /// <exception cref="InvalidDataException">
    ///     The container opens but the entry does not decode, or exceeds the bound.
    /// </exception>
    public static byte[]? TryRead(ClassicPackedSource source, out string? failure)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var container = TryOpenContainer(source);
        if (container is null)
        {
            failure = ContainerUnreadReason;
            return null;
        }

        if (container.FindEntry(source.EntryPath) is not { } entry)
        {
            failure = "it holds no " + EnginePath.FileName(source.EntryPath);
            return null;
        }

        failure = null;
        return container.ExtractBounded(entry, AllowanceBytes);
    }

    /// <summary>The container's reader, which the caller owns, or null when no archive reader opens it.</summary>
    private static ArchiveHandle? TryOpenContainer(ClassicPackedSource source)
    {
        try
        {
            return ArchiveReader.Open(source.ContainerPath);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException
                                          or EndOfStreamException or UnauthorizedAccessException)
        {
            // Debug only: each reader that needs the file reports the cause once, where its user sees it.
            Logger.Instance.Debug("Vfs: {0} is no container that holds {1}: {2}", source.ContainerPath,
                source.EntryPath, error.Message);
            return null;
        }
    }

    /// <summary>
    ///     A sentence naming the container and the cause <see cref="TryRead(ClassicPackedSource, out string)" />
    ///     gave: the container's full path, "does not read:", the cause.
    /// </summary>
    /// <param name="source">The packed source.</param>
    /// <param name="failure">The cause.</param>
    /// <returns>The sentence, without a final period.</returns>
    public static string Describe(ClassicPackedSource source, string failure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(failure);
        return source.ContainerPath + " does not read: " + failure;
    }

    /// <summary>
    ///     The packed file opened in memory under <see cref="ClassicPackedSource.Label" />, or null when its container
    ///     holds none or no in-memory archive family claims its bytes.
    /// </summary>
    /// <param name="source">The packed source (<see cref="Find" />).</param>
    /// <returns>The reader, which the caller owns, or null.</returns>
    /// <exception cref="InvalidDataException">
    ///     The container opens but the entry does not decode, or exceeds the bound.
    /// </exception>
    public static ArchiveHandle? TryOpen(ClassicPackedSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return TryRead(source) is { } bytes ? ArchiveReader.TryOpenInMemory(bytes, source.Label) : null;
    }
}
