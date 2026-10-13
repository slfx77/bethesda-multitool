using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Brotherhood of Steel level preview's source (BoS level plan, slice S6) over the S4 and S5 synthetic levels,
///     mounted as an opened source's file system and tree: the level file and its level clump are claimed by content, a
///     master table, a texture clump and a level without its clump or its world are not (each with its reason), the reads
///     are bounded and stay beside the level, and the presented document is the reader's own turned +Y up, admitted by the
///     presenter's pose stage. Every expected figure comes from a direct read of the same files by the scene reader
///     (<see cref="BosLevelSceneTestSupport" />), never from the code under test.
/// </summary>
public sealed class BosLevelPreviewSourceTests
{
    private const string LevelFile = BosLevelSceneFixture.DataFilePath;
    private const string LevelClump = BosLevelSceneFixture.LevelClumpPath;
    private const string TextureClump = BosLevelSceneFixture.TextureClumpPath;
    private const float Tolerance = 1e-3f;

    /// <summary>
    ///     ⚑ The PS2 level file is a candidate and passes the content gate; its preview is the direct read's document: the
    ///     long name, the console, every drawn element node and its triangles, and the diagnostics in order. The presented
    ///     document declares no layer set and no basis, its markers node is not drawn, and the presenter's pose stage admits
    ///     it. ⛔ Control: the same stage refuses the reader's own document (layer sets and a +Z-up basis).
    /// </summary>
    [Fact]
    public async Task ALevelFileIsClaimedAndPresentsTheReadersDocument()
    {
        var files = BosLevelSceneFixture.Files();
        using var session = Session(files, out _);
        var node = Leaf(session, LevelFile);
        var direct = BosLevelSceneTestSupport.Read(files, purpose: ModelReadPurpose.Preview).Document;

        Assert.True(BosLevelPreviewSource.IsCandidate(node));
        Assert.True(BosLevelPreviewSource.CanPreview(session, node, TestContext.Current.CancellationToken));
        var preview = await BosLevelPreviewSource.PrepareAsync(session, node, TestContext.Current.CancellationToken);

        Assert.Null(preview.Reason);
        Assert.Same(node, preview.DataFile);
        var presentation = Assert.IsType<NativeDocumentLoweringResult>(preview.Presentation);
        Assert.Equal((BosLevelSceneFixture.LongName, "PS2"), (preview.LevelName, preview.Platform));
        Assert.Equal(ElementTotals(direct), ElementTotals(presentation.Document));
        Assert.Equal(direct.Diagnostics.Select(static row => row.Code), preview.Diagnostics.Select(static row => row.Code));
        Assert.Empty(presentation.Document.LayerSets);
        Assert.Null(presentation.Document.SourceBasis);
        var markers = MarkersNodeName(direct);
        Assert.DoesNotContain(presentation.Document.Nodes, candidate => candidate.Name == markers && candidate.Visible);
        Assert.Contains(SceneLayerSetId("markers"), presentation.HiddenLayerSets);

        _ = new ScenePoseEvaluator(presentation.Document, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(() => new ScenePoseEvaluator(direct, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     ⚑ The presented bounds are the direct read's drawn geometry turned from +Z up to +Y up by (x, y, z) to (x, z, -y),
    ///     the cardinal turn Shared's GLB writer makes for the same declaration. ⛔ Control: the synthetic level's height
    ///     range differs from its north-south range, so presenting it unturned would fail every assertion on y and z.
    /// </summary>
    [Fact]
    public async Task ThePresentedBoundsAreTheLevelTurnedUpright()
    {
        var files = BosLevelSceneFixture.Files();
        using var session = Session(files, out _);
        var direct = BosLevelSceneTestSupport.Read(files, purpose: ModelReadPurpose.Preview).Document;
        var (minimum, maximum) = DrawnExtents(direct);

        var preview = await BosLevelPreviewSource.PrepareAsync(session, Leaf(session, LevelFile),
            TestContext.Current.CancellationToken);

        var bounds = Assert.IsType<Bounds3>(preview.Bounds);
        AssertClose(new Vector3(minimum.X, minimum.Z, -maximum.Y), bounds.Minimum);
        AssertClose(new Vector3(maximum.X, maximum.Z, -minimum.Y), bounds.Maximum);
        Assert.True(MathF.Abs((maximum.Y - minimum.Y) - (maximum.Z - minimum.Z)) > 1f,
            "the control needs a level whose height range differs from its north-south range");
    }

    /// <summary>⚑ The level clump routes to its level file and previews the same level; the selection stays the clump.</summary>
    [Fact]
    public async Task TheLevelClumpRoutesToItsLevelFile()
    {
        using var session = Session(BosLevelSceneFixture.Files(), out _);
        var clump = Leaf(session, LevelClump);
        var levelFile = Leaf(session, LevelFile);

        Assert.True(BosLevelPreviewSource.IsCandidate(clump));
        Assert.Same(levelFile, BosLevelPreviewSource.DataFileNode(clump));
        Assert.True(BosLevelPreviewSource.CanPreview(session, clump, TestContext.Current.CancellationToken));
        var fromClump = await BosLevelPreviewSource.PrepareAsync(session, clump, TestContext.Current.CancellationToken);
        var fromFile = await BosLevelPreviewSource.PrepareAsync(session, levelFile, TestContext.Current.CancellationToken);

        Assert.Same(clump, fromClump.Node);
        Assert.Same(levelFile, fromClump.DataFile);
        Assert.Equal(ElementTotals(fromFile.Document!), ElementTotals(fromClump.Document!));
    }

    /// <summary>
    ///     ⚑ A master table is not claimed: ALL.DDF has no clump of its stem, so routing never sends it, and the content gate
    ///     refuses it by its level records. ⛔ Control: a two-record table under a level's own name, beside a level clump,
    ///     passes the name gate and is still refused by content.
    /// </summary>
    [Fact]
    public async Task AMasterTableIsNotClaimed()
    {
        var files = BosLevelSceneFixture.Files(levelRecords: 2);
        files["DATA/ALL.DDF"] = BosLevelSceneFixture.DataFile(levelRecords: 2);
        using var session = Session(files, out _);
        var master = Leaf(session, "DATA/ALL.DDF");
        var disguised = Leaf(session, LevelFile);

        Assert.False(BosLevelPreviewSource.IsCandidate(master));
        Assert.False(BosLevelPreviewSource.CanPreview(session, master, TestContext.Current.CancellationToken));
        Assert.True(BosLevelPreviewSource.IsCandidate(disguised));
        Assert.False(BosLevelPreviewSource.CanPreview(session, disguised, TestContext.Current.CancellationToken));
        var preview = await BosLevelPreviewSource.PrepareAsync(session, disguised, TestContext.Current.CancellationToken);

        Assert.Null(preview.Presentation);
        Assert.Contains("master table, not a level (2 level records", preview.Reason, StringComparison.Ordinal);
    }

    /// <summary>⚑ A texture clump names no level file: it is not a candidate, not claimed, and nothing is read for it.</summary>
    [Fact]
    public async Task ATextureClumpIsNotClaimedAndNothingIsRead()
    {
        using var session = Session(BosLevelSceneFixture.Files(), out var fileSystem);
        var node = Leaf(session, TextureClump);

        Assert.False(BosLevelPreviewSource.IsCandidate(node));
        Assert.Null(BosLevelPreviewSource.DataFileNode(node));
        Assert.False(BosLevelPreviewSource.CanPreview(session, node, TestContext.Current.CancellationToken));
        var preview = await BosLevelPreviewSource.PrepareAsync(session, node, TestContext.Current.CancellationToken);

        Assert.Null(preview.Presentation);
        Assert.False(string.IsNullOrEmpty(preview.Reason));
        Assert.Empty(fileSystem.Reads);
    }

    /// <summary>
    ///     ⚑ A level file without its level clump is not a candidate, and preparing it anyway states why after reading the
    ///     level file alone, within its 1 MiB bound.
    /// </summary>
    [Fact]
    public async Task AMissingLevelClumpIsAReason()
    {
        var files = BosLevelSceneFixture.Files();
        files.Remove(LevelClump);
        using var session = Session(files, out var fileSystem);
        var node = Leaf(session, LevelFile);

        Assert.False(BosLevelPreviewSource.IsCandidate(node));
        var preview = await BosLevelPreviewSource.PrepareAsync(session, node, TestContext.Current.CancellationToken);

        Assert.Null(preview.Presentation);
        Assert.Equal("TST.CLP: not found beside TST.DDF; the level's world is a section of its own clump", preview.Reason);
        var read = Assert.Single(fileSystem.Budgets);
        Assert.Equal((VfsPath.Normalize(LevelFile), (long)BosLevelPreviewSource.MaximumDataFileBytes), (read.Key, read.Value));
    }

    /// <summary>
    ///     ⚑ An Xbox level previews from its lower-case <c>resx</c> tree on the Xbox console; the Xbox disc's LAB_2b case, a
    ///     level clump without the world, passes the name gate and is declined by content with the world's tag.
    /// </summary>
    [Fact]
    public async Task AnXboxLevelPreviewsAndOneWithoutItsWorldIsDeclined()
    {
        var files = BosLevelSceneXboxFixture.Files();
        using var session = Session(files, out _);
        var preview = await BosLevelPreviewSource.PrepareAsync(session, Leaf(session, BosLevelSceneXboxFixture.DataFilePath),
            TestContext.Current.CancellationToken);
        var direct = BosLevelSceneTestSupport.Read(files, BosLevelSceneXboxFixture.DataFilePath, ModelReadPurpose.Preview)
            .Document;

        Assert.Null(preview.Reason);
        Assert.Equal((BosLevelSceneXboxFixture.LongName, "Xbox"), (preview.LevelName, preview.Platform));
        Assert.Equal(ElementTotals(direct), ElementTotals(preview.Document!));

        using var worldless = Session(BosLevelSceneXboxFixture.Files(withWorld: false), out _);
        var levelFile = Leaf(worldless, BosLevelSceneXboxFixture.DataFilePath);
        Assert.True(BosLevelPreviewSource.IsCandidate(levelFile));
        Assert.False(BosLevelPreviewSource.CanPreview(worldless, levelFile, TestContext.Current.CancellationToken));
        var declined = await BosLevelPreviewSource.PrepareAsync(worldless, levelFile, TestContext.Current.CancellationToken);
        Assert.Null(declined.Presentation);
        Assert.Contains($"tag 0x{BosLevelFixture.WorldTag:X8}) is not a section of TSX.clp", declined.Reason,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ Every read is bounded and beside the level: the level file within 1 MiB, the level and texture clumps within the
    ///     clump bound, nothing else (the absent global clumps are looked up in the tree, never read). The level clump the
    ///     content gate read whole is served to the reader from those bytes, so it is read once.
    /// </summary>
    [Fact]
    public async Task ReadsAreBoundedAndTheLevelClumpIsReadOnce()
    {
        using var session = Session(BosLevelSceneFixture.Files(), out var fileSystem);

        var preview = await BosLevelPreviewSource.PrepareAsync(session, Leaf(session, LevelFile),
            TestContext.Current.CancellationToken);

        Assert.NotNull(preview.Presentation);
        Assert.Equal(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [VfsPath.Normalize(LevelFile)] = BosLevelPreviewSource.MaximumDataFileBytes,
            [VfsPath.Normalize(LevelClump)] = BosLevelPreviewSource.MaximumClumpBytes,
            [VfsPath.Normalize(TextureClump)] = BosLevelPreviewSource.MaximumClumpBytes
        }, fileSystem.Budgets.ToDictionary(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(1, fileSystem.Reads[VfsPath.Normalize(LevelClump)]);
    }

    /// <summary>⚑ The first view looks down at the level from above its south side (presented +Z), pivoting on its center.</summary>
    [Fact]
    public void TheFirstViewLooksDownFromTheSouth()
    {
        var bounds = new Bounds3(new Vector3(-100, 0, -50), new Vector3(100, 20, 50));

        var camera = BosLevelPreviewSource.FrameCamera(bounds, 16f / 9f);

        Assert.Equal(bounds.Center, camera.Pivot);
        Assert.True(camera.Pose.Position.Y > bounds.Maximum.Y, "the eye is above the level");
        Assert.True(camera.Pose.Position.Z > bounds.Center.Z, "the eye is south of the level's center");
    }

    /// <summary>
    ///     ⚑ Every caption the level preview and the shared native document panel show is authored in English with no em or
    ///     en dash, and formats with the arguments the pane passes (the notes' two keyed lines included).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">How many format arguments the pane passes.</param>
    [Theory]
    [InlineData("BosLevel_Reading", 1)]
    [InlineData("BosLevel_Ready", 6)]
    [InlineData("BosLevel_Unsupported", 2)]
    [InlineData("BosLevel_Unavailable", 1)]
    [InlineData("BosLevel_Failed", 1)]
    [InlineData(BosLevelPreviewNotes.HiddenLayersKey, 2)]
    [InlineData(BosLevelPreviewNotes.MoreNotesKey, 1)]
    [InlineData("NativeDocument_Status.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("NativeDocument_Notes.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    public void TheLevelCaptionsAreAuthoredAndFormat(string key, int arguments)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        var values = Enumerable.Range(1, arguments).Select(static value => (object)value).ToArray();
        var formatted = string.Format(CultureInfo.InvariantCulture, text, values);
        Assert.False(string.IsNullOrWhiteSpace(formatted), key);
    }

    /// <summary>The level's drawn element nodes and the triangles their meshes index.</summary>
    private static (int Elements, long Triangles) ElementTotals(ModelDocument document)
    {
        var elements = 0;
        long triangles = 0;
        foreach (var node in document.Nodes)
        {
            if (!node.Visible || node.MeshIndex is not { } mesh ||
                !node.Name.StartsWith("element:", StringComparison.Ordinal))
            {
                continue;
            }

            elements++;
            triangles += document.Meshes[mesh].Primitives.Sum(static primitive => (long)primitive.Indices.Count / 3);
        }

        Assert.True(elements > 0, "the level draws no element");
        return (elements, triangles);
    }

    /// <summary>
    ///     The world-space extents of every indexed vertex of the reader's document (its own +Z-up frame), as Shared's preview
    ///     bounds measure them (unreferenced vertices are not framed).
    /// </summary>
    private static (Vector3 Minimum, Vector3 Maximum) DrawnExtents(ModelDocument document)
    {
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        for (var index = 0; index < document.Nodes.Count; index++)
        {
            if (document.Nodes[index].MeshIndex is not { } mesh)
            {
                continue;
            }

            var world = BosLevelSceneTestSupport.World(document, index);
            foreach (var primitive in document.Meshes[mesh].Primitives)
            {
                foreach (var vertex in primitive.Indices)
                {
                    var position = Vector3.Transform(primitive.Vertices[vertex].Position, world);
                    minimum = Vector3.Min(minimum, position);
                    maximum = Vector3.Max(maximum, position);
                }
            }
        }

        return (minimum, maximum);
    }

    /// <summary>The name of the reader's markers node: the one member of its <c>scene.markers</c> set.</summary>
    private static string MarkersNodeName(ModelDocument document)
    {
        var markers = Assert.Single(document.LayerSets, static set => set.Id == SceneLayerSetId("markers"));
        return document.Nodes[Assert.Single(markers.Members)].Name;
    }

    /// <summary>A conventional scene layer set's identity.</summary>
    private static string SceneLayerSetId(string kind) => "scene." + kind;

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }

    /// <summary>Mounts the files as an opened source: a recording file system and the tree Explore builds over it.</summary>
    private static AssetBrowseSession Session(Dictionary<string, byte[]> files, out RecordingFileSystem fileSystem)
    {
        fileSystem = new RecordingFileSystem(files);
        return new AssetBrowseSession(fileSystem, "synthetic", "synthetic", AssetTreeBuilder.Build(fileSystem, "synthetic"));
    }

    /// <summary>The builder's own node for a <c>/</c>-separated path.</summary>
    private static AssetNode Leaf(AssetBrowseSession session, string path)
    {
        var node = session.Root;
        foreach (var segment in path.Split('/'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    /// <summary>
    ///     An in-memory file system that records every payload read with its bound. Its label names no directory, so no
    ///     node is a loose file and every clump is served by a bounded read.
    /// </summary>
    private sealed class RecordingFileSystem : IGameFileSystem
    {
        private readonly Dictionary<string, byte[]> _files;

        public RecordingFileSystem(Dictionary<string, byte[]> files)
        {
            _files = files.ToDictionary(static pair => VfsPath.Normalize(pair.Key), static pair => pair.Value,
                StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The bound of the last read of each path.</summary>
        internal ConcurrentDictionary<string, long> Budgets { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>How many times each path was read.</summary>
        internal ConcurrentDictionary<string, int> Reads { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <inheritdoc />
        public string Label => "in-memory BoS level <synthetic>";

        /// <inheritdoc />
        public bool Exists(string path) => _files.ContainsKey(VfsPath.Normalize(path));

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path)
        {
            var normalized = VfsPath.Normalize(path);
            return _files.TryGetValue(normalized, out var bytes) ? new GameFileEntry(normalized, bytes.Length, Label) : null;
        }

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => TryReadAllBytesBounded(path, long.MaxValue)?.Data;

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            var normalized = VfsPath.Normalize(path);
            Budgets[normalized] = maximumBytes;
            Reads.AddOrUpdate(normalized, 1, static (_, count) => count + 1);
            return _files.TryGetValue(normalized, out var bytes) && bytes.Length <= maximumBytes
                ? new GameFileReadResult(new GameFileEntry(normalized, bytes.Length, Label), bytes.ToArray())
                : null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
            return _files.Where(pair => VfsPath.MatchesPrefix(pair.Key, normalized))
                .Select(pair => new GameFileEntry(pair.Key, pair.Value.Length, Label)).ToList();
        }

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            var all = EnumerateFiles(prefix).ToList();
            return new GameFileEnumerationPage(all.Take(maximumEntries).ToList(), all.Count > maximumEntries);
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
