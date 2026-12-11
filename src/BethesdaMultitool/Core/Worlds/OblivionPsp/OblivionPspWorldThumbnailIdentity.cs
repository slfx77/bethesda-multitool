using System.Security.Cryptography;
using System.Text;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Content identity for the adapter's fresh-entry map-start scene, before the native producer's draw recipe.</summary>
internal static class OblivionPspWorldThumbnailIdentity
{
    /// <summary>
    ///     Changes when dependency interpretation or the adapter's map-start recipe changes. v2 (psp-zone-export): the
    ///     placed atomics of blend table entries 2, 3 and 5 draw with Shared's additive blend, where v1 drew them as alpha
    ///     blend; Shared's capture identity hashes the camera and the renderer, not the document's materials, so only this
    ///     recipe retires the tiles stored under v1 (design review R-2). v3 (psp-map-and-picking, owner call 7.5): the scene
    ///     composes the render world and one instance per drawn placement instead of one whole-zone model, the sky-dome
    ///     models in the ceilings set; its pixels should not change, but the composition does, so the tiles are made again.
    /// </summary>
    internal const string Recipe = "bmt/oblivion-psp/map-start/dependencies/v3";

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
        // The resolved eye also depends on player and armour outside the zone. Hash the resulting pose so
        // existing tiles can still be reused when those inputs leave the actual framing unchanged.
        if (zone.NominalEye is { Position: var eye })
        {
            writer.Write("nominal-player-eye");
            writer.Write(eye.X);
            writer.Write(eye.Y);
            writer.Write(eye.Z);
        }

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
