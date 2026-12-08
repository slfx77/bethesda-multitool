using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;
using System.Text;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using ImageMagick;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Writes the image outputs of an extraction: bitmap frames and sprite sheets, and textures with their mip levels and atlas.</summary>
internal static class AssetExtractionImages
{
    internal static async Task WriteImagesAsync(AssetBrowseSession session, AssetNode node, AssetExtractionOptions options,
        byte[] data, string temp, string output, string stem, IEnumerable<IGameFileSystem> companionSources, CancellationToken token)
    {
        if (AssetExtractionOptions.Category(node) == ExtractionCategory.Texture)
        {
            await WriteTextureAsync(data, options, temp, output, stem, token);
            return;
        }

        if (node.Name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) &&
            (data.AsSpan().StartsWith("GIF89a"u8) || data.AsSpan().StartsWith("GIF87a"u8)))
        {
            using var images = new MagickImageCollection();
            images.Read(data, new MagickReadSettings { Format = MagickFormat.Gif });
            if (images.Count > 1) images.Coalesce();
            var frames = new List<AssetImageFrame>(images.Count);
            foreach (var image in images)
            {
                token.ThrowIfCancellationRequested();
                if (!image.HasAlpha) image.Alpha(AlphaAction.Opaque);
                using var pixels = image.GetPixels();
                frames.Add(new(node.Name, checked((int)image.Width), checked((int)image.Height),
                    pixels.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidDataException("Empty bitmap.")));
            }
            WriteBitmap(frames, stem);
            return;
        }
        var decoded = AssetImageDecoding.TryDecode(session, node, options.Palette, options.AllPalettes, token,
            capturedBytes: data, companionSources: companionSources);
        if (decoded is not { Frames.Count: > 0 })
            throw new InvalidDataException("The game image decoder could not read this bitmap.");

