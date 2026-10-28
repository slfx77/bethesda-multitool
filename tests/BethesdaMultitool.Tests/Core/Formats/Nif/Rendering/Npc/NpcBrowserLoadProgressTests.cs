// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Serializes observations of the real service factory's process-wide resource registrations.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NpcBrowserLoadProgressGroup
{
    public const string Name = "NpcBrowserLoadProgress";
}

/// <summary>Completion callbacks cannot strand resources before or after their transfer to the actor service.</summary>
[Collection(NpcBrowserLoadProgressGroup.Name)]
public sealed class NpcBrowserLoadProgressTests
{
    /// <summary>Throws synchronously at each ownership boundary and checks actual archive/cache retirement.</summary>
    /// <param name="failedStage">The completed loading stage whose progress callback throws.</param>
    [Theory]
    [InlineData(NpcBrowserLoadStage.IndexingMeshArchives)]
    [InlineData(NpcBrowserLoadStage.IndexingTextureArchives)]
    [InlineData(NpcBrowserLoadStage.Complete)]
    internal void CompletionCallbackFailure_RetiresResourcesAndPreservesException(NpcBrowserLoadStage failedStage)
    {
        using var files = CliExeRunner.CreateTempDirectory();
        var archive = WriteMeshArchive(files.Path);
        var observation = new ResourceObservation(archive);
        var failure = new InvalidOperationException("synchronous owner progress failure");
        var progress = new SynchronousProgress(value =>
        {
            observation.Observe(value);
            if (value.Stage == failedStage && value.Elapsed.HasValue)
            {
                throw failure;
            }
        });

        var actual = Assert.Throws<InvalidOperationException>(() => NpcBrowserService.TryCreateFromResolver(
            CreateResolver(files.Path), Path.Combine(files.Path, "FalloutNV.esm"),
            new BsaDiscoveryResult([archive], [], false), progress,
            TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        Assert.False(actual.Data.Contains("NpcBrowserLoadCleanupFailure"));
        observation.AssertRetired(expectTexture: failedStage != NpcBrowserLoadStage.IndexingMeshArchives);
    }

    /// <summary>Successful completion transfers ownership to the returned service until its explicit retirement.</summary>
    [Fact]
    public void SuccessfulCompletion_KeepsResourcesUntilServiceDisposal()
    {
        using var files = CliExeRunner.CreateTempDirectory();
        var archive = WriteMeshArchive(files.Path);
        var observation = new ResourceObservation(archive);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(
            CreateResolver(files.Path), Path.Combine(files.Path, "FalloutNV.esm"),
            new BsaDiscoveryResult([archive], [], false), new SynchronousProgress(observation.Observe),
            TestContext.Current.CancellationToken));

        using (var joined = ArchiveHandleRegistry.Shared.Acquire(archive))
        {
            Assert.Same(observation.MeshReader, joined.Reader);
            Assert.Equal(new byte[] { 1, 2, 3 }, joined.Reader.ReadFile("meshes\\fixture.nif"));
        }
        Assert.NotNull(observation.TextureRegistration);
        Assert.Contains(observation.TextureRegistration, ResourceRegistry.Instance.GetRegistrations());

        service.Dispose();

        observation.AssertRetired(expectTexture: true);
    }

    /// <summary>Builds an empty synthetic FNV record resolver; no original game data is used.</summary>
    /// <param name="directory">The test's temporary directory.</param>
    /// <returns>The appearance resolver.</returns>
    private static NpcAppearanceResolver CreateResolver(string directory)
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
        return NpcAppearanceResolver.Build(BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr)),
            false, Path.Combine(directory, "FalloutNV.esm"));
    }

    /// <summary>Writes one tiny valid archive so the actual factory acquires a shared reader.</summary>
    /// <param name="directory">The test's temporary directory.</param>
    /// <returns>The archive path.</returns>
    private static string WriteMeshArchive(string directory)
    {
        var path = Path.Combine(directory, "meshes.bsa");
        using var writer = BsaWriter.CreateWithAutoFlags(["meshes\\fixture.nif"]);
        writer.AddFile("meshes\\fixture.nif", [1, 2, 3]);
        writer.Write(path);
        return path;
    }

    /// <summary>Delivers progress inline, including the caller's original exception.</summary>
    /// <param name="report">The inline observer.</param>
    private sealed class SynchronousProgress(Action<NpcBrowserLoadProgress> report) : IProgress<NpcBrowserLoadProgress>
    {
        /// <inheritdoc />
        public void Report(NpcBrowserLoadProgress value) => report(value);
    }

    /// <summary>Observes ownership through existing archive and resource-registry seams.</summary>
    /// <param name="archive">The test's unique archive path.</param>
    private sealed class ResourceObservation(string archive)
    {
        private readonly HashSet<ResourceRegistration> _before = ResourceRegistry.Instance.GetRegistrations().ToHashSet();

        internal ArchiveHandle? MeshReader { get; private set; }
        internal ResourceRegistration? TextureRegistration { get; private set; }

        /// <summary>Remembers the exact live resource after the factory finishes creating it.</summary>
        /// <param name="value">The synchronous stage notification.</param>
        internal void Observe(NpcBrowserLoadProgress value)
        {
            if (!value.Elapsed.HasValue)
            {
                return;
            }

            if (value.Stage == NpcBrowserLoadStage.IndexingMeshArchives)
            {
                using var joined = ArchiveHandleRegistry.Shared.Acquire(archive);
                MeshReader = joined.Reader;
                Assert.Equal(new byte[] { 1, 2, 3 }, joined.Reader.ReadFile("meshes\\fixture.nif"));
            }
            else if (value.Stage == NpcBrowserLoadStage.IndexingTextureArchives)
            {
                TextureRegistration = Assert.Single(ResourceRegistry.Instance.GetRegistrations().Where(
                    registration => !_before.Contains(registration) &&
                                    registration.Resource.ResourceName == nameof(NifTextureResolver)));
            }
        }

        /// <summary>Checks that the factory's actual resources are no longer retained.</summary>
        /// <param name="expectTexture">Whether texture creation completed before the callback failure.</param>
        internal void AssertRetired(bool expectTexture)
        {
            Assert.NotNull(MeshReader);
            using var reopened = ArchiveHandleRegistry.Shared.Acquire(archive);
            Assert.NotSame(MeshReader, reopened.Reader);
            Assert.Equal(new byte[] { 1, 2, 3 }, reopened.Reader.ReadFile("meshes\\fixture.nif"));
            if (expectTexture)
            {
                Assert.NotNull(TextureRegistration);
                Assert.DoesNotContain(TextureRegistration, ResourceRegistry.Instance.GetRegistrations());
            }
            else
            {
                Assert.Null(TextureRegistration);
            }
        }
    }
}
