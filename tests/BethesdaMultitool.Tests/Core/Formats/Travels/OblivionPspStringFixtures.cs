using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Little-endian writers for synthetic Oblivion PSP string databases and the install trees around them, written from
///     the layout the measurements state (<c>TestOutput/mobile-20261111/PSP-SDB/measure/NOTES.md</c>, "The layout"),
///     never from the production reader: u32 version, u32 N, N pairs of u32 key and u32 text offset in UTF-16 units, then
///     the heap of UTF-16LE strings each ended by one 0x0000 unit.
/// </summary>
internal static class OblivionPspStringFixtures
{
    /// <summary>The pack's path in a tree.</summary>
    public const string PackPath = "PSP_GAME/USRDIR/GR.ARC";

    /// <summary>The boot file's path in a tree.</summary>
    public const string EbootPath = "PSP_GAME/SYSDIR/EBOOT.BIN";

    /// <summary>The 2007-1-11 build's boot file name.</summary>
    public const string BootBinPath = "PSP_GAME/SYSDIR/BOOT.BIN";

    /// <summary>The firmware updater every build also holds, which is no boot file.</summary>
    public const string UpdateEbootPath = "PSP_GAME/SYSDIR/UPDATE/EBOOT.BIN";

    /// <summary>A member written raw: any version, any pairs (offsets in units, unchecked), any heap bytes.</summary>
    public static byte[] Sdb(uint version, (uint Key, uint Offset)[] pairs, byte[] heap)
    {
        var bytes = new byte[8 + (8 * pairs.Length) + heap.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, version);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)pairs.Length);
        for (var i = 0; i < pairs.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8 + (8 * i)), pairs[i].Key);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + (8 * i)), pairs[i].Offset);
        }

        heap.CopyTo(bytes, 8 + (8 * pairs.Length));
        return bytes;
    }

    /// <summary>The heap of <paramref name="texts" />: each text's units, little-endian, then 0x0000. No encoder, so a lone surrogate is kept.</summary>
    public static byte[] Heap(params string[] texts)
    {
        var units = new List<byte>();
        foreach (var text in texts)
        {
            foreach (var c in text)
            {
                units.Add((byte)(c & 0xFF));
                units.Add((byte)(c >> 8));
            }

            units.Add(0);
            units.Add(0);
        }

        return [.. units];
    }

    /// <summary>
    ///     A version 2 member of <paramref name="rows" /> in the order given (so a June-form table may be unsorted); equal
    ///     texts share one heap string and one offset, in the order of first use.
    /// </summary>
    public static byte[] Database(params (uint Key, string Text)[] rows)
    {
        var texts = new List<string>();
        var offsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        uint cursor = 0;
        var pairs = new (uint Key, uint Offset)[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            if (!offsets.TryGetValue(rows[i].Text, out var offset))
            {
                offset = cursor;
                offsets[rows[i].Text] = offset;
                texts.Add(rows[i].Text);
                cursor += (uint)rows[i].Text.Length + 1;
            }

            pairs[i] = (rows[i].Key, offset);
        }

        return Sdb(2, pairs, Heap([.. texts]));
    }

    /// <summary>The ASCII bytes of a text (names in payloads and boot files).</summary>
    public static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    /// <summary>A tree's files: the install marker, the pack, and the boot files asked for.</summary>
    public static Dictionary<string, byte[]> Install(byte[] pack, byte[]? eboot = null, byte[]? bootBin = null,
        byte[]? updateEboot = null)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PSP_GAME/PARAM.SFO"] = Ascii("\0PSF"),
            [PackPath] = pack
        };
        if (eboot is not null)
        {
            files[EbootPath] = eboot;
        }

        if (bootBin is not null)
        {
            files[BootBinPath] = bootBin;
        }

        if (updateEboot is not null)
        {
            files[UpdateEbootPath] = updateEboot;
        }

        return files;
    }

    /// <summary>Writes <paramref name="files" /> under <paramref name="root" /> and returns the root.</summary>
    public static string WriteTree(string root, IReadOnlyDictionary<string, byte[]> files)
    {
        foreach (var (path, bytes) in files)
        {
            var target = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }

        return root;
    }

    /// <summary>The tree's pack file.</summary>
    public static string PackFile(string root)
    {
        return Path.Combine(root, PackPath.Replace('/', Path.DirectorySeparatorChar));
    }
}
