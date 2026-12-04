using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Resolves the six-character hardware material names against mesh-local TEXBSI sets.</summary>
internal static class Redguard3dfxPreviewTextures
{
    /// <summary>Prepares the first texture frame for each named material used by the selected mesh.</summary>
    internal static Func<int, int, XnGineViewerTexture?> Resolve(AssetBrowseSession session, AssetNode node,
        XnGineTriangleMesh mesh, Dictionary<string, DecodedTexture> generated, List<string> notes,
        CancellationToken cancellationToken)
    {
        var source = node.Source.Length != 0 ? node.Source : session.FileSystem.TryStat(node.VirtualPath)?.Source;
        var archive = source is not null && source.EndsWith(".ROB", StringComparison.OrdinalIgnoreCase) &&
                      File.Exists(source) ? source : null;
        using var adjacent = OpenArchiveDirectory(archive);
        IGameFileSystem files = adjacent is null ? session.FileSystem : adjacent;
        var folder = adjacent is null ? EnginePath.DirectoryName(node.VirtualPath) : string.Empty;
        var materials = mesh.SubMeshes.Select(part => (part.TextureArchive, part.TextureRecord)).Distinct().ToArray();
        var needsPalette = materials.Any(pair => pair.TextureArchive >= 0 ||
            (pair.TextureArchive == Redguard3dfxMeshReader.FlatMaterialArchive &&
             (unchecked((uint)pair.TextureRecord) & 0xffff0000u) != 0xffff0000u));
        Palette? palette = null;
        var startup = false;
        if (needsPalette)
            (palette, startup) = SelectPalette(archive, ReadSibling, notes);
        int placeholderTexels = 0;
        int placeholderIndices = 0;
        if (startup && palette is not null)
        {
            // Rows 1..15 of the shipped startup bank are magenta. Count only rows that actually contain that color.
            for (var index = 1; index <= 15; index++)
                if (palette.GetEntry(index) is (255, 0, 255, _))
                    placeholderIndices |= 1 << index;
        }

        var lookup = new Dictionary<(int, int), XnGineViewerTexture>();
        // RGFX draws P8 from the uploaded hardware palette, including images that contain a CMAP.
        if (palette is not null)
        {
            long remainingPixels = ClassicModelCompanions.CompanionAllowanceBytes / 4;
            foreach (var group in materials.Where(pair => pair.TextureArchive >= 0).GroupBy(pair => pair.TextureArchive))
            {
                cancellationToken.ThrowIfCancellationRequested();
                int archiveNumber = group.Key;
                var setName = string.Create(CultureInfo.InvariantCulture, $"TEXBSI.{archiveNumber:D3}");
                var bytes = ReadSibling(setName, ClassicModelCompanions.CompanionAllowanceBytes);
                if (bytes is null)
                    continue;

                // Some sets reorder or omit images. D02001, for example, is at ordinal zero in the demo's TEXBSI.302.
                var records = group.ToDictionary(pair => string.Create(CultureInfo.InvariantCulture,
                    $"{(char)('A' + archiveNumber / 100)}{archiveNumber % 100:D2}{pair.TextureRecord:D3}"),
                    pair => pair.TextureRecord, StringComparer.OrdinalIgnoreCase);
                var names = records.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var set = RedguardTexBsiFile.ReadPreviewFrames(bytes, setName, names, remainingPixels,
                        cancellationToken);
                    foreach (var image in set.Images)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (image.Width == 0 || image.Height == 0)
                            continue;

                        int record = records[image.Name];
                        var key = (archiveNumber, record);
                        if (lookup.ContainsKey(key))
                            continue;

                        var path = "redguard/fxart/" + image.Name.ToUpperInvariant();
                        var frame = image.Frames[0];
                        if (placeholderIndices != 0)
                            foreach (byte index in frame.Indices)
                                if (index is >= 1 and <= 15 && (placeholderIndices & (1 << index)) != 0)
                                    placeholderTexels++;
                        var decoded = frame.ToDecodedTexture(palette);
                        generated.Add(path, decoded);
                        lookup.Add(key, new XnGineViewerTexture(path, decoded.Width, decoded.Height));
                        remainingPixels -= (long)decoded.Width * decoded.Height;
                    }
                }
                catch (Exception error) when (error is InvalidDataException or NotSupportedException)
                {
                    notes.Add($"Could not decode {setName}: {error.Message}");
                }
            }
        }

        if (placeholderTexels > 0)
            notes.Add($"{placeholderTexels} decoded TEXBSI texel(s) use magenta placeholder entries 1 to 15 in the startup palette.");

        if (lookup.Count > 0)
        {
            notes.Add("TEXBSI frame zero is shown opaque. RGFX can enable chroma-key transparency for individual draws.");
            if (generated.Values.Any(image => !BitOperations.IsPow2(image.Width) || !BitOperations.IsPow2(image.Height)))
                notes.Add("Non-power-of-two textures use logical image bounds here. RGFX includes zero-filled padding in its upload.");
        }

        foreach (var material in materials.Where(pair => pair.TextureArchive == Redguard3dfxMeshReader.FlatMaterialArchive))
        {
            uint key = unchecked((uint)material.TextureRecord);
            byte red, green, blue;
            if ((key & 0xffff0000u) == 0xffff0000u)
            {
                // The forced direct-color branch uses this mask even with indexed rendering selected.
                red = (byte)((key & 0x8f00u) >> 8);
                green = (byte)((key & 0x07c0u) >> 3);
                blue = (byte)((key & 0x003eu) << 2);
            }
            else if (palette is not null)
            {
                // The ordinary RGFX initialization selects indexed mode. The flat-face branch reads the active bank.
                (red, green, blue, _) = palette.GetEntry((int)((key >> 8) & 0xff));
            }
            else
            {
                continue;
            }

            var path = string.Create(CultureInfo.InvariantCulture, $"redguard/fxart/flat/{key:X8}");
            generated.Add(path, DecodedTexture.FromBaseLevel([red, green, blue, 255], 1, 1, false));
            lookup.Add(material, new XnGineViewerTexture(path, 1, 1));
        }

        int unresolved = materials.Length - lookup.Count;
        if (unresolved > 0)
            notes.Add($"{unresolved} of {materials.Length} material(s) have no decoded 3dfx appearance.");

        return (archiveNumber, record) => lookup.GetValueOrDefault((archiveNumber, record));

        byte[]? ReadSibling(string name, long limit)
        {
            var path = folder.Length == 0 ? name : folder + "\\" + name;
            var read = files.TryReadAllBytesBounded(path, limit);
            return read is not null && read.Entry.Source == (adjacent?.Label ?? source) ? read.Data : null;
        }
    }

    private static LooseFileSystem? OpenArchiveDirectory(string? archive) =>
        archive is null ? null : new LooseFileSystem(Path.GetDirectoryName(archive)!);

    private static (Palette? Palette, bool Startup) SelectPalette(string? archive, Func<string, long, byte[]?> readSibling,
        List<string> notes)
    {
        if (archive is not null)
        {
            var archiveName = Path.GetFileName(archive);
            var root = FindRegistryRoot(Path.GetDirectoryName(archive)!);
            if (root is not null)
            {
                using var data = new LooseFileSystem(root);
                // Both shipped registries fit in 20 KiB. This is a metadata read made during each mesh preparation.
                var ini = data.TryReadAllBytesBounded(RedguardWorldIni.FileName, 128 * 1024);
                if (ini is not null)
                {
                    try
                    {
                        var registry = RedguardWorldIni.Parse(Encoding.Latin1.GetString(ini.Data));
                        var stem = Path.GetFileNameWithoutExtension(archive);
                        var worlds = registry.Worlds.Where(world => world.MapPath is { } map &&
                            EnginePath.FileNameWithoutExtension(map).Equals(stem, StringComparison.OrdinalIgnoreCase)).ToArray();
                        var names = worlds.Select(world => EnginePath.FileName(world.PalettePath ?? string.Empty))
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                        if (names is [var name] && name.EndsWith(".COL", StringComparison.OrdinalIgnoreCase) &&
                            !name.Contains(':'))
                        {
                            var bytes = readSibling(name, Palette.ColFileLength);
                            if (DecodeWorldPalette(bytes) is { } selected)
                            {
                                notes.Add($"{archiveName} uses FXART {name} from WORLD.INI world {worlds[0].Index} (world_palette).");
                                return (selected, false);
                            }
                            notes.Add($"WORLD.INI maps {archiveName} to FXART {name}, which is missing or invalid.");
                        }
                        else
                        {
                            notes.Add($"WORLD.INI identifies no unique world palette for {archiveName}.");
                        }
                    }
                    catch (Exception error) when (error is FormatException or OverflowException)
                    {
                        notes.Add($"WORLD.INI cannot be read for {archiveName}.");
                    }
                }
                else
                {
                    notes.Add($"WORLD.INI is unavailable for {archiveName}.");
                }
            }
            else
            {
                notes.Add($"The source of {archiveName} identifies no Redguard data root.");
            }
        }
        const string startupName = "REDGUARD.COL";
        var startupBytes = readSibling(startupName, Palette.ColFileLength);
        if (startupBytes is not { Length: Palette.ColFileLength })
        {
            notes.Add($"No valid FXART {startupName} beside the mesh. Palette-dependent materials have no color.");
            return (null, false);
        }
        notes.Add($"The preview has no resolved world palette and uses the RGFX startup bank {startupName}.");
        return (Palette.FromRgb8(startupBytes.AsSpan(8)), true);
    }

    private static string? FindRegistryRoot(string artDirectory)
    {
        var art = new DirectoryInfo(artDirectory);
        if (!art.Name.Equals(RedguardFxArtDirectory.DirectoryName, StringComparison.OrdinalIgnoreCase) ||
            art.Parent is not { } parent)
            return null;

        string? root = parent.FullName;
        if (parent.Name.Equals(RedguardFxArtDirectory.ArtGroupName, StringComparison.OrdinalIgnoreCase) &&
            parent.Parent is { } groups)
        {
            root = HostPath.TryResolveExisting(groups.FullName, RedguardFxArtDirectory.DataGroupName);
            if (root is null)
                return null;
        }
        // A split group is paired only with the root whose art resolver actually points back here.
        return string.Equals(RedguardFxArtDirectory.Find(root), art.FullName,
            HostPath.HostIgnoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? root : null;
    }

    private static Palette? DecodeWorldPalette(byte[]? bytes)
    {
        if (bytes is not { Length: Palette.ColFileLength or Palette.RgbByteCount })
            return null;
        bool header = bytes.Length == Palette.ColFileLength;
        var source = bytes.AsSpan(header ? 8 : 0);
        var rgb = new byte[Palette.RgbByteCount];
        // OpenWorld loads a six-bit table. The upload forces entry zero to black and expands the other entries.
        for (var channel = 3; channel < rgb.Length; channel++)
            rgb[channel] = header ? (byte)(source[channel] & 0xfc) : unchecked((byte)(source[channel] << 2));
        return Palette.FromRgb8(rgb);
    }
}
