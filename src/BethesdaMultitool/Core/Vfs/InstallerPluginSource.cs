using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>A plugin descriptor in an explicitly selected physical InstallShield set. A plan holds no handles.</summary>
public sealed record InstallerPluginSource
{
    private readonly string _headerDigest;
    private readonly string _dataRoot;
    private readonly InstallShieldSetFile _descriptor;
    private readonly IReadOnlyDictionary<int, VolumeSnapshot> _volumes;

    private sealed record VolumeSnapshot(string Path, long Length, DateTime LastWriteUtc);

    private InstallerPluginSource(InstallShieldSet set, string dataRoot, ArchiveEntry entry, IReadOnlyList<string> volumePaths,
        IReadOnlyDictionary<int, VolumeSnapshot> volumes, string revision)
    {
        _headerDigest = set.HeaderDigest;
        _dataRoot = dataRoot;
        HeaderPath = set.HeaderPath;
        VolumePaths = volumePaths;
        _volumes = volumes;
        _descriptor = (InstallShieldSetFile)entry.Record;
        EntryPath = entry.FullPath;
        Name = entry.Name;
        DescriptorIndex = _descriptor.Index;
        Length = entry.Size;
        // Valid as a path-shaped cache key on either host. A header is a file, so this cannot resolve to a loose plugin.
        var descriptor = DescriptorIndex.ToString(CultureInfo.InvariantCulture) + "-" + revision;
        Identity = Path.Combine(HeaderPath, descriptor, dataRoot, Name);
    }

    public string HeaderPath { get; }
    public IReadOnlyList<string> VolumePaths { get; }
    public string EntryPath { get; }
    public string Name { get; }
    public int DescriptorIndex { get; }
    public long Length { get; }
    public BethesdaGame Game => _dataRoot == "Data Files" ? BethesdaGame.Morrowind : BethesdaGame.Oblivion;
    public string Identity { get; }

