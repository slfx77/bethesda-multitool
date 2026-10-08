using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Tests.Core.Formats.Tactics;

namespace BethesdaMultitool.Tests.Core.Worlds.Tactics;

/// <summary>
///     A synthetic Fallout Tactics install on disk for the world adapter: mission worlds from the independent world writer
///     of the reader tests (<see cref="TacticsMissionWorldBuilder" />), wrapped by <see cref="TacticsSyntheticBytes.WorldContainer" />
///     (the BCL's zlib writer, so the size fields and the Adler-32 trailer are a second implementation's), archives written by
///     the BCL's <see cref="ZipArchive" />, and one <c>.til</c> written byte by byte here. No production writer produces any
///     byte of it.
/// </summary>
/// <remarks>
///     <para>
///         The install root holds <c>core</c>. Loose under <c>core</c>: <c>campaigns/missions/core/mission01.mis</c> (container
///         version 69, the rich world below; it shadows the archived copy), <c>editor/ambientExample.mis</c> (version 69, the
///         default world with its two roster names written WIDE, <c>Team 1</c> and <c>Team 2</c>),
///         <c>missions/CTF/Flag2.mis</c> and <c>missions/CTF/Flag10.mis</c> (version 68, the default world),
///         <c>missions/Broken.mis</c> (14 bytes of text, no mission), and <c>user/save/Snake.sav</c> (a save, which is no
///         mission). Archives, in the mount's file-name order: <c>mis-core_A.bos</c> with
///         <c>campaigns/missions/core/bunker01.mis</c> and <c>mission01.mis</c> (both version 68, the default world) and
///         <c>mission02.mis</c> (version 68, the default world with one byte past its end); <c>Mis-Main_0.bos</c> with
///         <c>campaigns/missions/special/MissionZ01.mis</c> (version 68, the default world); <c>tiles_0.bos</c> with
///         <c>tiles/test/floor.til</c> (a 4 x 2 image, row 0 red, blue, red, blue, row 1 transparent; the wall tile the worlds
///         also name is in no layer); and <c>zz_empty.bos</c>, an empty file the mount cannot open.
///     </para>
///     <para>
///         The default world (<see cref="TacticsMissionWorldBuilder" />): roster <c>BOS</c>, <c>Raiders (R)</c>; bounds
///         (0, 0, 0, 512, 256, 256), so 2 x 1 regions; floors at (0, 127, 0) and (6, 127, 0) and a wall at (300, 127, 12);
///         the zone <c>Guard_House</c> from (99.75, 31.75, 121.5) to (106.25, 33.75, 126.25) quarter units, color (1, 1, 0),
///         flag 1; no entities. The rich world adds a floor at (900, 127, 0), widens the bounds to (0, 0, 0, 1024, 256, 256),
///         so 4 x 1 regions, and places three entities in slots 2 to 4: an <c>Actor</c> named <c>CORE_raider</c> at quarter
///         units (10, 32, 5), a <c>Light</c> named <c>lamp</c> at (20, 33, 2) and a <c>Weapon</c> with an empty name at
///         (70, 32, 3). Its picture is 5,473 x 2,737 screen pixels, so the classic pane halves it.
///     </para>
/// </remarks>
internal static class TacticsWorldTestData
{
    /// <summary>The loose mission the game loads in place of the archived <c>mission01.mis</c>.</summary>
    public const string Mission01 = "campaigns/missions/core/mission01.mis";

    /// <summary>The editor's example, whose roster names are wide.</summary>
    public const string AmbientExample = "editor/ambientExample.mis";

    /// <summary>The text the broken mission holds.</summary>
    public const string BrokenText = "not a mission!";

    /// <summary>The rich world's options (see the type remarks).</summary>
    public static TacticsMissionWorldBuilder.Options RichOptions { get; } = new()
    {
        Bounds = [0, 0, 0, 1024, 256, 256],
        Instances =
        [
            (1, 0, 127, 0),
            (1, 6, 127, 0),
            (2, 300, 127, 12),
            (1, 900, 127, 0)
        ],
        Entities =
        [
            ("Actor", 10f, 32f, 5f, "CORE_raider"),
            ("Light", 20f, 33f, 2f, "lamp"),
            ("Weapon", 70f, 32f, 3f, string.Empty)
        ]
    };

