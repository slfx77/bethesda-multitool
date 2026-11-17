using System.Text;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     Writes tiny synthetic installs into a test's own temporary folder: programs that are only their format magic,
///     masters that are only the plugin header <see cref="GameDetector" /> reads (as <c>GameDetectorTests</c> builds
///     them), and one byte per classic install marker. No game data is copied.
/// </summary>
internal static class FakeInstall
{
    /// <summary>Writes 64 bytes starting with the format's magic at <paramref name="relativePath" />.</summary>
    /// <param name="root">The folder.</param>
    /// <param name="relativePath">The program's path, <c>\</c>-separated.</param>
    /// <param name="format">The format whose magic starts the file.</param>
    /// <returns>The program's full path.</returns>
    internal static string Program(string root, string relativePath, ExecutableFormat format)
    {
        var bytes = new byte[64];
        Magic(format).CopyTo(bytes, 0);
        return Write(root, relativePath, bytes);
    }

    /// <summary>
    ///     Writes the plugin header of <paramref name="game" /> at <paramref name="relativePath" />: TES3 (16 bytes);
    ///     Oblivion's 20-byte header with HEDR 0.8; the 24-byte header with HEDR 0.94 (Fallout 3), 1.34 (New Vegas),
    ///     1.7 (Skyrim), 0.95 (Fallout 4), 68.0 (Fallout 76) or 0.96 (Starfield).
    /// </summary>
    /// <param name="root">The folder.</param>
    /// <param name="relativePath">The master's path, <c>\</c>-separated; its name takes part in detection.</param>
    /// <param name="game">The game whose header is written.</param>
    /// <returns>The master's full path.</returns>
    internal static string Master(string root, string relativePath, BethesdaGame game)
    {
        var bytes = game switch
        {
            BethesdaGame.Morrowind => Tes3Header(),
            BethesdaGame.Oblivion => OblivionHeader(),
            BethesdaGame.Fallout3 => Tes4Header24(0.94f),
            BethesdaGame.FalloutNewVegas => Tes4Header24(1.34f),
            BethesdaGame.Skyrim => Tes4Header24(1.7f),
            BethesdaGame.Fallout4 => Tes4Header24(0.95f),
            BethesdaGame.Fallout76 => Tes4Header24(68.0f),
            BethesdaGame.Starfield => Tes4Header24(0.96f),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Not a plugin game.")
        };
        return Write(root, relativePath, bytes);
    }

    /// <summary>Writes one byte per install marker of the classic game (the first alternative of each).</summary>
    /// <param name="root">The install's data root.</param>
    /// <param name="game">The classic game.</param>
    /// <returns><paramref name="root" />.</returns>
    internal static string ClassicMarkers(string root, BethesdaGame game)
    {
        foreach (var marker in GameProfiles.For(game).InstallMarkers)
        {
            Write(root, marker.Split('|')[0], [0x01]);
        }

        return root;
    }

    /// <summary>The host path of an engine-relative path under <paramref name="root" />.</summary>
    internal static string PathOf(string root, string relativePath)
    {
        return Path.Combine(root, relativePath.Replace('\\', Path.DirectorySeparatorChar));
    }

    private static string Write(string root, string relativePath, byte[] bytes)
    {
        var path = PathOf(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Magic(ExecutableFormat format)
    {
        return format switch
        {
            ExecutableFormat.Mz => "MZ"u8.ToArray(),
            ExecutableFormat.Xbe => "XBEH"u8.ToArray(),
            ExecutableFormat.Xex => "XEX2"u8.ToArray(),
            ExecutableFormat.Ps3Self => [0x53, 0x43, 0x45, 0x00],
            ExecutableFormat.Elf => [0x7F, 0x45, 0x4C, 0x46],
            ExecutableFormat.SymbianApp => [0x79, 0x00, 0x00, 0x10],
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "No magic.")
        };
    }

    private static byte[] Tes3Header()
    {
        var data = new byte[16];
        "TES3"u8.CopyTo(data);
        return data;
    }

    /// <summary>A little-endian TES4 24-byte header whose HEDR carries <paramref name="version" />.</summary>
    private static byte[] Tes4Header24(float version)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write("TES4"u8.ToArray());
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write("HEDR"u8.ToArray());
        writer.Write((ushort)12);
        writer.Write(version);
        writer.Write(0u);
        writer.Write(0u);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Oblivion's 20-byte record header with HEDR at offset 20 and version 0.8.</summary>
    private static byte[] OblivionHeader()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write("TES4"u8.ToArray());
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write("HEDR"u8.ToArray());
        writer.Write((ushort)12);
        writer.Write(0.8f);
        writer.Write(0u);
        writer.Write(0u);
        writer.Flush();
        return stream.ToArray();
    }
}
