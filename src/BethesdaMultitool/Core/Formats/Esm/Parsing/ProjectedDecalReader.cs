using System.Buffers;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Reflection;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Reads Starfield's decals (PDCL). Each names a material form (MTPT), and that form holds the path of the material.
/// </summary>
internal static class ProjectedDecalReader
{
    private const int RentedBytes = 1024;

    // Starfield's bounds are six floats in meters: the lowest corner, then the highest.
    private const int BoundsBytes = 24;

    private const string MaterialFolder = @"materials\";

    /// <summary>Every decal of the load that names a material, by its FormID.</summary>
    /// <param name="context">The load.</param>
    internal static Dictionary<uint, ProjectedDecalRecord> Read(RecordParserContext context)
    {
        var decals = new Dictionary<uint, ProjectedDecalRecord>();
        if (context.Accessor is null)
        {
            return decals;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(RentedBytes);
        try
        {
            var materials = new Dictionary<uint, string>();
            foreach (var record in context.GetRecordsByType("MTPT"))
            {
                if (context.ReadRecordData(record, buffer) is ({ } data, var size) &&
                    ReadMaterial(data, size, record.IsBigEndian) is { } path)
                {
                    materials.TryAdd(record.FormId, path);
                }
            }

            foreach (var record in context.GetRecordsByType("PDCL"))
            {
                if (context.ReadRecordData(record, buffer) is ({ } data, var size) &&
                    ReadDecal(data, size, record.IsBigEndian, materials) is { } decal)
                {
                    decals.TryAdd(record.FormId, decal with { FormId = record.FormId });
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return decals;
    }

    private static string? ReadMaterial(byte[] data, int size, bool isBigEndian)
    {
        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, size, isBigEndian))
        {
            if (sub.Signature == "REFL" &&
                BethesdaReflectionReader.TryReadObject(data.AsSpan(sub.DataOffset, sub.DataLength), false,
                    "BGSMaterialPathForm", out var form, out _) &&
                form!.Fields.TryGetValue("Material", out var value) &&
                value is BethesdaReflectionStringValue { Value: { Length: > 0 } path })
            {
                return path.StartsWith(MaterialFolder, StringComparison.OrdinalIgnoreCase) ? path : MaterialFolder + path;
            }
        }

        return null;
    }

    private static ProjectedDecalRecord? ReadDecal(
        byte[] data, int size, bool isBigEndian, Dictionary<uint, string> materials)
    {
        string? material = null;
        var extent = Vector3.Zero;
        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, size, isBigEndian))
        {
            switch (sub)
            {
                case { Signature: "OBND", DataLength: BoundsBytes }:
                    var bounds = data.AsSpan(sub.DataOffset, BoundsBytes);
                    extent = Corner(bounds[12..], isBigEndian) - Corner(bounds, isBigEndian);
                    break;
                case { Signature: "DODT", DataLength: 4 }:
                    materials.TryGetValue(
                        RecordParserContext.ReadFormId(data.AsSpan(sub.DataOffset, 4), isBigEndian), out material);
                    break;
            }
        }

        return material is null ? null : new ProjectedDecalRecord { MaterialPath = material, Size = extent };
    }

    private static Vector3 Corner(ReadOnlySpan<byte> data, bool isBigEndian)
    {
        return new Vector3(
            BinaryUtils.ReadFloat(data, 0, isBigEndian),
            BinaryUtils.ReadFloat(data, 4, isBigEndian),
            BinaryUtils.ReadFloat(data, 8, isBigEndian));
    }
}
