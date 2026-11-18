using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Little-endian writers for synthetic Oblivion PSP block resources, written from the layout studies
///     (<c>TestOutput/mobile-20261111/PSP-CONV/layout/LAYOUT.md</c> section 1.2 and
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/layout/LAYOUT.md</c> section 1), never from the production reader: the
///     container (type word, L, the three words, B, the block, N, the pairs, the end mark), a member that holds resource
///     chunks, a wrapped resource, and a temporary <c>GR.ARC</c> on disk.
/// </summary>
internal static class OblivionPspBlockFixtures
{
    /// <summary>The GUID every wrapped test resource carries.</summary>
    public static readonly Guid ResourceGuid = new("6c1d0f5e-2b7a-4c39-9d4e-0a1b2c3d4e5f");

    /// <summary>The end mark of every measured container: eight 0xFF.</summary>
    private static readonly byte[] EndMark = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>
    ///     A container: <paramref name="typeWord" />, L (computed from what is written, plus
    ///     <paramref name="declaredLengthDelta" />), the three words, B, the block, N (the pairs written, plus
    ///     <paramref name="countDelta" />), the pairs, and the end mark (eight 0xFF unless <paramref name="endMark" /> is
    ///     given).
    /// </summary>
    public static byte[] Container(uint typeWord, byte[] block, IReadOnlyList<(uint Field, uint Target)> pairs,
        uint word08 = 2, uint word0C = 0xFFFF, uint word10 = 1, byte[]? endMark = null, int declaredLengthDelta = 0,
        int countDelta = 0)
    {
        var mark = endMark ?? EndMark;
        var length = 0x18 + block.Length + 4 + 8 * pairs.Count + mark.Length;
        var parts = new List<byte[]>
        {
            U32(typeWord),
            U32(unchecked((uint)(length + declaredLengthDelta))),
            U32(word08),
            U32(word0C),
            U32(word10),
            U32((uint)block.Length),
            block,
            U32(unchecked((uint)(pairs.Count + countDelta)))
        };
        foreach (var (field, target) in pairs)
        {
            parts.Add(U32(field));
            parts.Add(U32(target));
        }

        parts.Add(mark);
        return Concat(parts.ToArray());
    }

    /// <summary>A pack member: a class registry that declares no class, then the resource chunks.</summary>
    public static byte[] Member(params byte[][] resourceChunks)
    {
        return Concat(Registry(), Concat(resourceChunks));
    }

    /// <summary>A <c>0x0716</c> resource chunk of the type, an empty name, <see cref="ResourceGuid" /> and a path.</summary>
    public static byte[] Wrapped(string typeName, byte[] payload)
    {
        return Resource(string.Empty, ResourceGuid, typeName, @"z:\oblivion\design\work\test.con", payload);
    }

    /// <summary>Writes a <c>GR.ARC</c> of the members to a new temporary folder; disposing the holder deletes it.</summary>
    public static TempPack WritePack(params (string Name, byte[] Data)[] members)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"bmt-psp-block-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "GR.ARC");
        File.WriteAllBytes(path, Pack(members));
        return new TempPack(folder, path);
    }

    /// <summary>A temporary pack file and the folder that holds it.</summary>
    internal sealed class TempPack : IDisposable
    {
        private readonly string _folder;

        public TempPack(string folder, string path)
        {
            _folder = folder;
            Path = path;
        }

        /// <summary>The pack's file.</summary>
        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }
}
