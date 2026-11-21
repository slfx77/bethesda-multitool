using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's mesh archive, <c>ARCH3D.BSA</c>: a number-record XnGine BSA whose ids are the
///     game's model ids. Ten ids appear twice on retail, so records are addressed by INDEX here
///     and <see cref="IndexOf" /> returns the first match, as the reference's lookup does.
///     <para>
///         The 1995 demos ship it in Arena's container instead (<see cref="DaggerfallArenaFormArchive" />), each
///         record NAMED five decimal digits, three characters and <c>.3D</c>; the id is the first five characters.
///         Measured 2026-10-14: 192 and 252 records, all in that shape, 444 of 444 parsing as meshes; the loose 1995
///         RDB blocks reference their models by exactly those five digits (580 of 580 and 711 of 711 references match
///         an entry's five-digit stem, measured; since DF95-RDB-MODELS the scene companions answer a bare id with the
///         FIRST entry whose stem spells it, <see cref="ObjectIdOf" />, Assumed, so a 1995 RDB scene resolves all of
///         them), and each RDB slot's three-character description equals the entry's three characters (238 of 238
///         and 318 of 318 slots: a slot's full eight characters are the stored name).
///         ⚠ Near miss: 17 and 16 of the names end in three digits
///         (<c>70506012.3D</c>), so reading the leading run of digits would give ids like 70,506,012 instead of
///         70,506. One November id, 99800, appears twice (<c>99800XXX.3D</c> and <c>99800ARW.3D</c>, byte-identical
///         records), and the first wins here. Assumed: the demo program's model load is unread, and retail's
///         first-wins comes from the reference's lookup, not FALL.EXE; no demo block names 99800.
///     </para>
/// </summary>
internal sealed class DaggerfallArch3DFile
{
    /// <summary>The archive's file name.</summary>
    public const string FileName = "ARCH3D.BSA";

    private readonly byte[] _bytes;
    private readonly IReadOnlyList<XnGineBsaEntry> _entries;
    private readonly Dictionary<uint, int> _firstIndexById;

