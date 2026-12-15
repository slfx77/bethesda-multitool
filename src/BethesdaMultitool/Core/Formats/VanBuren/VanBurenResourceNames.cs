using System.Buffers;
using System.Collections.Frozen;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     The authored file names of a <c>.grp</c>'s members (<c>CR_Ant.b3d</c>, <c>CR_Ant.skl</c>,
///     <c>btnclick01.wav</c>). The archive stores none: <c>resource.rht</c> gives each member a name and a type
///     number, and the game's own function from file extension to type number (F3.exe 0x499f10, read
///     December 15, 2026: 44 extensions over 37 numbers) says which extension a number stands for.
///     <para>
///         Two numbers stand for several extensions, and the member's first bytes decide: 100 is <c>b3d</c> or
///         <c>g3d</c> (the text source of a model; one member, CR_Monsta), 200 any still image, of which the build
///         holds TGA and BMP. A member the index does not name keeps the name its position gives it
///         (<c>00012.B3D</c>), and so does every member where no index lies beside the archive, or one that names a
///         position past its end.
///     </para>
///     <para>
///         On the build every one of the 7,044 members gets a name, no archive holds one twice, and none needs a
///         character changed (measured December 15, 2026, by a reader outside the app).
///     </para>
/// </summary>
internal static class VanBurenResourceNames
{
    /// <summary>The characters a name cannot hold as a path part.</summary>
    private static readonly SearchValues<char> Unsafe = SearchValues.Create("/\\:*?\"<>|");

    private static readonly FrozenDictionary<uint, string> Extensions = new Dictionary<uint, string>
    {
        [300] = "dlg",
        [VanBurenResourceIndex.SceneType] = "8",
        [500] = "skn",
        [600] = "skl",
        [700] = "gr2",
        [800] = "ini",
        [900] = "rlz",
        [1000] = "rtd",
        [1100] = "wav",
        [1200] = "amx",
        [VanBurenResourceIndex.MapType] = "map",
        [1400] = "crt",
        [1500] = "veg",
        [1600] = "int",
        [VanBurenResourceIndex.WalkGridType] = "rle",
        [1800] = "itm",
        [1900] = "psf",
        [2000] = "gsf",
        [2100] = "gls",
        [2200] = "sco",
        [2300] = "pce",
        [2400] = "wea",
        [2500] = "arm",
        [2600] = "dor",
        [2700] = "use",
        [2800] = "sst",
        [2900] = "str",
        [3000] = "enc",
        [3100] = "wmp",
        [3200] = "pro",
        [3300] = "spl",
        [3400] = "fnt",
        [3500] = "amo",
        [3600] = "con",
        [3700] = "tok"
    }.ToFrozenDictionary();

    /// <summary>The name of every member, in directory order.</summary>
    /// <param name="members">The archive's directory.</param>
    /// <param name="bytes">The archive's bytes.</param>
    /// <param name="group">Its name in the index: the file's name without <c>.grp</c>.</param>
    /// <param name="index">The build's index.</param>
    /// <returns>As many names as members, none twice.</returns>
    public static IReadOnlyList<string> Of(IReadOnlyList<VanBurenGrpEntry> members, ReadOnlySpan<byte> bytes,
        string group, VanBurenResourceIndex index)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(index);
        var names = members.Select(static entry => entry.Name).ToArray();
        if (index.Entries.Any(entry => IsIn(entry, group) && entry.Index >= names.Length))
        {
            return names;
        }

        var taken = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        for (var at = 0; at < names.Length; at++)
        {
            var member = members[at];
            if (index.Lookup(group, member.Index) is { } entry &&
                NameOf(entry, bytes.Slice((int)member.Offset, member.Size)) is { } name && taken.Add(name))
            {
                names[at] = name;
            }
        }

        return names;
    }

    /// <summary>The index's record of a member listed under its authored name.</summary>
    /// <param name="index">The build's index.</param>
    /// <param name="group">The archive's name in it.</param>
    /// <param name="fileName">The listed name, with its extension.</param>
    /// <returns>The record, or null when the index holds no such name.</returns>
    public static VanBurenResourceEntry? Find(VanBurenResourceIndex index, string group, string fileName)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(fileName);
        var extension = Path.GetExtension(fileName).TrimStart('.');
        var name = Path.GetFileNameWithoutExtension(fileName);
        foreach (var entry in index.Entries)
        {
            if (IsIn(entry, group) && entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                StandsFor(entry.TypeId, extension))
            {
                return entry;
            }
        }

        return null;
    }

    private static bool IsIn(VanBurenResourceEntry entry, string group)
    {
        return entry.Group.Equals(group, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The file name of one member, or null when the index gives none that can be written as a file.</summary>
    /// <param name="entry">The index's record.</param>
    /// <param name="member">The member's bytes; only a model's and a picture's are read.</param>
    /// <returns>The name with its extension, or null.</returns>
    public static string? NameOf(VanBurenResourceEntry entry, ReadOnlySpan<byte> member)
    {
        var extension = entry.TypeId switch
        {
            VanBurenResourceIndex.MeshType => VanBurenB3DFile.IsB3d(member) ? "b3d" : "g3d",
            VanBurenResourceIndex.TextureType => VanBurenPicture.ExtensionOf(member, member.Length)?.TrimStart('.'),
            _ => Extensions.GetValueOrDefault(entry.TypeId)
        };
        return extension is null || entry.Name.Length == 0 || entry.Name.AsSpan().ContainsAny(Unsafe)
            ? null
            : $"{entry.Name}.{extension}";
    }

    private static bool StandsFor(uint typeId, string extension)
    {
        return typeId switch
        {
            VanBurenResourceIndex.MeshType => extension.Equals("b3d", StringComparison.OrdinalIgnoreCase) ||
                                              extension.Equals("g3d", StringComparison.OrdinalIgnoreCase),
            VanBurenResourceIndex.TextureType => extension.Equals("tga", StringComparison.OrdinalIgnoreCase) ||
                                                 extension.Equals("bmp", StringComparison.OrdinalIgnoreCase),
            _ => extension.Equals(Extensions.GetValueOrDefault(typeId), StringComparison.OrdinalIgnoreCase)
        };
    }
}
