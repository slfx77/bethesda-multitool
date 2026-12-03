using System.Buffers.Binary;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

internal static class DaggerfallCreatureFixture
{
    internal static string WriteDemoRat(string installRoot)
    {
        var data = WriteRat(installRoot);
        File.Delete(Path.Combine(data, "MAPS.BSA"));
        File.Delete(Path.Combine(data, "ART_PAL.COL"));
        File.WriteAllBytes(Path.Combine(installRoot, "FALL.EXE"), "MZ"u8.ToArray());
        File.WriteAllBytes(Path.Combine(data, "TEXT.RSC"), []);
        var palette = new byte[Palette.RgbByteCount];
        palette[3] = 5;
        palette[4] = 17;
        palette[5] = 63;
        File.WriteAllBytes(Path.Combine(data, "pAl.RaW"), palette);
        return data;
    }

    internal static string WriteRat(string installRoot)
    {
        var data = Directory.CreateDirectory(Path.Combine(installRoot, "ARENA2")).FullName;
        File.WriteAllBytes(Path.Combine(data, "MAPS.BSA"),
            DaggerfallMapsFixture.Archive(new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>()));
        var quad = XnGineMeshFixture.Quad();
        File.WriteAllBytes(Path.Combine(data, "ARCH3D.BSA"),
            [1, 0, 0, 2, .. quad, .. BitConverter.GetBytes(5000u), .. BitConverter.GetBytes(quad.Length)]);
        // One record, one uncompressed row. Index 0 is transparent; index 1 is the source palette's blue.
        const int descriptor = 26 + 20;
        const int pixels = descriptor + 28;
        var texture = new byte[pixels + 2];
        BinaryPrimitives.WriteInt16LittleEndian(texture, 1);
        "   Rat"u8.CopyTo(texture.AsSpan(2));
        BinaryPrimitives.WriteInt32LittleEndian(texture.AsSpan(28), descriptor);
        BinaryPrimitives.WriteInt16LittleEndian(texture.AsSpan(descriptor + 4), 2);
        BinaryPrimitives.WriteInt16LittleEndian(texture.AsSpan(descriptor + 6), 1);
        BinaryPrimitives.WriteInt32LittleEndian(texture.AsSpan(descriptor + 10), 2);
        BinaryPrimitives.WriteInt32LittleEndian(texture.AsSpan(descriptor + 14), 28);
        BinaryPrimitives.WriteInt16LittleEndian(texture.AsSpan(descriptor + 20), 1);
        texture[pixels + 1] = 1;
        File.WriteAllBytes(Path.Combine(data, "TEXTURE.255"), texture);

        var palette = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteInt32LittleEndian(palette, palette.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(palette.AsSpan(4), 0xB123);
        palette[11] = 42;
        palette[12] = 161;
        palette[13] = 220;
        File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), palette);
        return data;
    }
}
