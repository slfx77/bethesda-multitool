using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>Explicit TES3 dependency checks must read the complete declared header or reject it.</summary>
public sealed class EsmLoadOrderTes3HeaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "tes3-header-" + Guid.NewGuid().ToString("N"));

    public EsmLoadOrderTes3HeaderTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void DependenciesBeyondTheFolderProbePrefixAreReadInStoredOrder()
    {
        var path = Write(writer =>
        {
            Subrecord(writer, "JUNK", new byte[8192]);
            Subrecord(writer, "MAST", Encoding.ASCII.GetBytes("Morrowind.esm\0"));
            Subrecord(writer, "DATA", new byte[8]);
            Subrecord(writer, "MAST", Encoding.ASCII.GetBytes("Tribunal.esm\0"));
            Subrecord(writer, "DATA", new byte[8]);
        });

        Assert.Equal<string>(["Morrowind.esm", "Tribunal.esm"], EsmLoadOrderResolver.ReadTes3Masters(path));
    }

    [Fact]
    public void TruncatedDependencyPayloadDoesNotBecomeAnEmptyMasterList()
    {
        var path = Write(writer =>
        {
            writer.Write("MAST"u8);
            writer.Write(100u);
            writer.Write("Mor"u8);
        });

        Assert.Throws<InvalidDataException>(() => EsmLoadOrderResolver.ReadTes3Masters(path));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void TruncatedFinalSubrecordHeaderIsRejected(int trailingBytes)
    {
        var path = Write(writer =>
        {
            Subrecord(writer, "MAST", Encoding.ASCII.GetBytes("Morrowind.esm\0"));
            writer.Write(new byte[trailingBytes]);
        });

        Assert.Throws<InvalidDataException>(() => EsmLoadOrderResolver.ReadTes3Masters(path));
    }

    [Fact]
    public void DeclaredRecordEndPastThePhysicalFileIsRejected()
    {
        var path = Write(writer => Subrecord(writer, "MAST", Encoding.ASCII.GetBytes("Morrowind.esm\0")));
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(stream.Length - 1);
        }

        Assert.Throws<InvalidDataException>(() => EsmLoadOrderResolver.ReadTes3Masters(path));
    }

    private string Write(Action<BinaryWriter> append)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true))
        {
            var header = new byte[300];
            BinaryPrimitives.WriteSingleLittleEndian(header, 1.3f);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 1);
            Subrecord(writer, "HEDR", header);
            append(writer);
        }
        var bytes = new byte[checked(16 + (int)body.Length)];
        "TES3"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), checked((uint)body.Length));
        body.GetBuffer().AsSpan(0, checked((int)body.Length)).CopyTo(bytes.AsSpan(16));
        var path = Path.Combine(_directory, "fixture.esm");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static void Subrecord(BinaryWriter writer, string signature, byte[] bytes)
    {
        writer.Write(Encoding.ASCII.GetBytes(signature));
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
