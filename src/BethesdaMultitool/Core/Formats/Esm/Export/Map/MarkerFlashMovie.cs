// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Resolves a retail map symbol's initial display list using only drawing, placement and linkage records.</summary>
internal sealed class MarkerFlashMovie
{
    internal const int MaximumBytes = 8 * 1024 * 1024;
    private readonly Dictionary<int, Tag> definitions = [];
    private readonly Dictionary<string, int> symbols = new(StringComparer.Ordinal);
    private sealed record Tag(int Kind, ReadOnlyMemory<byte> Data);
    private sealed record Placement(int Id, Matrix3x2 Matrix, MarkerColorTransform Color, bool Visible);

    internal static MarkerFlashMovie Read(byte[] file)
    {
        if (file.Length < 8 || file.Length > MaximumBytes) throw new InvalidDataException("Invalid marker movie size.");
        var size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4));
        if (size is < 8 or > MaximumBytes) throw new InvalidDataException("Invalid expanded marker movie size.");
        ReadOnlyMemory<byte> data;
        if (file.AsSpan(0, 3).SequenceEqual("CWS"u8))
        {
            using var input = new MemoryStream(file, 8, file.Length - 8, false);
            using var z = new ZLibStream(input, CompressionMode.Decompress);
            var body = new byte[size - 8];
            z.ReadExactly(body);
            if (z.ReadByte() >= 0) throw new InvalidDataException("Marker movie exceeds its declared length.");
            data = body;
        }
        else if (file.AsSpan(0, 3).SequenceEqual("FWS"u8) && file.Length == size) data = file.AsMemory(8);
        else throw new InvalidDataException("Unsupported marker movie header.");

        var reader = new MarkerFlashBits(data);
        reader.SkipRectangle();
        reader.Take(4);
        var movie = new MarkerFlashMovie();
        foreach (var tag in Tags(reader))
        {
            var item = new MarkerFlashBits(tag.Data);
            if (tag.Kind is 2 or 22 or 32 or 83 or 39)
            {
                if (!movie.definitions.TryAdd(item.Word(), tag))
                    throw new InvalidDataException("Duplicate marker character ID.");
            }
            else if (tag.Kind is 56 or 76)
            {
                var count = item.Word();
                for (var index = 0; index < count; index++)
                {
                    var id = item.Word();
                    var name = item.Name();
                    if (!movie.symbols.TryAdd(name, id) && movie.symbols[name] != id)
                        throw new InvalidDataException("Ambiguous marker symbol.");
                }
            }
        }
        return movie;
    }

    internal byte[]? Render(string name, float halfSpan) => Prepare(name)?.ToPng(halfSpan);
    internal float RegisteredHalfSpan(string name) => Prepare(name)?.RegisteredHalfSpan() ?? 0f;

    private MarkerFlashDrawing? Prepare(string name)
    {
        if (!symbols.TryGetValue(name, out var id)) return null;
        var picture = new MarkerFlashDrawing();
        var visits = 0;
        Paint(id, Matrix3x2.Identity, MarkerColorTransform.Identity, 0);
        return picture;

        void Paint(int character, Matrix3x2 matrix, MarkerColorTransform color, int depth)
        {
            if (++visits > 256 || depth > 16 || !definitions.TryGetValue(character, out var tag))
                throw new InvalidDataException("Unsupported or recursive marker artwork.");
            var bits = new MarkerFlashBits(tag.Data);
            bits.Word();
            if (tag.Kind != 39)
            {
                MarkerFlashShape.Paint(bits, tag.Kind, matrix, color, picture);
                return;
            }

            bits.Word(); // frame count
            var children = new SortedDictionary<int, Placement>();
            foreach (var op in Tags(bits))
            {
                if (op.Kind == 1) break; // first displayed frame: FO4 labels this Discovered, Skyrim labels it up
                var place = new MarkerFlashBits(op.Data);
                if (op.Kind == 28) { children.Remove(place.Word()); continue; }
                if (op.Kind is 12 or 43 or 45 or 59) continue; // actions, labels and sound do not draw
                if (op.Kind is not (26 or 70)) throw new InvalidDataException("Unsupported marker timeline operation.");
                var flags = place.Byte();
                var extra = op.Kind == 70 ? place.Byte() : 0;
                if ((flags & 0xc0) != 0 || (extra & ~0x20) != 0)
                    throw new InvalidDataException("Unsupported marker mask or effect.");
                var layer = place.Word();
                var previous = (flags & 1) != 0 ? children.GetValueOrDefault(layer) : null;
                var child = (flags & 2) != 0 ? place.Word() : previous?.Id ?? throw new InvalidDataException("Missing marker character.");
                var transform = (flags & 4) != 0 ? place.Matrix() : previous?.Matrix ?? Matrix3x2.Identity;
                var tint = (flags & 8) != 0 ? place.ColorTransform() : previous?.Color ?? MarkerColorTransform.Identity;
                if ((flags & 16) != 0) place.Word();
                var instance = (flags & 32) != 0 ? place.Name() : null;
                var visible = (extra & 0x20) != 0 ? place.Byte() != 0 : previous?.Visible ?? true;
                children[layer] = new(child, transform, tint, visible && instance != "HitAreaClip");
            }
            foreach (var child in children.Values)
                if (child.Visible) Paint(child.Id, child.Matrix * matrix, child.Color.Then(color), depth + 1);
        }
    }

    private static IEnumerable<Tag> Tags(MarkerFlashBits reader)
    {
        for (var count = 0; count < 65_536; count++)
        {
            var header = reader.Word();
            var kind = header >> 6;
            var length = header & 63;
            var body = reader.Take(length == 63 ? reader.Dword() : length);
            if (kind == 0) yield break;
            yield return new Tag(kind, body);
        }
        throw new InvalidDataException("Too many marker movie tags.");
    }
}