    public bool Equals(InstallerPluginSource? other) => other is not null && Identity == other.Identity;
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Identity);

    /// <summary>Discovers winning ESM/ESP descriptors directly in the game data folder, without opening payloads.</summary>
    public static IReadOnlyList<InstallerPluginSource> Discover(string anchorPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(anchorPath);
        var path = Path.GetFullPath(anchorPath);
        if (Directory.Exists(path))
        {
            var candidate = HostPath.TryResolveExisting(path, "data1.hdr");
            if (candidate is null)
            {
                return [];
            }
            path = candidate;
        }
        InstallShieldSet.HeaderDirectory directory;
        try
        {
            var extension = Path.GetExtension(path);
            string? header = path;
            if (extension.Equals(".cab", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(path))
                {
                    return [];
                }
                // Resolve the numbered member's own header before touching its bytes. A coincidentally valid
                // foreign cabinet in its place must not override the selected family's descriptor table.
                header = InstallShieldSet.FindAdjacentHeader(path) ?? InstallShieldSet.FindHeader(path);
            }
            else if (!extension.Equals(".hdr", StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }
            if (header is null)
            {
                return [];
            }
            directory = InstallShieldSet.ReadDirectory(header);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // No game has been identified. Keep the caller's ordinary folder/archive fallback.
            return [];
        }
        // Superseding descriptors share an install path, so they cannot change whether the master path exists.
        var root = FindDataRoot(directory.Files.Where(file => file.IsValid).Select(file => file.InstallPath.Replace('\\', '/')));
        if (root is null)
        {
            return [];
        }

        var set = directory.OpenVolumes(reportVolumeErrors: true);
        using var backend = OwnSet(set);
        var volumes = set.Volumes.OfType<InstallShieldSetVolume>().ToDictionary(v => v.Number,
            v => new VolumeSnapshot(v.Path, v.Length, File.GetLastWriteTimeUtc(v.Path)));
        var volumePaths = Array.AsReadOnly(volumes.OrderBy(pair => pair.Key).Select(pair => pair.Value.Path).ToArray());
        var revision = CabinetRevision(set.HeaderDigest, volumes);
        return backend.WinningEntries
            .Where(entry => string.Equals(entry.FolderPath, root, StringComparison.OrdinalIgnoreCase)
                && IsPluginName(entry.Name)
                && entry.Extension is ".esm" or ".esp")
            .Select(entry => new InstallerPluginSource(set, root, entry, volumePaths, volumes, revision))
            .ToArray();
    }

    private static InstallShieldSetBackend OwnSet(InstallShieldSet set)
    {
        try
        {
            return new InstallShieldSetBackend(set);
        }
        catch
        {
            set.Dispose();
            throw;
        }
    }

    private static string CabinetRevision(string headerDigest, IReadOnlyDictionary<int, VolumeSnapshot> volumes)
    {
        // Include the observed volume membership as well as the header. An explicit reload after a media swap
        // must retire results and cached chunk positions even if data1.hdr is byte-identical.
        var identity = new StringBuilder(headerDigest);
        foreach (var (number, volume) in volumes.OrderBy(pair => pair.Key))
        {
            identity.Append(CultureInfo.InvariantCulture, $"\0{number}\0{Path.GetFileName(volume.Path)}\0{volume.Length}\0{volume.LastWriteUtc.Ticks}");
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
    }

    private static bool IsPluginName(string name) =>
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOfAny(['/', '\\', ':']) < 0;

    internal static string? FindDataRoot(InstallShieldSetBackend backend) =>
        FindDataRoot(backend.WinningEntries.Select(entry => entry.FullPath));

    private static string? FindDataRoot(IEnumerable<string> paths)
    {
        var oblivion = false;
        foreach (var path in paths)
        {
            if (path.Equals("Data Files/Morrowind.esm", StringComparison.OrdinalIgnoreCase))
            {
                return "Data Files";
            }
            oblivion |= path.Equals("Data/Oblivion.esm", StringComparison.OrdinalIgnoreCase);
        }
        return oblivion ? "Data" : null;
    }

    /// <summary>Returns an independent seekable stream owning this read's open set and volumes.</summary>
    public Stream OpenRead()
    {
        var stream = OpenOwnedRead(_descriptor);
        try
        {
            Span<byte> tag = stackalloc byte[4];
            stream.ReadExactly(tag);
            if (!tag.SequenceEqual(_dataRoot == "Data Files" ? "TES3"u8 : "TES4"u8))
            {
                throw new InvalidDataException($"'{HeaderPath}!{EntryPath}' does not have the expected plugin signature.");
            }
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>An owned Data mount containing this set's loose files and winning sibling BSA archives.</summary>
    public IGameFileSystem OpenAssets()
    {
        using var backend = OwnSet(ReopenSet());
        return MorrowindInstallerFileSystem.OpenSelected(backend, this, _dataRoot);
    }

    internal byte[] ReadLoose(ArchiveEntry entry, int maximumBytes)
    {
        using var set = ReopenSet();
        var file = (InstallShieldSetFile)entry.Record;
        _ = OpenStored(set, file);
        return set.Extract(file, maximumBytes);
    }

    internal Stream OpenArchiveDirectory(ArchiveEntry entry)
    {
        if (entry.Size > uint.MaxValue)
        {
            throw new InvalidDataException($"Nested archive '{entry.FullPath}' exceeds its 32-bit offset domain.");
        }
        return OpenOwnedRead((InstallShieldSetFile)entry.Record);
    }

    internal Func<Stream> CreateArchiveOpener(ArchiveEntry entry)
    {
        var file = (InstallShieldSetFile)entry.Record;
        long[]? starts = null;
        return () => OpenOwnedRead(file, GetIndex);

        long[]? GetIndex(InstallShieldSet.StoredReader stored)
        {
            var existing = Volatile.Read(ref starts);
            if (!file.IsCompressed || existing is not null)
            {
                return existing;
            }
            var built = InstallShieldRandomAccessFile.IndexChunks(stored);
            return Interlocked.CompareExchange(ref starts, built, null) ?? built;
        }
    }

    private Stream OpenOwnedRead(InstallShieldSetFile file, Func<InstallShieldSet.StoredReader, long[]?>? index = null)
    {
        var set = ReopenSet();
        try
        {
            var stored = OpenStored(set, file);
            return new InstallShieldSetStream(stored, index?.Invoke(stored), owner: set);
        }
        catch
        {
            set.Dispose();
            throw;
        }
    }

    private InstallShieldSet.StoredReader OpenStored(InstallShieldSet set, InstallShieldSetFile file)
    {
        var stored = set.OpenStored(file);
        foreach (var number in stored.VolumeNumbers)
        {
            var current = set.Volumes[number - 1]!;
            if (!_volumes.TryGetValue(number, out var original) || current.Length != original.Length ||
                current.Path != original.Path || File.GetLastWriteTimeUtc(current.Path) != original.LastWriteUtc)
            {
                var failure = original is not null && current.Length < original.Length
                    ? InstallerVolumeFailure.Truncated : InstallerVolumeFailure.Replaced;
                throw new InstallerVolumeException(current.Path, number, failure,
                    new InvalidDataException($"The volume for '{file.InstallPath}' changed after the plugin was selected."));
            }
        }
        return stored;
    }

    private InstallShieldSet ReopenSet()
    {
        var set = InstallShieldSet.Open(HeaderPath, reportVolumeErrors: true);
        if (set.HeaderDigest == _headerDigest)
        {
            return set;
        }
        set.Dispose();
        throw new InvalidDataException($"The descriptor table of '{HeaderPath}' changed after '{EntryPath}' was selected.");
    }
}
