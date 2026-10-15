using System.Text;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The synthetic Arena install (<see cref="ArenaWorldTestData.CreateInstall" />) twice, as its data directory and as an
///     ISO 9660 image of the same tree (<see cref="BosLevelSceneDiscFixture" />) with the data at the image's root, the
///     Arena CD's layout. Both carry TEMPLATE.DAT, the second install marker (so the disc probe names Arena) and the
///     template records, and two decoys that a reader walking the image differently from the directory would pick up:
///     <c>SPEECH/EXTRA.MIF</c>, a map one folder down (a recursive listing lists it), and <c>DEMOS/DELTAV/GLOBAL.BSA</c>,
///     another Arena-format archive (the CD's DeltaV demo ships one) holding <c>DECOY.MIF</c> and an enciphered
///     <c>DECOY.INF</c> (a search for GLOBAL.BSA by name finds it). The image is written from the directory's files, so
///     the two hold the same bytes under the same names.
/// </summary>
internal static class ArenaDiscTestData
{
    /// <summary>TEMPLATE.DAT: two entries, <c>#0000a</c> and <c>#0042</c>.</summary>
    public const string TemplateText = "#0000a\r\ntemperate&\r\n#0042\r\nfirst&second&\r\n";

    /// <summary>The decoy map one folder below the root.</summary>
    public const string NestedMap = "SPEECH/EXTRA.MIF";

    /// <summary>The decoy archive two folders below the root.</summary>
    public const string NestedArchive = "DEMOS/DELTAV/GLOBAL.BSA";

    /// <summary>Writes the install directory and its image (see the type remarks).</summary>
    /// <param name="executable">
    ///     An ACD.EXE to place at the root of both (any bytes: the generator reads it loose and refuses one that is no
    ///     measured build), or null for none.
    /// </param>
    /// <param name="arrange">Changes the directory before it is imaged (the image holds the result), or null.</param>
    /// <returns>The pair, which the caller disposes.</returns>
    public static Disc Create(byte[]? executable = null, Action<string>? arrange = null)
    {
        var install = ArenaWorldTestData.CreateInstall();
        try
        {
            install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(TemplateText));
            if (executable is not null)
            {
                install.Write("ACD.EXE", executable);
            }

            WriteNested(install.Root, NestedMap, ArenaWorldTestData.Mage(levels: 1));
            WriteNested(install.Root, NestedArchive, ArenaSceneTestData.GlobalBsa(
                ("DECOY.MIF", ArenaWorldTestData.Mage(levels: 1)),
                ("DECOY.INF", ArenaSceneTestData.EncipheredInf())));
            arrange?.Invoke(install.Root);

            var files = Directory.EnumerateFiles(install.Root, "*", SearchOption.AllDirectories)
                .ToDictionary(path => Path.GetRelativePath(install.Root, path).Replace('\\', '/'),
                    path => File.ReadAllBytes(path), StringComparer.Ordinal);
            var folder = Directory.CreateTempSubdirectory("bmt-arena-disc-").FullName;
            var image = Path.Combine(folder, "ARENA.ISO");
            File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(files));
            return new Disc(install, folder, image);
        }
        catch
        {
            install.Dispose();
            throw;
        }
    }

    private static void WriteNested(string root, string relative, byte[] bytes)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The install directory and the image of it, each in its own temporary folder, deleted on disposal.</summary>
    internal sealed class Disc : IDisposable
    {
        private readonly string _folder;

        public Disc(ArenaWorldTestData.Install install, string folder, string image)
        {
            Install = install;
            _folder = folder;
            Image = image;
        }

        /// <summary>The install directory.</summary>
        public ArenaWorldTestData.Install Install { get; }

        /// <summary>The ISO 9660 image of the install directory's tree.</summary>
        public string Image { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            Install.Dispose();
            try
            {
                Directory.Delete(_folder, recursive: true);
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
