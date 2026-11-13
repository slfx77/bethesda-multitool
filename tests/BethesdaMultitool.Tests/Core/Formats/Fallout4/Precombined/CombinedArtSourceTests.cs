using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Tests.Core.Formats.Bsa;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The art source the per-cell bake asks (FO4-PRECOMBINE rule R6b, design 3.26 and 3.28): the directories the
///     <c>.csg</c> files are looked for in, and a key's <c>_OC.NIF</c> resolved by a recent probe that reads nothing.
/// </summary>
public sealed class CombinedArtSourceTests
{
    private const string MeshPath = "meshes\\precombined\\0000e095_00000000_oc.nif";

    /// <summary>
    ///     Test 41 (C-03). A plan of a loose directory and archives in two folders gives the loose directory, then the
    ///     archives' two folders, each once (an archive in the loose directory, spelled in another case, adds nothing).
    ///     Near miss: the archive paths alone give nothing for a plan that is a loose directory only.
    /// </summary>
    [Fact]
    public void GeometryDirectories_ComeFromEveryMount()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-precombined-plan");
        var data = Path.Combine(root, "Data");
        var first = Path.Combine(root, "First");
        var second = Path.Combine(root, "Second");
        var plan = new AssetSourcePlan([
            new AssetMount(data, AssetMountKind.LooseDirectory, "explicit-loose"),
            new AssetMount(Path.Combine(first, "Fallout4 - Meshes.ba2"), AssetMountKind.Archive, "explicit"),
            new AssetMount(Path.Combine(second, "DLCCoast - Main.ba2"), AssetMountKind.Archive, "explicit"),
            new AssetMount(Path.Combine(first, "Fallout4 - MeshesExtra.ba2"), AssetMountKind.Archive, "explicit"),
            new AssetMount(Path.Combine(data.ToUpperInvariant(), "DLCRobot - Main.ba2"), AssetMountKind.Archive,
                "explicit")
        ]);

        Assert.Equal(new[] { data, first, second }, CombinedArtSource.GeometryDirectories(plan));

