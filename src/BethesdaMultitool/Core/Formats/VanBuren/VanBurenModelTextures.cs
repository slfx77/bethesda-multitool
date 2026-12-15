namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Finds the picture a model's texture name means. A B3D group names a <c>.tga</c> that no archive lists by name;
///     <c>resource.rht</c> does (type 200), so the name without its extension leads to an archive and a position in it.
///     <para>
///         Measured December 15, 2026 by a reader outside the app: a texture name is unique across the build, so the
///         group plays no part; 7,356 of the models' 7,368 references resolve, 37 of them to another archive than the
///         model's. The other 12 name five files that the build does not hold (<c>MusMadMax_LG</c>, <c>MusMadMax</c>,
///         <c>Items_drop</c>, <c>DS_Junktown1</c>, <c>MES_Archenbridge_02Pavement</c>).
///     </para>
/// </summary>
internal sealed class VanBurenModelTextures
{
    private readonly Dictionary<string, VanBurenResourceEntry> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _folder;
    private readonly VanBurenResourceIndex _index;

    private VanBurenModelTextures(string folder, VanBurenResourceIndex index)
    {
        _folder = folder;
        _index = index;
        foreach (var entry in index.Entries.Where(static entry => entry.TypeId == VanBurenResourceIndex.TextureType))
        {
            _byName.TryAdd(entry.Name, entry);
        }
    }

    /// <summary>The textures of the build an archive belongs to, or null without a <c>resource.rht</c>.</summary>
    /// <param name="archivePath">A <c>.grp</c> on disk.</param>
    /// <returns>The textures, or null.</returns>
    public static VanBurenModelTextures? TryLoadBeside(string archivePath)
    {
        ArgumentNullException.ThrowIfNull(archivePath);
        return File.Exists(archivePath) && Path.GetDirectoryName(Path.GetFullPath(archivePath)) is { } folder &&
               VanBurenResourceIndex.TryLoadBeside(archivePath) is { } index
            ? new VanBurenModelTextures(folder, index)
            : null;
    }

    /// <summary>The name <c>resource.rht</c> gives a member, or null.</summary>
    /// <param name="archivePath">The member's archive; its file name without the extension is the group.</param>
    /// <param name="position">The member's position in it.</param>
    /// <returns>The authored name, with no extension, or null.</returns>
    public string? NameOf(string archivePath, int position)
    {
        return _index.Lookup(Path.GetFileNameWithoutExtension(archivePath), position)?.Name;
    }

    /// <summary>The picture a texture reference means, or null when the build holds none of that name.</summary>
    /// <param name="reference">The name as the group stores it, e.g. <c>CR_Cow_LG.tga</c>.</param>
    /// <returns>The entry, or null.</returns>
    public VanBurenResourceEntry? Find(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return _byName.TryGetValue(Path.ChangeExtension(reference, null), out var entry) ? entry : null;
    }

    /// <summary>Reads one picture out of its archive; only the directory record and the picture are read.</summary>
    /// <param name="entry">An entry <see cref="Find" /> returned.</param>
    /// <returns>The picture's bytes.</returns>
    /// <exception cref="IOException">The archive is missing or cannot be read.</exception>
    /// <exception cref="InvalidDataException">The archive has no such member.</exception>
    public byte[] Read(VanBurenResourceEntry entry)
    {
        return VanBurenGrpArchive.ReadMember(Path.Combine(_folder, entry.Group + ".grp"), entry.Index);
    }
}
