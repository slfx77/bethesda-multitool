using System.Buffers.Binary;
using BethesdaMultitool.Core.Media.Music;
using Xunit;
using static BethesdaMultitool.Tests.Core.Media.Music.HmiOpl2DriverFixture;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     <see cref="HmiDriverImage" /> on made-up containers: the HMIMDRV.386 walk (a 0x2C-byte header, then entries of a
///     0x30-byte header with the image size at +0x24 and the device id at +0x28, tiling the file), the allowlist and
///     the image reads the driver model makes, past a table but never past the image. The installed file's identity
///     and walk are pinned in HmiOpl2DriverRetailTests.
/// </summary>
public sealed class HmiDriverImageTests
{
    [Fact]
    public void ExtractImage_FindsTheA002EntryAmongOthers()
    {
        var image = ImageBytes();
        var container = Container((0xA009, new byte[16]), (0xA002, image), (0xA000, new byte[8]));
        Assert.Equal(image, HmiDriverImage.ExtractImage(container, HmiDriverImage.FmDeviceId));

        // near miss: reading the first entry's image (fmmidi.com is first in the shipped file, not in this one)
        Assert.NotEqual(16, HmiDriverImage.ExtractImage(container, HmiDriverImage.FmDeviceId).Length);
    }

    [Fact]
    public void ExtractImage_RefusesAContainerThatDoesNotTileOrLacksTheEntry()
    {
        var image = ImageBytes();
        var trailing = Container((0xA002, image)).Concat(new byte[1]).ToArray();
        Assert.Contains("not at the file's end",
            Assert.Throws<InvalidDataException>(() => HmiDriverImage.ExtractImage(trailing, 0xA002)).Message,
            StringComparison.Ordinal);

        var overrun = Container((0xA002, image));
        BinaryPrimitives.WriteUInt32LittleEndian(overrun.AsSpan(0x2C + 0x24), (uint)image.Length + 1);
        Assert.Contains("past the file's end",
            Assert.Throws<InvalidDataException>(() => HmiDriverImage.ExtractImage(overrun, 0xA002)).Message,
            StringComparison.Ordinal);

        var missing = Container((0xA009, image));
        Assert.Contains("no entry for device 0xA002",
            Assert.Throws<InvalidDataException>(() => HmiDriverImage.ExtractImage(missing, 0xA002)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FromInstallFile_RefusesAContainerOffTheAllowlist()
    {
        var refusal = Assert.Throws<NotSupportedException>(
            () => HmiDriverImage.FromInstallFile(Container((0xA002, ImageBytes()))));
        Assert.Contains(HmiDriverImage.InstallSha256, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("unknown driver build", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_PastATableReadTheBytesThatFollow_PastTheImageAreRefused()
    {
        var image = Image();
        Assert.Equal(0x318C, image.Length);

        // F[n] for key 0 (n = -12 as a uint32) wraps to 0x2F4C - 48 = 0x2F1C: inside the image, before the table
        var wrapped = unchecked(HmiDriverImage.FrequencyTable + 4u * unchecked((uint)(0 - 12)));
        Assert.Equal(0x2F1Cu, wrapped);
        Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(ImageBytes().AsSpan(0x2F1C)), image.ReadUInt32(wrapped));

        // the volume table's index 64 reads the zero after it; the last u32 in the image reads, one byte further fails
        Assert.Equal(0, image.ReadByte(HmiDriverImage.VolumeTable + 64));
        Assert.Equal(0u, image.ReadUInt32(0x318C - 4));
        Assert.Throws<NotSupportedException>(() => image.ReadUInt32(0x318C - 3));
        Assert.Throws<NotSupportedException>(() => image.ReadByte(0x318C));
        Assert.Throws<InvalidDataException>(() => HmiDriverImage.FromImage(new byte[HmiDriverImage.MinimumLength - 1]));
    }

    // a container of a 0x2C-byte header and entries (0x30-byte header: size at +0x24, device at +0x28; then the image)
    private static byte[] Container(params (uint Device, byte[] Image)[] entries)
    {
        var bytes = new List<byte>(new byte[0x2C]);
        foreach (var (device, image) in entries)
        {
            var header = new byte[0x30];
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x24), (uint)image.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x28), device);
            bytes.AddRange(header);
            bytes.AddRange(image);
        }

        return bytes.ToArray();
    }
}
