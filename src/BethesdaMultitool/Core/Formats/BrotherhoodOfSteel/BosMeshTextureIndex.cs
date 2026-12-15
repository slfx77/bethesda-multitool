using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>The texture a game record names for an object mesh, and where the record is.</summary>
/// <param name="Texture">The texture's asset tag.</param>
/// <param name="File">The data file's name (<c>ALL.DDF</c>).</param>
/// <param name="Record">The record's key in that file.</param>
internal readonly record struct BosMeshTextureName(uint Texture, string File, uint Record);

/// <summary>
///     Which texture each object mesh of a clump is drawn with. A mesh section names none: a <c>.DDF</c> record does,
///     in the asset slot after the mesh's own (spec 15.1). This reads the data files a level loads with the clump, the
///     ones in its folder and the <c>ALL.DDF</c> above it, so a mesh looked at alone can be shown with its texture.
/// </summary>
/// <remarks>
///     <para>
///         The slots by record class (<see cref="BosDataFile.DescribeType" />): the mesh at <c>+0x30</c> and the
///         texture at <c>+0x34</c> in every class that has a mesh; a second pair at <c>+0x3C</c>, <c>+0x40</c> for an
///         actor and a world object, a third at <c>+0xB8</c>, <c>+0xBC</c> for a world object, and a second at
///         <c>+0x40</c>, <c>+0x44</c> for a throwable and a trap. The first pair whose two words are both set names
///         the texture, in directory order, the clump's own folder before <c>ALL.DDF</c>.
///     </para>
///     <para>
///         ⚑ Measured on both discs with a separate Python reader (BOS-CLUMP-ASSETS oracle/final.py, December 15,
///         2026). PS2: 2,041 of the 2,356 mesh sections have their texture in the same clump, 1 names a texture no
///         clump beside it holds and 314 are named by no such pair. Xbox: 1,897 of 2,358 in the same clump, 146 in
///         another clump of the same folder, 1 in none, 314 named by no pair. The 92 meshes of <c>ARMOR.CLP</c> are
///         named by inventory item records (class 3). The 314 are mostly the loose pieces of class 12, "Debris set",
///         whose own texture word is 0; where the game takes their texture from was searched for in the PS2 program and
///         not found, so nothing is guessed for them.
///     </para>
/// </remarks>
internal sealed class BosMeshTextureIndex
{
    /// <summary>The master data file's name, the one a folder above a level holds.</summary>
    public const string MasterFile = "ALL.DDF";

    /// <summary>
    ///     How many folders above the clump are asked for <see cref="MasterFile" /> (the discs need two).
    /// </summary>
    private const int MaximumParents = 4;

    private static readonly EnumerationOptions AnyCase = new() { MatchCasing = MatchCasing.CaseInsensitive };

    private static readonly (int Mesh, int Texture)[] First = [(0x30, 0x34)];
    private static readonly (int Mesh, int Texture)[] Actor = [(0x30, 0x34), (0x3C, 0x40)];
    private static readonly (int Mesh, int Texture)[] WorldObject = [(0x30, 0x34), (0x3C, 0x40), (0xB8, 0xBC)];
    private static readonly (int Mesh, int Texture)[] ThrowableOrTrap = [(0x30, 0x34), (0x40, 0x44)];

    private readonly Dictionary<uint, BosMeshTextureName> _textures = [];

    /// <summary>The meshes a record names a texture for.</summary>
    public int Count => _textures.Count;

    /// <summary>The data files read, in the order they were asked.</summary>
    public List<string> Files { get; } = [];

    /// <summary>
    ///     Reads the data files around a clump: every <c>.DDF</c> of its folder by name, then <c>ALL.DDF</c> of the
    ///     folders above. A file that cannot be read or is not one is passed over.
    /// </summary>
    /// <param name="clumpPath">The clump's path on disk.</param>
    /// <returns>The index, empty when there is no data file.</returns>
    public static BosMeshTextureIndex Around(string clumpPath)
    {
        ArgumentNullException.ThrowIfNull(clumpPath);
        var index = new BosMeshTextureIndex();
        var folder = Path.GetDirectoryName(clumpPath);
        for (var up = 0; folder is { Length: > 0 } && up <= MaximumParents; up++)
        {
            foreach (var path in DataFiles(folder, up == 0 ? "*.DDF" : MasterFile))
            {
                index.TryAdd(path);
            }

            folder = Path.GetDirectoryName(folder);
        }

        return index;
    }

    /// <summary>The texture a record names for the mesh, or null.</summary>
    /// <param name="mesh">The mesh's asset tag.</param>
    public BosMeshTextureName? Find(uint mesh)
    {
        return _textures.TryGetValue(mesh, out var name) ? name : null;
    }

    /// <summary>Adds the pairs of one data file; a mesh an earlier record named keeps that one.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">The file's name.</param>
    /// <returns>Whether the bytes are a data file.</returns>
    public bool Add(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!BosDataFile.TryParse(bytes, name, out var file, out _))
        {
            return false;
        }

        Files.Add(name);
        foreach (var record in file.Records)
        {
            var payload = BosDataFile.Read(bytes, record);
            foreach (var (meshAt, textureAt) in Slots(record.Type))
            {
                if (payload.Length < textureAt + 4)
                {
                    continue;
                }

                var mesh = BinaryPrimitives.ReadUInt32LittleEndian(payload[meshAt..]);
                var texture = BinaryPrimitives.ReadUInt32LittleEndian(payload[textureAt..]);
                if (mesh != 0 && texture != 0)
                {
                    _textures.TryAdd(mesh, new BosMeshTextureName(texture, name, record.Hash));
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     The mesh and texture words of a record class, in the order they are asked (see the type remarks).
    /// </summary>
    private static (int Mesh, int Texture)[] Slots(uint type)
    {
        return type switch
        {
            0 => Actor,
            1 => WorldObject,
            2 or 3 or 12 => First,
            4 or 13 => ThrowableOrTrap,
            _ => []
        };
    }

    private static string[] DataFiles(string folder, string pattern)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder, pattern, AnyCase).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void TryAdd(string path)
    {
        try
        {
            Add(File.ReadAllBytes(path), Path.GetFileName(path));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // A data file that cannot be read names nothing; the mesh is shown without its texture.
        }
    }
}
