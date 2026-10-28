using System.Security.Cryptography;
using System.Text;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Content identity for the adapter's fresh-entry map-start scene, before the native producer's draw recipe.</summary>
internal static class OblivionPspWorldThumbnailIdentity
{
    /// <summary>Changes when dependency interpretation or the adapter's map-start recipe changes.</summary>
    internal const string Recipe = "bmt/oblivion-psp/map-start/dependencies/v1";

    /// <summary>
    ///     Combines the source occurrence and same-read receipts. Unrelated pack payloads, session generations and
    ///     translated labels do not participate; the resolved pack light layout does, because it affects this zone.
    /// </summary>
    public static ThumbnailCacheKey? Create(string packPath, OblivionPspWorldZone zone,
        OblivionPspPersistentDictionaries persistent)
    {
        if (!zone.HasView || (persistent.IsRead && persistent.ContentReceipts is null))
        {
            return null;
        }

        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Recipe);
        writer.Write(packPath);
        writer.Write(zone.Key);
        Write(writer, zone.ContentReceipt);
        writer.Write(zone.LightLayout is { } layout ? (int)layout : -1);
        writer.Write(persistent.IsRead);
        writer.Write(persistent.ContentReceipts?.Count ?? 0);
        if (persistent.ContentReceipts is { } receipts)
        {
            foreach (var receipt in receipts)
            {
                Write(writer, receipt);
            }
        }

        Write(writer, zone.LooseDictionaryReceipt);
        writer.Flush();
        stream.FlushFinalBlock();
        return new ThumbnailCacheKey(hash.Hash!);
    }

    private static void Write(BinaryWriter writer, OblivionPspWorldContentReceipt receipt)
    {
        writer.Write(receipt.Name);
        writer.Write(receipt.Index);
        writer.Write(receipt.Offset);
        writer.Write(receipt.Length);
        writer.Write(receipt.ReadLength);
        writer.Write(receipt.Sha256);
        writer.Write(receipt.Outcome);
    }
}
