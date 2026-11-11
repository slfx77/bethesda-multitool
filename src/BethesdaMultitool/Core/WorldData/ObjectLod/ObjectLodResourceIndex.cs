using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     Resolves a BSResourceID to the GNRL record that holds it (rule R4, claim B4). Built from the world's mesh archives
///     in their list order, the first record of a triple wins (Assumed to be the game's precedence: the archive list's
///     order is BMT's, alphabetical, which puts <c>SeventySix - 00UpdateMain.ba2</c> first; the 5 instanced meshes it
///     shares with <c>SeventySix - Meshes.ba2</c> keep their path). Only the record tables and name tables are read
///     (<see cref="Ba2Parser" />), never a payload; one archive's records are held at a time while the index is built.
///     A DX10 archive, a BSA and an archive that does not read are skipped and listed with the reason.
/// </summary>
internal sealed class ObjectLodResourceIndex
{
    private readonly Dictionary<ObjectLodResourceId, ObjectLodResource> _resources = [];
    private readonly List<string> _skipped = [];

    private ObjectLodResourceIndex()
    {
    }

    /// <summary>The number of indexed triples.</summary>
    public int Count => _resources.Count;

    /// <summary>Records whose triple an earlier archive already held (shadowed, first wins).</summary>
    public int ShadowedRecords { get; private set; }

    /// <summary>Archives not indexed, each with the reason.</summary>
    public IReadOnlyList<string> SkippedArchives => _skipped;

    /// <summary>Builds the index over the world's mesh archives.</summary>
    /// <param name="meshArchivePaths">The mesh archives in the world's list order (BsaDiscovery's MeshesBsaPaths).</param>
    /// <param name="cancellationToken">Cancels between archives.</param>
    /// <returns>The index.</returns>
    public static ObjectLodResourceIndex Build(IReadOnlyList<string> meshArchivePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meshArchivePaths);
        var index = new ObjectLodResourceIndex();
        foreach (var path in meshArchivePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(Path.GetExtension(path), ".ba2", StringComparison.OrdinalIgnoreCase))
            {
                index._skipped.Add(path + ": not a BA2");
                continue;
            }

            var header = Ba2Parser.TryReadHeader(path);
            if (header is null || header.Type != Ba2HeaderType.General)
            {
                index._skipped.Add(path + (header is null ? ": the header does not read" : ": not a GNRL archive"));
                continue;
            }

            Ba2Archive archive;
            try
            {
                archive = Ba2Parser.Parse(path);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or
                                                  NotSupportedException or UnauthorizedAccessException or
                                                  EndOfStreamException)
            {
                index._skipped.Add(path + ": " + exception.Message);
                continue;
            }

            index.Add(archive);
        }

        return index;
    }

    /// <summary>Builds the index over already-parsed archives, in order (tests and callers that hold the archives).</summary>
    /// <param name="archives">GNRL archives in list order.</param>
    /// <returns>The index.</returns>
    public static ObjectLodResourceIndex FromArchives(IEnumerable<Ba2Archive> archives)
    {
        ArgumentNullException.ThrowIfNull(archives);
        var index = new ObjectLodResourceIndex();
        foreach (var archive in archives)
        {
            index.Add(archive);
        }

        return index;
    }

    /// <summary>Resolves a triple to its record's path.</summary>
    /// <param name="id">The resource ID as stored.</param>
    /// <param name="resource">The record's path and archive.</param>
    /// <returns>True when a record holds the triple.</returns>
    public bool TryResolve(ObjectLodResourceId id, [NotNullWhen(true)] out ObjectLodResource? resource)
    {
        return _resources.TryGetValue(id, out resource);
    }

    private void Add(Ba2Archive archive)
    {
        if (archive.Header.Type != Ba2HeaderType.General)
        {
            _skipped.Add(archive.FilePath + ": not a GNRL archive");
            return;
        }

        foreach (var record in archive.Files)
        {
            if (string.IsNullOrEmpty(record.Name) ||
                !ObjectLodResourceId.TryPackExtension(record.Extension, out var extension))
            {
                continue;
            }

            var id = new ObjectLodResourceId(record.NameHash, extension, record.DirHash);
            if (!_resources.TryAdd(id, new ObjectLodResource(record.Name, archive.FilePath)))
            {
                ShadowedRecords++;
            }
        }
    }
}

/// <summary>The record a resource ID names.</summary>
/// <param name="Path">The record's virtual path from the name table (backslash, as stored).</param>
/// <param name="ArchivePath">The archive that holds it.</param>
internal sealed record ObjectLodResource(string Path, string ArchivePath);