    /// <summary>The default world's length, which the refused <c>mission02.mis</c> exceeds by one byte.</summary>
    public static int DefaultWorldLength => TacticsMissionWorldBuilder.Build().Length;

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall()
    {
        var install = new Install();
        install.Write("core/" + Mission01, Mission("69", TacticsMissionWorldBuilder.Build(RichOptions with
        {
            Trailing = [0]
        })));
        install.Write("core/" + AmbientExample, Mission("69", WideRoster(TacticsMissionWorldBuilder.Build(
            new TacticsMissionWorldBuilder.Options { Trailing = [0] }))));
        install.Write("core/missions/CTF/Flag2.mis", Mission("68", TacticsMissionWorldBuilder.Build()));
        install.Write("core/missions/CTF/Flag10.mis", Mission("68", TacticsMissionWorldBuilder.Build()));
        install.Write("core/missions/Broken.mis", Encoding.ASCII.GetBytes(BrokenText));
        install.Write("core/user/save/Snake.sav", Encoding.ASCII.GetBytes("not a mission either"));
        install.Write("core/mis-core_A.bos", Zip(
            ("campaigns/missions/core/bunker01.mis", Mission("68", TacticsMissionWorldBuilder.Build())),
            (Mission01, Mission("68", TacticsMissionWorldBuilder.Build())),
            ("campaigns/missions/core/mission02.mis", Mission("68", TacticsMissionWorldBuilder.Build(
                new TacticsMissionWorldBuilder.Options { Trailing = [0xAB] })))));
        install.Write("core/Mis-Main_0.bos", Zip(
            ("campaigns/missions/special/MissionZ01.mis", Mission("68", TacticsMissionWorldBuilder.Build()))));
        install.Write("core/tiles_0.bos", Zip(("tiles/test/floor.til", FloorTile())));
        install.Write("core/zz_empty.bos", []);
        return install;
    }

    /// <summary>A mission container around a world, as the game ships one.</summary>
    /// <param name="version">The container's two version characters.</param>
    /// <param name="world">The inflated world.</param>
    /// <returns>The <c>.mis</c> bytes.</returns>
    public static byte[] Mission(string version, byte[] world)
    {
        return TacticsSyntheticBytes.WorldContainer(world, version);
    }

    /// <summary>
    ///     A default world whose two <c>&lt;mph&gt;</c> roster names are written wide (bit 31 of the length prefix), as
    ///     the retail <c>ambientExample.mis</c> writes them: the builder's ASCII roster at offset 8 replaced.
    /// </summary>
    /// <param name="world">A world from <see cref="TacticsMissionWorldBuilder.Build" /> with the default roster.</param>
    /// <returns>The world with a wide roster.</returns>
    public static byte[] WideRoster(byte[] world)
    {
        var ascii = TacticsSyntheticBytes.Concat(TacticsSyntheticBytes.U32(2), TacticsSyntheticBytes.Ascii("BOS"),
            TacticsSyntheticBytes.Ascii("Raiders (R)"));
        if (!world.AsSpan(8, ascii.Length).SequenceEqual(ascii))
        {
            throw new InvalidOperationException("The world builder's roster moved; the wide splice needs updating.");
        }

        var wide = TacticsSyntheticBytes.Concat(TacticsSyntheticBytes.U32(2), TacticsSyntheticBytes.Wide("Team 1"),
            TacticsSyntheticBytes.Wide("Team 2"));
        return [.. world[..8], .. wide, .. world[(8 + ascii.Length)..]];
    }

    /// <summary>A PKZIP archive (a <c>.bos</c>) written by the BCL.</summary>
    /// <param name="members">The entries.</param>
    /// <returns>The archive bytes.</returns>
    public static byte[] Zip(params (string Name, byte[] Data)[] members)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, data) in members)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var writer = entry.Open();
                writer.Write(data);
            }
        }

        return stream.ToArray();
    }

    /// <summary>
    ///     A <c>&lt;tile&gt;</c> v10 floor whose one image is 4 x 2: row 0 alternates palette entries 0 and 1 (stored B, G, R
    ///     00 00 FF, red, and FF 00 00, blue), row 1 is one transparent run; the shared palette follows the image.
    /// </summary>
    /// <returns>The <c>.til</c> bytes.</returns>
    public static byte[] FloorTile()
    {
        byte[] palette = [0x00, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0x00, 0x00];
        var image = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("zar", "4"),
            TacticsSyntheticBytes.I32(4),
            TacticsSyntheticBytes.I32(2),
            [1],
            TacticsSyntheticBytes.U32(2),
            palette,
            [0],
            TacticsSyntheticBytes.U32(6),
            [(4 << 2) | 1, 0, 1, 0, 1, (4 << 2) | 0]);
        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("tile", "10"),
            [6, 1, 6],
            TacticsSyntheticBytes.I32(36),
            TacticsSyntheticBytes.I32(43),
            TacticsSyntheticBytes.I32(4),
            TacticsSyntheticBytes.I32(2),
            [1],
            [0],
            [0, 0],
            TacticsSyntheticBytes.Tag("tiledata", "1"),
            TacticsSyntheticBytes.U32(1),
            image,
            TacticsSyntheticBytes.U32(0),
            TacticsSyntheticBytes.U32(0),
            TacticsSyntheticBytes.U32(2),
            palette);
    }

    /// <summary>A temporary install root.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-tactics-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The install root.</summary>
        public string Root { get; }

        /// <summary>Writes one file under the root, creating its directory.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string relative, byte[] bytes)
        {
            var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        /// <summary>The size of a file under the root.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <returns>Its length in bytes.</returns>
        public long Size(string relative)
        {
            return new FileInfo(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar))).Length;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the folder is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
