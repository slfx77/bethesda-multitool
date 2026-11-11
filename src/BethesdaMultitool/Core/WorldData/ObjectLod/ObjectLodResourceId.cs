using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     A Fallout 76 BSResourceID (nif.xml 18753-18757): the file stem's hash, the four extension bytes as stored and the
///     directory's hash, the triple a BA2 GNRL record stores (claim B4: 15,655 of 15,655 instances name a record this
///     way; the hashes swapped match 0).
/// </summary>
/// <param name="FileHash">The stored File Hash.</param>
/// <param name="Extension">The four stored Extension bytes read as a little-endian uint ("nif\0" is 0x0066696E).</param>
/// <param name="DirectoryHash">The stored Directory Hash.</param>
internal readonly record struct ObjectLodResourceId(uint FileHash, uint Extension, uint DirectoryHash)
{
    /// <summary>
    ///     Packs an extension the way a record's four bytes hold it: its ASCII bytes, NUL-padded to four, little-endian.
    ///     BMT's BA2 reader trims a record's extension at its first NUL, so padding it back restores the stored bytes.
    /// </summary>
    /// <param name="extension">The extension text, at most four ASCII characters.</param>
    /// <param name="packed">The packed bytes.</param>
    /// <returns>False for a longer or non-ASCII extension, which no BSResourceID can name.</returns>
    public static bool TryPackExtension(string extension, out uint packed)
    {
        packed = 0;
        if (extension is null || extension.Length > 4)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[4];
        bytes.Clear();
        for (var i = 0; i < extension.Length; i++)
        {
            if (extension[i] is '\0' or > (char)0x7F)
            {
                return false;
            }

            bytes[i] = (byte)extension[i];
        }

        packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        return true;
    }

    /// <summary>The extension bytes up to the first NUL, as Latin-1 text.</summary>
    public string ExtensionText
    {
        get
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, Extension);
            var end = bytes.IndexOf((byte)0);
            return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"(file 0x{FileHash:X8}, \"{ExtensionText}\", directory 0x{DirectoryHash:X8})");
    }
}