        void WriteBitmap(IReadOnlyList<AssetImageFrame> frames, string label)
        {
            if (frames.Count == 0) throw new InvalidDataException("The bitmap contains no frames.");
            if (options.SpriteSheet && frames.Count > 1)
            {
                var layout = SpriteSheetLayout.ForViewport(frames.Select(f => (f.Width, f.Height)).ToArray(), 1024, 1024, 0)
                    ?? throw new InvalidDataException("The sprite sheet exceeds the image size limit.");
                var pixels = SpriteSheetComposer.Compose(layout, frames.Select(f => (f.Width, f.Height, f.Rgba)).ToArray());
                WriteFrame(new(label, layout.Width, layout.Height, pixels), Path.Combine(output, label + "_sheet." + options.Bitmap));
                return;
            }
            for (var i = 0; i < frames.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var suffix = frames.Count == 1 ? "" : $"_frame{i:D3}";
                WriteFrame(frames[i], Path.Combine(output, label + suffix + "." + options.Bitmap));
            }
        }
        // All applicable palettes writes only the palettes the game draws this picture with (owner, December 7): a
        // province map once per province palette the source has, any other picture once, as the automatic choice
        // draws it. BARREL.IMG used to come out in all 23 screen palettes, only PAL.COL's in its own colors.
        var gameSet = ArenaPaletteRouting.GetGamePaletteSet(node.Name);
        var gamePalettes = options.AllPalettes && decoded.PaletteChoices is { Count: > 0 } choices
            ? choices.Where(palette => gameSet.Contains(Path.GetFileName(palette.Replace('\\', '/')),
                StringComparer.OrdinalIgnoreCase)).ToArray()
            : [];
        if (gamePalettes.Length > 1)
        {
            // Palettes in different game directories may share a basename. Keep distinct outputs for each.
            var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var palette in gamePalettes)
            {
                var variant = AssetImageDecoding.TryDecode(session, node, palette, cancellationToken: token,
                    capturedBytes: data, companionSources: companionSources);
                if (variant is not { Frames.Count: > 0 }) throw new InvalidDataException("Could not apply " + palette);
                var name = stem + "_" + Path.GetFileNameWithoutExtension(palette.Replace('\\', '/'));
                var label = name;
                for (var i = 2; !labels.Add(label); i++) label = $"{name}_{i}";
                WriteBitmap(variant.Frames, label);
            }
        }
        else WriteBitmap(decoded.Frames, stem);
    }

    private static async Task WriteTextureAsync(byte[] data, AssetExtractionOptions options, string temp,
        string output, string stem, CancellationToken token)
    {
        var format = options.Texture!;
        var main = Path.Combine(output, stem + "." + format);
        byte[] dds;
        var nativeAtlas = Path.Combine(temp, "source_atlas.dds");
        if (AssetTextureDecoding.IsDds(data)) dds = data;
        else if (AssetTextureDecoding.IsOblivionXboxContainer(data))
        {
            if (!OblivionXboxTextureContainer.TryRebuild(data, OblivionXboxTextureMember.First, out dds!, out var reason))
                throw new InvalidDataException(reason);
        }
        else
        {
            var input = Path.Combine(temp, "source.ddx");
            var converted = Path.Combine(temp, "source.dds");
            await File.WriteAllBytesAsync(input, data, token);
            new DdxConverter(saveAtlas: options.Atlas).WriteConvertedFile(input, converted);
            dds = await File.ReadAllBytesAsync(converted, token);
            if (NifDdxHeader.TryRead(data, out var header, out _))
                dds = NifDdsMipTrim.Trim(dds, header.DeclaredMipCount).Bytes;
        }
        if (dds.Length < 128) throw new InvalidDataException("The DDS header is incomplete.");
        if (format == "dds")
        {
            await File.WriteAllBytesAsync(main, dds, token);
            if (options.SeparateMips && BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(28)) > 1)
                await SaveDdsLevelsAsync(dds, output, stem, token);
            if (!options.Atlas) return;
        }
        var allLevels = options.SeparateMips || options.Atlas && !File.Exists(nativeAtlas);
        // BMT's texture renderer consumes tightly packed rows. The DDS reader also knows explicit row pitches.
        var decoded = HasPaddedRows(dds, token) ? null : DdsTextureDecoder.Decode(dds, null, baseLevelOnly: !allLevels);
        IReadOnlyList<AssetImageFrame> levels;
        if (decoded is not null)
            levels = decoded.MipLevels.Select(l => new AssetImageFrame(stem, l.Width, l.Height, l.Pixels)).ToArray();
        else
        {
            // Shared can decode large DDS surfaces beyond the preview decoder's display limits, one level at a time.
            var info = DdsImageDecoder.Inspect(dds, token);
            var count = allLevels ? checked((int)Math.Max(1u, info.DeclaredMipCount)) : 1;
            var images = new List<AssetImageFrame>(count);
            using var stream = new MemoryStream(dds, writable: false);
            for (var i = 0; i < count; i++)
            {
                stream.Position = 0;
                var image = count == 1 ? DdsImageDecoder.Decode(stream, cancellationToken: token)
                    : DdsImageDecoder.DecodeLevel(stream, i, cancellationToken: token);
                images.Add(new(stem, image.Width, image.Height, image.Pixels.ToArray()));
            }
            levels = images;
        }
        if (format == "png") WriteFrame(levels[0], main);
        if (format == "png" && options.SeparateMips && levels.Count > 1)
            for (var i = 0; i < levels.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                WriteFrame(levels[i], Path.Combine(output, $"{stem}_mip{i:D2}.{format}"));
            }
        if (!options.Atlas) return;
        var atlasPath = Path.Combine(output, stem + "_atlas." + format);
        if (File.Exists(nativeAtlas))
        {
            if (format == "dds") File.Copy(nativeAtlas, atlasPath);
            else
            {
                var atlas = DdsTextureDecoder.Decode(await File.ReadAllBytesAsync(nativeAtlas, token))
                    ?? throw new InvalidDataException("Could not decode the packed texture atlas.");
                WriteFrame(new(stem, atlas.Width, atlas.Height, atlas.Pixels), atlasPath);
            }
        }
        else if (levels.Count > 1)
        {
            // Linear DDS stores separate surfaces. Lay every stored level out at its native dimensions.
            var width = checked(levels[0].Width + levels[1].Width);
            var height = Math.Max(levels[0].Height, levels.Skip(1).Sum(f => f.Height));
            var pixels = new byte[checked(width * height * 4)];
            var y = 0;
            for (var i = 0; i < levels.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var f = levels[i];
                var x = i == 0 ? 0 : levels[0].Width;
                for (var row = 0; row < f.Height; row++)
                    f.Rgba.AsSpan(row * f.Width * 4, f.Width * 4).CopyTo(pixels.AsSpan(((y + row) * width + x) * 4));
                if (i > 0) y += f.Height;
            }
            WriteFrame(new(stem, width, height, pixels), atlasPath);
        }
    }

    private static bool HasPaddedRows(byte[] dds, CancellationToken token)
    {
        if ((BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(8)) & 8) == 0) return false;
        try
        {
            var header = DdsImageDecoder.InspectHeader(dds, token);
            return header.Compression == "none" && header.RowPitch != (long)header.Width * header.BitsPerPixel / 8;
        }
        catch (NotSupportedException)
        {
            // Cubemaps, signed formats and volumes can still use the application decoder for their first surface.
            return false;
        }
    }

    /// <summary>Copies the exact encoded level, including its original channel masks, compression and row pitch.</summary>
    private static async Task SaveDdsLevelsAsync(byte[] dds, string output, string stem, CancellationToken token)
    {
        using var input = new MemoryStream(dds, writable: false);
        var chain = DdsFormatFacts.TryRead(dds, out var facts) && facts.Name == "BC5_SNORM"
            ? DdsImageDecoder.InspectBc5SnormMipChain(input, token)
            : DdsImageDecoder.InspectMipChain(input, token);
        var levels = chain.Levels;
        var header = dds[..checked((int)levels[0].EncodedOffset)];
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8)) & ~0x20000u;
        var caps = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(108)) & ~0x400008u;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(108), caps);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), 1);
        foreach (var level in levels)
        {
            token.ThrowIfCancellationRequested();
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)level.Height);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)level.Width);
            var pitchOrSize = (flags & 0x80000) != 0 ? level.EncodedLength : (flags & 8) != 0 ? level.RowPitch : 0;
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), checked((uint)pitchOrSize));
            await using var file = File.Create(Path.Combine(output, $"{stem}_mip{level.Level:D2}.dds"));
            await file.WriteAsync(header, token);
            await file.WriteAsync(dds.AsMemory(checked((int)level.EncodedOffset), checked((int)level.EncodedLength)), token);
        }
    }

    private static void WriteFrame(AssetImageFrame frame, string path)
    {
        using var stream = File.Create(path);
        if (Path.GetExtension(path) == ".png")
        {
            PngWriter.WriteRgba(frame.Rgba, frame.Width, frame.Height, stream);
            return;
        }
        using var header = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        header.Write("DDS "u8);
        foreach (var word in new uint[] {124, 0x100F, (uint)frame.Height, (uint)frame.Width,
            (uint)frame.Width * 4, 0, 0}) header.Write(word);
        header.Write(new byte[44]);
        foreach (var word in new uint[] {32, 0x41, 0, 32, 0xff, 0xff00, 0xff0000, 0xff000000,
            0x1000, 0, 0, 0, 0}) header.Write(word);
        stream.Write(frame.Rgba);
    }
}