    private DaggerfallArch3DFile(byte[] bytes, IReadOnlyList<XnGineBsaEntry> entries)
    {
        _bytes = bytes;
        _entries = entries;
        _firstIndexById = new Dictionary<uint, int>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Id is { } id)
            {
                _firstIndexById.TryAdd(id, i);
            }
        }
    }

    /// <summary>Records in the archive.</summary>
    public int Count => _entries.Count;

    /// <summary>Distinct object ids.</summary>
    public int DistinctIdCount => _firstIndexById.Count;

    /// <summary>Opens an ARCH3D.BSA from disk: the retail XnGine form, or the 1995 demos' Arena form.</summary>
    public static DaggerfallArch3DFile Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var arenaForm = DaggerfallArenaFormArchive.TryRead(path, ObjectIdOf,
            "five decimal digits, three characters and \".3D\" (55004DOR.3D)");
        if (arenaForm is not null)
        {
            return new DaggerfallArch3DFile(File.ReadAllBytes(path), arenaForm);
        }

        var archive = XnGineBsaParser.Parse(path);
        if (!archive.IsNumbered)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(path)}' is a name-record BSA; ARCH3D.BSA is number-record.");
        }

        return new DaggerfallArch3DFile(File.ReadAllBytes(path), archive.Entries);
    }

    /// <summary>
    ///     The ARCH3D.BSA of a data directory: the loose file, else the one its PACKED.DAT holds (the 1.0 CD,
    ///     <see cref="ClassicPackedArchive" />), decoded in memory; null when the directory holds neither.
    /// </summary>
    /// <param name="directory">The data directory (ARENA2).</param>
    /// <returns>The archive, or null.</returns>
    public static DaggerfallArch3DFile? OpenInDirectory(string directory)
    {
        return OpenInDirectory(directory, out _);
    }

    /// <summary>
    ///     <see cref="OpenInDirectory(string)" />, with what went wrong when the directory's PACKED.DAT was tried and
    ///     served no ARCH3D.BSA (<see cref="ClassicPackedArchive.Describe" />); null when the loose file or the packed
    ///     one was read, or neither exists.
    /// </summary>
    /// <param name="directory">The data directory (ARENA2).</param>
    /// <param name="packedFailure">The container and the cause, or null.</param>
    /// <returns>The archive, or null.</returns>
    internal static DaggerfallArch3DFile? OpenInDirectory(string directory, out string? packedFailure)
    {
        ArgumentNullException.ThrowIfNull(directory);
        packedFailure = null;
        var path = Path.Combine(directory, FileName);
        if (File.Exists(path))
        {
            return Open(path);
        }

        return ClassicPackedArchive.Find(directory, FileName) is { } source
            ? OpenPacked(source, out packedFailure)
            : null;
    }

    /// <summary>Opens <paramref name="path" />, or, with no file there, its directory's packed ARCH3D.BSA.</summary>
    /// <param name="path">An ARCH3D.BSA path, loose or where a PACKED.DAT beside it would serve it.</param>
    /// <returns>The archive.</returns>
    /// <exception cref="FileNotFoundException">Neither exists.</exception>
    public static DaggerfallArch3DFile OpenAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (File.Exists(path))
        {
            return Open(path);
        }

        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        return string.Equals(Path.GetFileName(full), FileName, StringComparison.OrdinalIgnoreCase)
               && directory is not null
               && OpenInDirectory(directory) is { } packed
            ? packed
            : throw new FileNotFoundException($"No {FileName} at '{path}', loose or in a PACKED.DAT beside it.", path);
    }

    /// <summary>
    ///     The packed ARCH3D.BSA <paramref name="source" /> names, or null when its container holds none.
    /// </summary>
    /// <param name="source">The packed source (<see cref="ClassicPackedArchive.Find" />).</param>
    /// <param name="failure">When null is returned, the container and the cause; else null.</param>
    /// <returns>The archive, or null.</returns>
    internal static DaggerfallArch3DFile? OpenPacked(ClassicPackedSource source, out string? failure)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ClassicPackedArchive.TryRead(source, out var reason) is not { } bytes)
        {
            failure = ClassicPackedArchive.Describe(source, reason ?? ClassicPackedArchive.ContainerUnreadReason);
            return null;
        }

        failure = null;
        return FromBytes(bytes, source.Label);
    }

    /// <summary>An ARCH3D.BSA held in memory: the retail XnGine number-record form only.</summary>
    /// <param name="bytes">The whole archive.</param>
    /// <param name="name">What the archive is called in messages.</param>
    /// <returns>The archive.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a number-record XnGine BSA.</exception>
    internal static DaggerfallArch3DFile FromBytes(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        var archive = XnGineBsaParser.TryParse(bytes, name) ?? throw new InvalidDataException(
            $"'{name}' is not an XnGine BSA: the trailing directory does not tile it.");
        return archive.IsNumbered
            ? new DaggerfallArch3DFile(bytes, archive.Entries)
            : throw new InvalidDataException($"'{name}' is a name-record BSA; ARCH3D.BSA is number-record.");
    }

    /// <summary>The object id at an index.</summary>
    public uint RecordId(int index)
    {
        return _entries[index].Id ?? throw new InvalidDataException($"ARCH3D record {index} has no id.");
    }

    /// <summary>The first index carrying an object id, or -1.</summary>
    public int IndexOf(uint objectId)
    {
        return _firstIndexById.GetValueOrDefault(objectId, -1);
    }

    /// <summary>The raw bytes of one record.</summary>
    public ReadOnlyMemory<byte> RecordBytes(int index)
    {
        var entry = _entries[index];
        if (entry.Offset < 0 || entry.Size < 0 || entry.Offset + entry.Size > _bytes.Length)
        {
            throw new InvalidDataException(
                $"ARCH3D record {index} ({entry.Offset}+{entry.Size}) lies outside the {_bytes.Length}-byte archive.");
        }

        return new ReadOnlyMemory<byte>(_bytes, (int)entry.Offset, entry.Size);
    }

    /// <summary>
    ///     Parses one record with its own id, its stored UV values and Daggerfall's plane texture rule
    ///     (<see cref="XnGineUvHandling.DaggerfallProgram" />: no packed-UV unfold, FALL.EXE's wrapped gradient in the
    ///     decomposer), the reading every Daggerfall route shares: the pane, the tile, the mesh library, and the mesh,
    ///     block and dungeon exports.
    /// </summary>
    public XnGineMesh Parse(int index)
    {
        return XnGineMesh.Parse(RecordBytes(index), RecordId(index), XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram);
    }

    /// <summary>Parses one record, reporting a malformed one instead of throwing.</summary>
    public bool TryParse(int index, [NotNullWhen(true)] out XnGineMesh? mesh, out string? error)
    {
        try
        {
            mesh = Parse(index);
            error = null;
            return true;
        }
        catch (InvalidDataException e)
        {
            mesh = null;
            error = e.Message;
            return false;
        }
    }

    /// <summary>
    ///     The object id an Arena-form entry name spells: its first five characters, when they are decimal digits and
    ///     the name is five digits, three characters and <c>.3D</c>; otherwise null. Since DF95-RDB-MODELS the classic
    ///     scene companions (<c>ClassicModelCompanions</c>) and container facts (<c>ClassicContainerFacts</c>) take the
    ///     id by this same rule, so the archive, a 1995 RDB scene and a mesh read agree on every record's id.
    /// </summary>
    /// <param name="name">The entry's stored name, for example <c>55004DOR.3D</c>.</param>
    /// <returns>The object id, or null when the name is not in that shape.</returns>
    internal static uint? ObjectIdOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length != 11 || !name.EndsWith(".3D", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        uint id = 0;
        for (var i = 0; i < 5; i++)
        {
            if (!char.IsAsciiDigit(name[i]))
            {
                return null;
            }

            id = id * 10 + (uint)(name[i] - '0');
        }

        return id;
    }
}