        var looseOnly = new AssetSourcePlan([new AssetMount(data, AssetMountKind.LooseDirectory, "explicit-loose")]);
        Assert.Equal(new[] { data }, CombinedArtSource.GeometryDirectories(looseOnly));
        Assert.Empty(CombinedArtSource.GeometryDirectories(new AssetSourcePlan([])));
    }

    /// <summary>
    ///     Test 42 (R4-3, R4R-05). Over one loose directory holding <c>meshes\precombined\0000e095_00000000_oc.nif</c>:
    ///     <c>ContainsRecent</c> is true in any case and with either separator, and <c>HasModel</c> of the R7 path is
    ///     true; near miss: key 00000001 is false. Freshness: after the file is deleted in the same epoch,
    ///     <c>ContainsRecent</c> still answers true while <c>TryResolvePath</c> answers false (a Current probe stats the
    ///     mount); after the clock passes 250 ms it answers false. Near miss: a <c>HasModel</c> built on
    ///     <c>TryResolvePath</c> answers false at the second call.
    /// </summary>
    [Fact]
    public void ContainsRecent_AnswersWithoutReading()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-art-").FullName;
        try
        {
            var file = Path.Combine(root, MeshPath.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
            var clock = new ManualClock();
            using var meshes = MeshArchiveSet.Open(
                new AssetSourcePlan([new AssetMount(root, AssetMountKind.LooseDirectory, "explicit-loose")]),
                clock: clock);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));

            Assert.True(meshes.ContainsRecent(MeshPath));
            Assert.True(meshes.ContainsRecent("Meshes/PreCombined/0000E095_00000000_OC.NIF"));
            Assert.True(meshes.ContainsRecent("MESHES\\PRECOMBINED\\0000E095_00000000_OC.NIF"));
            Assert.True(art.HasModel("PreCombined\\0000E095_00000000_OC.NIF"));
            Assert.False(art.HasModel("PreCombined\\0000E095_00000001_OC.NIF"));
            Assert.False(meshes.ContainsRecent("meshes\\precombined\\0000e095_00000001_oc.nif"));
            Assert.False(art.HasGeometryFiles);

            File.Delete(file);
            Assert.True(art.HasModel("PreCombined\\0000E095_00000000_OC.NIF"));
            Assert.True(meshes.ContainsRecent(MeshPath));
            Assert.False(meshes.TryResolvePath(MeshPath, out _, out _));

            clock.Advance(TimeSpan.FromMilliseconds(251));
            Assert.False(meshes.ContainsRecent(MeshPath));
            Assert.False(art.HasModel("PreCombined\\0000E095_00000000_OC.NIF"));
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>
    ///     FO4-HIDE-ABSENT test 7 (BMT's guard 2, rule row 10; review S2). One temporary folder holds A.ba2 (key 0),
    ///     B.ba2 (key 1) and the loose file <c>meshes\precombined\0000e095_00000003_oc.nif</c>; key 2 exists nowhere.
    ///     With A mounted alone (no loose mount): key 0 resolves and key 1 does not; key 1 (in B) and key 3 (loose, under
    ///     a directory no loose mount covers) are in an unmounted source; key 2 is not (near miss: an implementation
    ///     that answers true for every key the mounts miss, or that tests the folder, fails it); one discovered mesh
    ///     archive is unmounted (near misses: skipping the mounted set counts 2; skipping the loose check answers false
    ///     for key 3). With A and B mounted and the folder as a loose mount: keys 1 and 3 resolve, key 2 still does not,
    ///     no key is in an unmounted source (near miss: a loose check over every mount directory, covered or not,
    ///     answers true for key 3) and no discovered archive is unmounted, so no index is built.
    ///     Set 0 (review S8), built BEFORE B.ba2 is written: A mounted and the folder as a loose mount, B unmounted.
    ///     Key 3 resolves through the loose mount and is not in an unmounted source; key 1 is (in B), key 2 is not; one
    ///     discovered archive is unmounted. Near misses: an index built over the unmounted archives with
    ///     includeLooseFromArchiveDirs true indexes the folder's loose files and answers true for key 3; an index built
    ///     eagerly in the constructor sees no B and answers false for key 1. Not caught here: an index that is never
    ///     disposed (the shared handle registry's keep-warm scopes make a file-lock check unreliable in a parallel run).
    /// </summary>
    [Fact]
    public void IsInUnmountedSource_AnswersFromTheDataFolder()
    {
        const string key0 = "PreCombined\\0000E095_00000000_OC.NIF";
        const string key1 = "PreCombined\\0000E095_00000001_OC.NIF";
        const string key2 = "PreCombined\\0000E095_00000002_OC.NIF";
        const string key3 = "PreCombined\\0000E095_00000003_OC.NIF";
        var root = Directory.CreateTempSubdirectory("bmt-precombined-unmounted-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            var archiveB = Path.Combine(root, "B.ba2");
            File.WriteAllBytes(archiveA,
                ArchiveReaderTests.BuildGnrlBa2(0x4201, @"meshes\precombined\0000e095_00000000_oc.nif", [1, 2, 3]));
            var loose = Path.Combine(root, "meshes", "precombined", "0000e095_00000003_oc.nif");
            Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
            File.WriteAllBytes(loose, new byte[] { 1, 2, 3 });

            using (var meshes = MeshArchiveSet.Open(archiveA, null, enableFuzzy: false, includeLooseFiles: true))
            {
                var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));
                File.WriteAllBytes(archiveB,
                    ArchiveReaderTests.BuildGnrlBa2(0x4202, @"meshes\precombined\0000e095_00000001_oc.nif", [1, 2, 3]));
                Assert.True(art.HasModel(key3));
                Assert.False(art.HasModel(key1));
                Assert.True(art.IsInUnmountedSource(key1));
                Assert.False(art.IsInUnmountedSource(key3));
                Assert.False(art.IsInUnmountedSource(key2));
                Assert.Equal(1, meshes.UnmountedDiscoveredArchiveCount);
            }

            using (var meshes = MeshArchiveSet.Open(archiveA, null))
            {
                var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));
                Assert.True(art.HasModel(key0));
                Assert.False(art.HasModel(key1));
                Assert.True(art.IsInUnmountedSource(key1));
                Assert.True(art.IsInUnmountedSource(key3));
                Assert.False(art.IsInUnmountedSource(key2));
                Assert.Equal(1, meshes.UnmountedDiscoveredArchiveCount);
            }

            using (var meshes = MeshArchiveSet.Open(archiveA, [archiveB], enableFuzzy: false, includeLooseFiles: true))
            {
                var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));
                Assert.True(art.HasModel(key1));
                Assert.True(art.HasModel(key3));
                Assert.False(art.HasModel(key2));
                Assert.False(art.IsInUnmountedSource(key1));
                Assert.False(art.IsInUnmountedSource(key3));
                Assert.False(art.IsInUnmountedSource(key2));
                Assert.Equal(0, meshes.UnmountedDiscoveredArchiveCount);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>
    ///     A sibling BA2 with a truncated header or name table is unknown, even though tolerant discovery omits it.
    ///     Neither its named key nor another missing key may then be treated as known absent.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsInUnmountedSource_TruncatedSiblingIsNotAbsent(bool truncateHeader)
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-truncated-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA, ArchiveReaderTests.BuildGnrlBa2(0x4201, MeshPath, new byte[] { 1 }));
            var sibling = ArchiveReaderTests.BuildGnrlBa2(0x4202,
                @"meshes\precombined\0000e095_00000001_oc.nif", new byte[] { 2 });
            File.WriteAllBytes(Path.Combine(root, "B.ba2"), sibling[..(truncateHeader ? 8 : sibling.Length - 1)]);
            using var meshes = MeshArchiveSet.Open(archiveA, null);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));

            Assert.True(art.HasModel("PreCombined\\0000E095_00000000_OC.NIF"));
            Assert.False(art.HasModel("PreCombined\\0000E095_00000001_OC.NIF"));
            Assert.True(art.IsInUnmountedSource("PreCombined\\0000E095_00000001_OC.NIF"));
            Assert.True(art.IsInUnmountedSource("PreCombined\\0000E095_00000002_OC.NIF"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A BSA may carry leaf names but omit folder names; those leaves cannot prove a model path absent.</summary>
    [Fact]
    public void IsInUnmountedSource_BsaWithoutDirectoryNamesIsUnknown()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-unnamed-folder-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA, ArchiveReaderTests.BuildGnrlBa2(0x4201, MeshPath, new byte[] { 1 }));
            var sibling = Path.Combine(root, "B.bsa");
            var leaf = Encoding.ASCII.GetBytes("0000e095_00000001_oc.nif\0");
            using (var stream = File.Create(sibling))
            using (var writer = new BinaryWriter(stream))
            {
                // Version 104: header (36), folder record (16), file record (16), leaf, payload.
                writer.Write("BSA\0"u8.ToArray());
                writer.Write(104u);
                writer.Write(36u);
                writer.Write(2u); // IncludeFileNames, without IncludeDirectoryNames.
                writer.Write(1u); // Folder count.
                writer.Write(1u); // File count.
                writer.Write(0u); // No folder names.
                writer.Write((uint)leaf.Length);
                writer.Write(1u); // Mesh content flag and padding.
                writer.Write(0x1122334455667788ul);
                writer.Write(1u);
                writer.Write(52u);
                writer.Write(0x99aabbccddeeff00ul);
                writer.Write(1u);
                writer.Write((uint)(68 + leaf.Length));
                writer.Write(leaf);
                writer.Write((byte)1);
            }
            var parsed = BsaParser.Parse(sibling);
            var file = Assert.Single(parsed.AllFiles);
            Assert.NotNull(file.Name);
            Assert.NotNull(file.Folder);
            Assert.Null(file.Folder.Name);

            using var meshes = MeshArchiveSet.Open(archiveA, null);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));
            Assert.True(art.IsInUnmountedSource("PreCombined\\0000E095_00000001_OC.NIF"));
            Assert.True(art.IsInUnmountedSource("PreCombined\\0000E095_00000002_OC.NIF"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A readable sound-only sibling has a complete name table and does not make missing models unknown.</summary>
    [Fact]
    public void IsInUnmountedSource_ReadableNonMeshSiblingDoesNotBlockAbsence()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-sound-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA, ArchiveReaderTests.BuildGnrlBa2(0x4201, MeshPath, new byte[] { 1 }));
            var sound = ArchiveReaderTests.BuildGnrlBa2(0x4202, @"sound\voice\example.wav", new byte[] { 2 });
            // The shared helper writes an NIF extension tag; make this a genuine sound-only record.
            "wav\0"u8.CopyTo(sound.AsSpan(28, 4));
            File.WriteAllBytes(Path.Combine(root, "Sounds.ba2"), sound);
            using var meshes = MeshArchiveSet.Open(archiveA, null);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));

            Assert.False(art.IsInUnmountedSource("PreCombined\\0000E095_00000002_OC.NIF"));
            Assert.Equal(0, meshes.UnmountedDiscoveredArchiveCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A mixed-case loose path is found on case-sensitive hosts; a different file remains known missing.</summary>
    [Fact]
    public void ExistsOutsideMounts_LoosePathsUseEngineCasing()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-casing-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA, ArchiveReaderTests.BuildGnrlBa2(0x4201, MeshPath, new byte[] { 1 }));
            var loose = Path.Combine(root, "Meshes", "PreCombined", "0000E095_00000003_OC.NIF");
            Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
            File.WriteAllBytes(loose, new byte[] { 3 });
            using var meshes = MeshArchiveSet.Open(archiveA, null);

            Assert.True(meshes.ExistsOutsideMounts("meshes\\precombined\\0000e095_00000003_oc.nif"));
            Assert.False(meshes.ExistsOutsideMounts("meshes\\precombined\\0000e095_00000002_oc.nif"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>An unavailable mount directory is unknown, rather than an empty discovery result.</summary>
    [Fact]
    public void IsInUnmountedSource_UnavailableDirectoryIsNotAbsent()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-directory-").FullName;
        try
        {
            var unavailable = Path.Combine(root, "not-a-directory");
            File.WriteAllBytes(unavailable, new byte[] { 1 });
            using var meshes = MeshArchiveSet.Open(new AssetSourcePlan([
                new AssetMount(unavailable, AssetMountKind.LooseDirectory, "explicit-loose")
            ]));

            Assert.True(meshes.ExistsOutsideMounts(MeshPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Review B1. A GNRL BA2 holding two records of <c>meshes\precombined\0000e095_00000000_oc.nif</c> (the layout of
    ///     AssetSelectionTests.Files.DuplicateArchive), mounted alone: the recent probe is ambiguous, so
    ///     <c>HasModel</c> is false, and the key is not classed absent: <c>IsInUnmountedSource</c> answers true (its
    ///     references keep drawing one by one, as before this package) through
    ///     <c>MeshArchiveSet.IsUnselectableRecent</c>. Near miss: an answer from <c>ExistsOutsideMounts</c> alone is
    ///     false here (the folder holds no other archive and no loose file), so the policy would hide the key's
    ///     references with nothing drawn although the game's index finds the entry. Key 1, in no source, stays false.
    /// </summary>
    [Fact]
    public void IsInUnmountedSource_AmbiguousMountedEntryIsNotAbsent()
    {
        var root = Directory.CreateTempSubdirectory("bmt-precombined-ambiguous-").FullName;
        try
        {
            var archive = Path.Combine(root, "Duplicates.ba2");
            File.WriteAllBytes(archive, BuildDuplicateGnrlBa2(MeshPath));

            using var meshes = MeshArchiveSet.Open(archive, null);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));

            Assert.False(art.HasModel("PreCombined\\0000E095_00000000_OC.NIF"));
            Assert.True(meshes.IsUnselectableRecent(MeshPath));
            Assert.False(meshes.ExistsOutsideMounts(MeshPath));
            Assert.True(art.IsInUnmountedSource("PreCombined\\0000E095_00000000_OC.NIF"));
            Assert.False(art.IsInUnmountedSource("PreCombined\\0000E095_00000001_OC.NIF"));
            Assert.False(meshes.IsUnselectableRecent("meshes\\precombined\\0000e095_00000001_oc.nif"));
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>
    ///     Final verification V1 (review B1, the Unavailable arm). A.ba2 holding key 0 is mounted alone through
    ///     <c>AssetSourcePlan.FromPaths</c> (which records the archive's length and write time) with a manual clock: key 0
    ///     first resolves. Its write time is then moved one hour (the way AssetSelectionRevalidationEpochTests changes a
    ///     mounted archive) and the clock passes the 250 ms epoch, so the next recent probe's stat check fails and the
    ///     probe is Unavailable: <c>ContainsRecent</c> is false, <c>IsUnselectableRecent</c> true and
    ///     <c>IsInUnmountedSource</c> true (its references keep drawing one by one), while <c>ExistsOutsideMounts</c>
    ///     stays false (the folder holds no other archive and no loose file). Key 1, which A never held, is unselectable
    ///     too: a failed mount answers it for every key that misses (PACKAGE.md section 8). Near miss: an
    ///     <c>IsUnselectableRecent</c> that answers true for Ambiguous only answers false here, so the policy would hide
    ///     the key's references with nothing drawn.
    /// </summary>
    [Fact]
    public void IsInUnmountedSource_FailedMountCheckIsNotAbsent()
    {
        const string key0 = "PreCombined\\0000E095_00000000_OC.NIF";
        var root = Directory.CreateTempSubdirectory("bmt-precombined-unavailable-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA, ArchiveReaderTests.BuildGnrlBa2(0x4201, MeshPath, [1, 2, 3]));
            var clock = new ManualClock();
            using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([archiveA]), clock: clock);
            var art = new CombinedArtSource(meshes, new Lazy<CombinedSharedGeometrySet?>(() => null));
            Assert.True(art.HasModel(key0));

            File.SetLastWriteTimeUtc(archiveA, File.GetLastWriteTimeUtc(archiveA).AddHours(1));
            clock.Advance(TimeSpan.FromMilliseconds(251));

            Assert.False(meshes.ContainsRecent(MeshPath));
            Assert.False(art.HasModel(key0));
            Assert.True(meshes.IsUnselectableRecent(MeshPath));
            Assert.False(meshes.ExistsOutsideMounts(MeshPath));
            Assert.True(art.IsInUnmountedSource(key0));
            Assert.True(meshes.IsUnselectableRecent("meshes\\precombined\\0000e095_00000001_oc.nif"));
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>
    ///     Review S7. A temporary folder holds A.ba2 (key 0) and B.ba2 (key 1); a set mounts A alone. Disposed before any
    ///     miss, the set builds no unmounted index: <c>ExistsOutsideMounts</c> of key 1 throws
    ///     <see cref="ObjectDisposedException" />. A second set answers key 1 true (the index is built), is disposed, and
    ///     then throws too. Near miss: the lazy index without a disposed flag builds a new index over B after Dispose and
    ///     answers true, keeping its shared-registry lease (the first set), or reads the disposed index (the second).
    /// </summary>
    [Fact]
    public void ExistsOutsideMounts_AfterDisposeBuildsNothing()
    {
        const string key1 = "meshes\\precombined\\0000e095_00000001_oc.nif";
        var root = Directory.CreateTempSubdirectory("bmt-precombined-disposed-").FullName;
        try
        {
            var archiveA = Path.Combine(root, "A.ba2");
            File.WriteAllBytes(archiveA,
                ArchiveReaderTests.BuildGnrlBa2(0x4201, @"meshes\precombined\0000e095_00000000_oc.nif", [1, 2, 3]));
            File.WriteAllBytes(Path.Combine(root, "B.ba2"),
                ArchiveReaderTests.BuildGnrlBa2(0x4202, key1, [1, 2, 3]));

            var unused = MeshArchiveSet.Open(archiveA, null);
            unused.Dispose();
            Assert.Throws<ObjectDisposedException>(() => unused.ExistsOutsideMounts(key1));

            var used = MeshArchiveSet.Open(archiveA, null);
            Assert.True(used.ExistsOutsideMounts(key1));
            used.Dispose();
            Assert.Throws<ObjectDisposedException>(() => used.ExistsOutsideMounts(key1));
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>
    ///     A version-1 GNRL BA2 with two one-byte records of <paramref name="name" /> (the layout of
    ///     AssetSelectionTests.Files.DuplicateArchive: a 24-byte header, two 36-byte records, two payload bytes at 96
    ///     and 97, the name table at 98).
    /// </summary>
    private static byte[] BuildDuplicateGnrlBa2(string name)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("BTDX"u8.ToArray());
            writer.Write(1u);
            writer.Write("GNRL"u8.ToArray());
            writer.Write(2u);
            writer.Write(98ul);
            for (var i = 0; i < 2; ++i)
            {
                writer.Write(0x4242u);
                writer.Write("nif\0"u8.ToArray());
                writer.Write(0x9999u);
                writer.Write(0u);
                writer.Write((ulong)(96 + i));
                writer.Write(0u);
                writer.Write(1u);
                writer.Write(0u);
            }

            writer.Write(new byte[] { 1, 2 });
            var bytes = Encoding.UTF8.GetBytes(name);
            for (var i = 0; i < 2; ++i)
            {
                writer.Write((ushort)bytes.Length);
                writer.Write(bytes);
            }
        }

        return stream.ToArray();
    }

    /// <summary>A clock that moves only when told (the pattern of AssetSelectionRevalidationEpochTests).</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }
}
