using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Materializes the carver's media and the runtime exporters' DDS and GLB files in one owned opening.</summary>
internal static class DumpAssetRecovery
{
    internal const string MeshFolder = @"Runtime meshes";

    internal static Dictionary<string, ExtractedMesh> Write(AnalysisResult analysis, string recovered,
        string companions, Dictionary<string, long> offsets, CancellationToken token, Dictionary<string, string?>? recordPaths = null)
    {
        using var file = File.OpenRead(analysis.FilePath);
        if (file.Length != analysis.FileSize)
            throw new IOException("The dump changed after its recovery scan.");
        using var mapping = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read,
            HandleInheritability.None, leaveOpen: true);
        using var view = mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        foreach (var item in analysis.CarvedFiles)
        {
            token.ThrowIfCancellationRequested();
            if (item.SignatureId is null || FormatRegistry.GetBySignatureId(item.SignatureId) is not { } format ||
                format.Category is not (FileCategory.Audio or FileCategory.Texture or FileCategory.Image or
                    FileCategory.Model or FileCategory.Video or FileCategory.Script or FileCategory.Xbox))
                continue;

            if (CarveExtractor.PrepareExtraction(view, file.Length, item.Offset, item.SignatureId, format,
                    null, analysis.MinidumpInfo) is not { } carve)
                continue;
            var partial = carve.Residency.Coverage < 1 || item.IsTruncated;
            var folder = Path.Combine(recovered, partial ? "Partial files" : "Files", format.Category.ToString());
            Directory.CreateDirectory(folder);
            var name = Path.GetFileName(carve.OutputFile.Replace('\\', '/'));
            var stem = AssetNameResolver.SanitizeFileName(Path.GetFileNameWithoutExtension(name));
            var ext = Path.GetExtension(name);
            var offset = $"{item.Offset:X8}";
            var destination = Path.Combine(folder, (stem == offset ? offset : $"{offset}_{stem}") + ext);
            File.WriteAllBytes(destination, carve.Data);
            RememberOffset(destination, carve.FileOffset);
            if (!partial) RememberPath(carve.OriginalPath ?? item.FileName, destination);
            if (!partial && format.Category == FileCategory.Texture &&
                TextureCompanionPath(companions, carve.OriginalPath ?? item.FileName) is { } texturePath)
            {
                var dds = NifTextureLoader.ConvertDdxIfNeeded(carve.Data);
                if (dds.AsSpan().StartsWith("DDS "u8))
                    WriteCompanion(texturePath, dds);
            }
        }

        foreach (var texture in analysis.RuntimeTextures ?? [])
        {
            token.ThrowIfCancellationRequested();
            var name = AssetNameResolver.SanitizeFileName(Path.GetFileNameWithoutExtension(
                texture.Filename?.Replace('\\', '/') ?? "texture"));
            var path = Path.Combine(recovered, "Runtime textures", $"{texture.SourceOffset:X8}_{name}.dds");
            DdsExporter.Export(texture, path);
            RememberPath(texture.Filename, path);
            if (texture.PixelDataFileOffset > 0) RememberOffset(path, texture.PixelDataFileOffset);
            if (TextureCompanionPath(companions, texture.Filename) is { } companion && !File.Exists(companion))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(companion)!);
                File.Copy(path, companion);
            }
        }

        var meshes = new Dictionary<string, ExtractedMesh>(StringComparer.OrdinalIgnoreCase);
        foreach (var mesh in analysis.RuntimeMeshes ?? [])
        {
            token.ThrowIfCancellationRequested();
            if (mesh.TriangleIndices is not { Length: >= 3 } || mesh.Vertices.Length < 9)
                continue;
            var name = AssetNameResolver.ResolveMeshName(mesh, meshes.Count, analysis.SceneGraphMap, null);
            var filename = $"{mesh.SourceOffset:X8}_{name}.glb";
            var path = Path.Combine(recovered, MeshFolder, filename);
            MeshGlbExporter.Export(mesh, path, name);
            if (mesh.VertexDataFileOffset > 0) RememberOffset(path, mesh.VertexDataFileOffset);
            meshes.Add(filename, mesh);
        }
        return meshes;

        void RememberPath(string? authored, string destination)
        {
            if (recordPaths is null || string.IsNullOrWhiteSpace(authored)) return;
            var parts = authored.Replace('\\', '/').Split('/');
            var first = Array.FindIndex(parts, part => part.ToLowerInvariant() is
                "textures" or "meshes" or "sound" or "music" or "video" or "menus" or "interface");
            if (first < 0 || first == parts.Length - 1 || parts[first..].Any(part => part is "" or "." or "..")) return;
            var path = string.Join("/", parts, first, parts.Length - first);
            var mounted = DumpAssetFileSystem.RecoveredFolder + "/" + Path.GetRelativePath(recovered, destination).Replace('\\', '/');
            // Recovered occurrences have no load order to break a tie. Their explicit mounted paths still resolve.
            if (!recordPaths.TryAdd(path, mounted) && !VfsPath.Comparer.Equals(recordPaths[path], mounted))
                recordPaths[path] = null;
        }

        void RememberOffset(string path, long offset)
        {
            if (offset < 0 || offset >= file.Length) return;
            var relative = Path.GetRelativePath(recovered, path);
            offsets[VfsPath.Normalize(Path.Combine(DumpAssetFileSystem.RecoveredFolder, relative))] = offset;
        }
    }

    // Only a named, Data-relative texture can satisfy a material. A bare basename is ambiguous.
    internal static string? TextureCompanionPath(string root, string? embedded)
    {
        if (string.IsNullOrWhiteSpace(embedded)) return null;
        var parts = embedded.Replace('\\', '/').Split('/');
        var index = Array.FindIndex(parts, s => s.Equals("textures", StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index == parts.Length - 1) return null;
        var relative = parts[index..];
        if (relative.Any(s => string.IsNullOrWhiteSpace(s) || s is "." or ".." ||
                s.TrimEnd(' ', '.') != s || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                s.Contains(':') || IsDeviceName(s)))
            return null;
        var ext = Path.GetExtension(relative[^1]);
        if (!ext.Equals(".dds", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".ddx", StringComparison.OrdinalIgnoreCase))
            return null;
        relative[^1] = Path.ChangeExtension(relative[^1], ".dds");
        return Path.Combine(root, Path.Combine(relative));
    }

    private static bool IsDeviceName(string part)
    {
        var stem = part.Split('.')[0].ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" ||
               (stem.Length == 4 && (stem[..3] is "COM" or "LPT") && char.IsDigit(stem[3]));
    }

    private static void WriteCompanion(string path, byte[] data)
    {
        if (File.Exists(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }
}
