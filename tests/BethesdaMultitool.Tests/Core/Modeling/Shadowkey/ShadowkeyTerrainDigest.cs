using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The order-independent terrain digest of the zone textures package (design section 9.2, review S2), read back from
///     a composed zone document: one canonical record per drawn triangle, 19 int32 values: node (0 main, 1 roofs, 2 sky
///     lids), kind (0 floor, 1 underside, 2 top, 3 riser, 4 downstand), texture, row, then per vertex in document order
///     x, y, z, U x 256, V x 256 (each an exact integer); the records sorted lexicographically by their SIGNED int32
///     values (not by their bytes), written as little-endian int32 and hashed with SHA-256. The variant digest is the
///     SHA-256 of the sorted (texture, row) pairs, two little-endian int32 each. Node, kind, texture and row are read from
///     the node's mesh, the primitive name and its material's name, so the digest does not depend on primitive order; the
///     Python oracles write the same records from the bytes alone (<c>tools/scripts/gate2/shadowkey_cover.py</c>
///     <c>terrain_expectation</c>). The stem is matched ignoring case (a zone's stem is its file name as found).
/// </summary>
internal static class ShadowkeyTerrainDigest
{
    /// <summary>The mesh name suffixes of the three nodes, in node order.</summary>
    private static readonly string[] NodeSuffixes = [" terrain", " terrain roofs", " terrain sky lids"];

    /// <summary>The node names the census keys use.</summary>
    private static readonly string[] NodeKeys = ["main", "roofs", "skyLids"];

    /// <summary>The face kinds, in their canonical order.</summary>
    private static readonly string[] KindNames = ["floor", "underside", "top", "riser", "downstand"];

    /// <summary>Every drawn triangle's canonical record.</summary>
    /// <exception cref="InvalidDataException">A primitive's name and material disagree, or a value is not an exact integer.</exception>
    public static List<int[]> Records(ModelDocument document, string stem)
    {
        ArgumentNullException.ThrowIfNull(document);
        var records = new List<int[]>();
        for (var node = 0; node < NodeSuffixes.Length; node++)
        {
            var name = stem + NodeSuffixes[node];
            var mesh = document.Meshes.SingleOrDefault(m => m.Name.EndsWith(name, StringComparison.OrdinalIgnoreCase));
            if (mesh is null)
            {
                continue;
            }

            foreach (var primitive in mesh.Primitives)
            {
                var (kind, texture, row) = ParsePrimitive(primitive.Name);
                var material = document.Materials[primitive.MaterialIndex!.Value];
                if (!material.Name.EndsWith(ShadowkeyZoneTerrain.MaterialName(stem, texture, row),
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"{primitive.Name} draws through material {material.Name}.");
                }

                for (var first = 0; first + 2 < primitive.Indices.Count; first += 3)
                {
                    var record = new int[19];
                    record[0] = node;
                    record[1] = kind;
                    record[2] = texture;
                    record[3] = row;
                    for (var corner = 0; corner < 3; corner++)
                    {
                        var vertex = primitive.Vertices[primitive.Indices[first + corner]];
                        record[4 + corner * 5] = Exact(vertex.Position.X);
                        record[5 + corner * 5] = Exact(vertex.Position.Y);
                        record[6 + corner * 5] = Exact(vertex.Position.Z);
                        record[7 + corner * 5] = Exact(vertex.TexCoord.X * 256f);
                        record[8 + corner * 5] = Exact(vertex.TexCoord.Y * 256f);
                    }

                    records.Add(record);
                }
            }
        }

        return records;
    }

    /// <summary>The SHA-256 of the sorted records (see the type remarks).</summary>
    public static string Digest(IEnumerable<int[]> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var sorted = records.ToList();
        sorted.Sort(Compare);
        var bytes = new byte[sorted.Count * 19 * 4];
        for (var r = 0; r < sorted.Count; r++)
        {
            for (var i = 0; i < 19; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((r * 19 + i) * 4), sorted[r][i]);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The (texture, row) variants named by the terrain's materials, in material order.</summary>
    public static List<(int Texture, int Row)> Variants(ModelDocument document, string stem)
    {
        ArgumentNullException.ThrowIfNull(document);
        var marker = stem + ".ztx";
        var variants = new List<(int, int)>();
        foreach (var material in document.Materials)
        {
            var at = material.Name.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                continue;
            }

            var tail = material.Name[(at + marker.Length)..];
            var split = tail.IndexOf("@r", StringComparison.Ordinal);
            if (split < 0)
            {
                continue;
            }

            variants.Add((int.Parse(tail[..split], CultureInfo.InvariantCulture),
                int.Parse(tail[(split + 2)..], CultureInfo.InvariantCulture)));
        }

        return variants;
    }

    /// <summary>The SHA-256 of the sorted (texture, row) pairs.</summary>
    public static string VariantDigest(IEnumerable<(int Texture, int Row)> variants)
    {
        ArgumentNullException.ThrowIfNull(variants);
        var sorted = variants.Order().ToList();
        var bytes = new byte[sorted.Count * 8];
        for (var i = 0; i < sorted.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 8), sorted[i].Texture);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 8 + 4), sorted[i].Row);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Drawn triangles per <c>node/kind</c> (<c>main/floor</c>, <c>roofs/top</c>, ...), kinds with none left out.</summary>
    public static SortedDictionary<string, int> Triangles(IEnumerable<int[]> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            var key = NodeKeys[record[0]] + "/" + KindNames[record[1]];
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        return counts;
    }

    /// <summary>A primitive name <c>kind/ztxNN/rRR</c> as (kind code, texture, row).</summary>
    private static (int Kind, int Texture, int Row) ParsePrimitive(string name)
    {
        var parts = name.Split('/');
        var kind = parts.Length == 3 ? Array.IndexOf(KindNames, parts[0]) : -1;
        if (kind < 0 || !parts[1].StartsWith("ztx", StringComparison.Ordinal) || !parts[2].StartsWith('r'))
        {
            throw new InvalidDataException($"'{name}' is not a terrain primitive name.");
        }

        return (kind, int.Parse(parts[1][3..], CultureInfo.InvariantCulture),
            int.Parse(parts[2][1..], CultureInfo.InvariantCulture));
    }

    private static int Exact(float value)
    {
        var rounded = MathF.Round(value);
        if (rounded != value)
        {
            throw new InvalidDataException($"{value} is not an exact integer.");
        }

        return checked((int)rounded);
    }

    private static int Compare(int[] left, int[] right)
    {
        for (var i = 0; i < left.Length; i++)
        {
            var order = left[i].CompareTo(right[i]);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }
}
