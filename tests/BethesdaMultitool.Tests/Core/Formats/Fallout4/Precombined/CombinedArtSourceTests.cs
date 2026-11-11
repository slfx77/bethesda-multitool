using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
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
            File.WriteAllBytes(file, [1, 2, 3]);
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

    /// <summary>A clock that moves only when told (the pattern of AssetSelectionRevalidationEpochTests).</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }
}
