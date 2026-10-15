using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Comparable lines for what an Arena install yields, so a disc image can be held to the directory it unpacks to, line
///     for line: synthesized records, the world catalog, a map, a scene and a model document. Two things differ by
///     construction and are replaced by tokens: the data root (it names the directory or the image, and reaches the
///     generator's reason) and the per-instance identity of the classic companion source (a new GUID for every source,
///     directory or image).
/// </summary>
internal static class ArenaDiscParity
{
    private const string CompanionSourcePrefix = "bmt-classic-companions-";

    /// <summary>Every synthesized record: type, FormID, EditorID, full name and every field.</summary>
    public static List<string> RecordLines(RecordCollection records)
    {
        var lines = new List<string>();
        foreach (var record in records.GenericRecords)
        {
            var fields = string.Join("; ", record.Fields.Select(static field => field.Key + "=" + Text(field.Value)));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{record.RecordType} {record.FormId:X8} {record.EditorId} | {record.FullName} | {fields}"));
        }

        return lines;
    }

    /// <summary>Every group and entry of a catalog, with what a viewer shows of each; the data root is a token.</summary>
    public static List<string> CatalogLines(WorldCatalog catalog, string dataRoot)
    {
        var lines = new List<string>();
        lines.AddRange(catalog.Groups.Select(static group => $"group {group.Id} | {group.Label} | {group.ParentId}"));
        foreach (var entry in catalog.Entries)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"entry {entry.Id} | {entry.Label} | {entry.Kind} | {entry.GroupId} | {entry.Capabilities} | " +
                $"{entry.ParentId} | {entry.ContentCount} | {entry.Coordinates?.WorldId} | " +
                $"{Root(entry.Detail, dataRoot)} | {Root(entry.UnavailableReason, dataRoot)}"));
        }

        return lines;
    }

    /// <summary>A map document: each layer, its rasters' pixels and its markers.</summary>
    public static List<string> MapLines(ArenaWorldMapResult map)
    {
        var lines = new List<string> { "omitted " + map.OmittedMarkers };
        foreach (var layer in map.Document.Layers)
        {
            lines.Add($"layer {layer.Id} | {layer.Label} | {layer.Visible}");
            lines.AddRange(layer.Rasters.Select(static raster => string.Create(CultureInfo.InvariantCulture,
                $"  raster {raster.Image.Width}x{raster.Image.Height} {raster.Bounds} {Digest(raster.Image.Pixels.Span)}")));
            lines.AddRange(layer.Markers.Select(static marker => string.Create(CultureInfo.InvariantCulture,
                $"  marker {marker.Id} {marker.Position} {marker.CategoryIndex} {marker.Heading} {marker.Label}")));
        }

        return lines;
    }

    /// <summary>A scene document: its start pose and every placed instance.</summary>
    public static List<string> SceneLines(WorldSceneDocument scene)
    {
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture,
                $"start {scene.StartPose?.Position} {scene.StartPose?.Forward} {scene.StartPose?.Up}")
        };
        lines.AddRange(scene.Instances.Select(static instance => string.Create(CultureInfo.InvariantCulture,
            $"instance {instance.Id} {instance.ModelKey} {instance.Transform}")));
        return lines;
    }

    /// <summary>
    ///     A model document: scenes, nodes, every primitive's vertices and indices, materials, images (with the payload hash
    ///     and the companion path each was read from), diagnostics, native rows and the remaining counts.
    /// </summary>
    public static List<string> ModelLines(ModelDocument model)
    {
        var lines = new List<string>
        {
            $"model {model.SourceFormat} | {model.Name} | {model.DefaultSceneIndex} | {Companion(model.SourceIdentity)}"
        };
        lines.AddRange(model.Scenes.Select(static scene =>
            $"scene {scene.Name} [{string.Join(",", scene.RootNodeIndices)}]"));
        lines.AddRange(model.Nodes.Select(static node => string.Create(CultureInfo.InvariantCulture,
            $"node {node.Name} {node.MeshIndex} [{string.Join(",", node.Children)}] {node.LocalTransform} {node.Visible}")));
        foreach (var mesh in model.Meshes)
        {
            foreach (var primitive in mesh.Primitives)
            {
                var vertices = string.Join(";", primitive.Vertices.Select(static vertex => string.Create(
                    CultureInfo.InvariantCulture, $"{vertex.Position} {vertex.Normal} {vertex.Color} {vertex.TexCoord}")));
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"primitive {mesh.Name}/{primitive.Name} {primitive.MaterialIndex} {primitive.Vertices.Count} " +
                    $"{Digest(Encoding.UTF8.GetBytes(vertices))} {Digest(Encoding.UTF8.GetBytes(string.Join(",", primitive.Indices)))}"));
            }
        }

        lines.AddRange(model.Materials.Select(static material => string.Create(CultureInfo.InvariantCulture,
            $"material {material.Name} {material.BaseColor} {material.AlphaMode} {material.AlphaCutoff} " +
            $"{material.DoubleSided} {material.Unlit}")));
        lines.AddRange(model.Images.Select(static image => string.Create(CultureInfo.InvariantCulture,
            $"image {image.Name} {image.ByteLength} {Digest(image.LegacyContent)} {image.Source?.Original?.Sha256} " +
            $"{image.Source?.StandardPayload?.Payload.Sha256} {image.Source?.Location?.AssetReference?.Path} " +
            $"{image.Source?.Location?.ElementIdentity} {image.Source?.Location?.ByteOffset} " +
            $"{image.Source?.Location?.ByteLength}")));
        lines.AddRange(model.Diagnostics.Select(static diagnostic => "diagnostic " + diagnostic.Code));
        lines.AddRange(model.NativeStates.Select(static row => string.Create(CultureInfo.InvariantCulture,
            $"row {row.Kind} {row.Version} {row.RawByteLength} {row.SourceLocation?.AssetReference?.Path} " +
            $"{Companion(row.PayloadJson)}")));
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"counts samplers {model.Samplers.Count} palettes {model.Palettes.Count} layers {model.LayerSets.Count}"));
        return lines;
    }

    /// <summary>A text with the data root replaced by a token.</summary>
    public static string? Root(string? text, string dataRoot)
    {
        return text?.Replace(dataRoot, "<root>", StringComparison.Ordinal);
    }

    /// <summary>A text with each classic companion source identity (its prefix and 32 hex digits) replaced by the prefix.</summary>
    public static string? Companion(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var builder = new StringBuilder(text.Length);
        var position = 0;
        while (true)
        {
            var found = text.IndexOf(CompanionSourcePrefix, position, StringComparison.Ordinal);
            if (found < 0)
            {
                builder.Append(text, position, text.Length - position);
                return builder.ToString();
            }

            var end = found + CompanionSourcePrefix.Length;
            builder.Append(text, position, end - position);
            var digits = 0;
            while (digits < 32 && end + digits < text.Length && char.IsAsciiHexDigit(text[end + digits]))
            {
                digits++;
            }

            position = end + (digits == 32 ? 32 : 0);
        }
    }

    private static string Text(object? value)
    {
        return value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value?.ToString() ?? "null";
    }

    private static string Digest(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
