using System.Text;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Tests.Core.Formats.InstallShield;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>A tiny original-layout cabinet containing independently authored named TES3 archives.</summary>
internal sealed class MorrowindInstallerFixture : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "morrowind-installer-" + Guid.NewGuid().ToString("N"));

    internal string Write(params (string Path, byte[] Bytes)[] entries) => Write(0x0100600C, entries);

    internal string Write(uint version, params (string Path, byte[] Bytes)[] entries)
    {
        var fixture = new InstallShieldSetFixture { Version = version };
        fixture.Groups.Add(("Game", "<TARGETDIR>", 0, entries.Length - 1));
        using var payload = new MemoryStream();
        foreach (var (path, bytes) in entries)
        {
            var separator = path.LastIndexOf('/');
            var directory = separator < 0 ? "" : path[..separator].Replace('/', '\\');
            var index = fixture.Directories.IndexOf(directory);
            if (index < 0)
            {
                index = fixture.Directories.Count;
                fixture.Directories.Add(directory);
            }
            var chunks = new List<byte[]>();
            for (var start = 0; start < bytes.Length; start += InstallShieldSet.ChunkSize)
            {
                chunks.Add(InstallShieldSetFixture.CompressedChunk(bytes.AsSpan(start,
                    Math.Min(InstallShieldSet.ChunkSize, bytes.Length - start))));
            }
            var compressed = InstallShieldSetFixture.Chunked(chunks.ToArray());
            fixture.Files.Add(new FixtureFile(path[(separator + 1)..], index, 4, bytes.Length,
                compressed.Length, 0x200 + payload.Position, 1, InstallShieldSetFixture.Md5Of(bytes)));
            payload.Write(compressed);
        }
        var first = fixture.Files[0];
        var last = fixture.Files[^1];
        fixture.Volumes.Add(new FixtureVolume(payload.ToArray(), 0, entries.Length - 1,
            first.Offset, first.Expanded, first.Compressed, last.Offset, last.Expanded, last.Compressed));
        return fixture.Write(_directory);
    }

    internal static byte[] Archive(params (string Path, byte[] Bytes)[] entries)
    {
        var names = entries.Select(entry => Encoding.ASCII.GetBytes(entry.Path + '\0')).ToArray();
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        writer.Write(0x100u);
        writer.Write((uint)((12 * entries.Length) + names.Sum(name => name.Length)));
        writer.Write((uint)entries.Length);
        var offset = 0u;
        foreach (var entry in entries)
        {
            writer.Write((uint)entry.Bytes.Length);
            writer.Write(offset);
            offset += (uint)entry.Bytes.Length;
        }
        offset = 0;
        foreach (var name in names)
        {
            writer.Write(offset);
            offset += (uint)name.Length;
        }
        foreach (var name in names) { writer.Write(name); }
        foreach (var _ in entries) { writer.Write(0ul); }
        foreach (var entry in entries) { writer.Write(entry.Bytes); }
        return output.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
