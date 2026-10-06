using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Images;
using Slfx77.Multitool.Media.Processing.Tools;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Opt-in real BMT reader to production package evidence; never locates or launches Blender.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifHalfPackageNativeFixtureTests
{
    private static readonly string[] InputIds = ["model", "imageA", "imageB"];
    private static readonly string[] VirtualPaths = ["meshes/half-native/normal-pair.nif",
        "textures/half-native/half-a.dds", "textures/half-native/half-b.dds"];
    private static readonly string[] InputMembers = ["schema", "id", "modelSourceId", "fileSystemLayer", "game", "gameEvidence", "files"];
    private static readonly string[] FileMembers = ["id", "path", "virtualPath", "byteLength", "sha256"];
    private static readonly string[] ShapeNames = ["ShapeA", "ShapeB"];
    private static readonly int[] RootChildren = [1, 2];
    private static readonly int[] SceneRoots = [0];
    private static readonly int[] TriangleIndices = [0, 1, 2, 1, 3, 2];
    private static readonly Vector3[] Positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY, new(1, 1, 0)];
    private static readonly Vector2[] TexCoords = [Vector2.Zero, Vector2.UnitX, Vector2.UnitY, Vector2.One];
    private static readonly string[] SelectedHashes = ["53832299fb90e24811cd4df701049e66b9ffe68cf7548e22813434881cdcb317",
        "6b849d515487298ec03e402f572711454935706d3964294bf9749487b0b97a31"];
    private static readonly Type[] AssemblyAnchors = [typeof(NifHalfPackageNativeFixtureTests), typeof(NifModelReader),
        typeof(ModelDocument), typeof(DdsImageDecoder), typeof(ExternalToolVersionProbe), typeof(ModelBlendWriter), typeof(DdxParser)];

    /// <summary>Reads three pinned literal original inputs and preserves the actual returned document through package writing.</summary>
    [Fact(Explicit = true)]
    public async Task ProduceActualReaderPackage()
    {
        var inputPath = Environment.GetEnvironmentVariable("BMT_HALF_NATIVE_INPUTS");
        var outputPath = Environment.GetEnvironmentVariable("BMT_HALF_NATIVE_OUTPUT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(inputPath) || string.IsNullOrWhiteSpace(outputPath),
            "Set BMT_HALF_NATIVE_INPUTS and a fresh BMT_HALF_NATIVE_OUTPUT directory; root must opt into this explicit test.");
        Assert.NotNull(inputPath);
        Assert.NotNull(outputPath);
        Assert.True(Path.IsPathFullyQualified(inputPath) && Path.IsPathFullyQualified(outputPath));
        inputPath = Path.GetFullPath(inputPath);
        outputPath = Path.GetFullPath(outputPath);
        RequirePlainPath(inputPath);
        RequirePlainPath(Path.GetDirectoryName(outputPath)!);
        Assert.False(Directory.Exists(outputPath) || File.Exists(outputPath), "Preserve previous evidence.");
        var token = TestContext.Current.CancellationToken;
        var inputBytes = await ReadBoundedAsync(inputPath, 1024 * 1024, token);
        using var inputs = JsonDocument.Parse(inputBytes);
        var root = inputs.RootElement;
        AssertMembers(root, InputMembers);
        Assert.Equal("bmt.half-reader-inputs/1", root.GetProperty("schema").GetString());
        Assert.Equal("normal-pair-dxgi10", root.GetProperty("id").GetString());
        Assert.Equal("bmt-half-native-fixture", root.GetProperty("modelSourceId").GetString());
        Assert.Equal("half-native-literal-layer", root.GetProperty("fileSystemLayer").GetString());
        Assert.Equal("fnv", root.GetProperty("game").GetString());
        Assert.Equal("synthetic-half-native-fixture", root.GetProperty("gameEvidence").GetString());
        var rows = root.GetProperty("files").EnumerateArray().ToArray();
        Assert.Equal(3, rows.Length);
        var originals = new byte[3][];
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            AssertMembers(row, FileMembers);
            Assert.Equal(InputIds[index], row.GetProperty("id").GetString());
            Assert.Equal(VirtualPaths[index], row.GetProperty("virtualPath").GetString());
            var path = Path.GetFullPath(row.GetProperty("path").GetString()!);
            Assert.True(Path.IsPathFullyQualified(row.GetProperty("path").GetString()!));
            Assert.Equal(Path.GetDirectoryName(inputPath), Path.GetDirectoryName(path), ignoreCase: true);
            Assert.True(paths.Add(path), "Original paths must be distinct.");
            RequirePlainPath(path);
            originals[index] = await ReadBoundedAsync(path, 65536, token);
            Assert.Equal(row.GetProperty("byteLength").GetInt32(), originals[index].Length);
            Assert.Equal(row.GetProperty("sha256").GetString(), Hash(originals[index]));
        }
        var assemblyBefore = await AssembliesAsync(token);
        Directory.CreateDirectory(outputPath);
        var startedPath = Path.Combine(outputPath, "started.json");
        await WriteStartAsync(startedPath, inputPath, Hash(inputBytes), token);
        var source = new InMemoryAssetSource("bmt-half-native-fixture");
        var item = new ModelSourceItem(source, source.Add(VirtualPaths[0], originals[0]));
        var fileSystem = new NifHalfFixtureFileSystem((VirtualPaths[1], originals[1]), (VirtualPaths[2], originals[2]));
        var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label, maximumTextureBytes: 65536);
        var companionId = companions.Id; // Captured before Read, never inferred from the returned document.
        var cache = new NifModelReadCache(65536);
        ModelDocument document;
        byte[] originalDump;
        long accounted;
        try
        {
            using var input = new MemoryStream(originals[0], false);
            var options = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [BethesdaModelRegistration.GameOption] = "fnv",
                [BethesdaModelRegistration.GameEvidenceOption] = "synthetic-half-native-fixture"
            };
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata,
                options, companions.ResolveAsync, ModelReadPurpose.Conversion);
            document = new NifModelReader().Read(item, context, token).Document;
            AssertDocument(document, companionId, rows);
            Assert.Equal(2, fileSystem.Reads);
            Assert.Equal(2, cache.Digests.Count);
            foreach (var pair in cache.Digests)
            {
                var imageIndex = pair.Key.Path == VirtualPaths[1] ? 0 : 1;
                Assert.Equal(VirtualPaths[imageIndex + 1], pair.Key.Path);
                Assert.Equal((imageIndex + 1).ToString(CultureInfo.InvariantCulture), pair.Key.OccurrenceId);
                Assert.Equal(companionId, pair.Key.SourceId);
                Assert.Equal(rows[imageIndex + 1].GetProperty("sha256").GetString(), pair.Value);
            }
            accounted = cache.AccountedBytes;
            Assert.Equal(1278L, accounted);
            originalDump = Dump(document, token);
        }
        finally
        {
            await companions.DisposeAsync();
            await cache.DisposeAsync();
            await source.DisposeAsync();
        }
        Assert.True(fileSystem.IsDisposed);
        Assert.Equal(0, cache.AccountedBytes);
        Assert.Empty(cache.Digests);
        foreach (var bytes in originals)
        {
            Array.Clear(bytes);
        }
        AssertDocument(document, companionId, rows);
        Assert.Equal(originalDump, Dump(document, token));
        var originalPath = Path.Combine(outputPath, "original.json");
        await WriteNewAsync(originalPath, originalDump, token);
        var writer = new ModelBlendWriter(new ExternalToolSettings(Path.Combine(outputPath, "unused-external-tools.json")));
        var environment = ModelBlendWriter.PreflightPackage(new Dictionary<string, string>(StringComparer.Ordinal), token);
        var plan = writer.Plan(document, environment,
            new ModelConvertOptions("blend", layers: new ModelLayerSelection(ModelLayerSelectionMode.Default)), token);
        var packagePath = Path.Combine(outputPath, "package.zip");
        await ModelBlendWriter.WritePackageAsync(plan, packagePath, token);
        Assert.InRange(new FileInfo(packagePath).Length, 1L, 16L * 1024 * 1024);
        Assert.False(File.Exists(Path.Combine(outputPath, "unused-external-tools.json")));
        Assert.Equal(0, fileSystem.AfterDisposalCalls);
        Assert.Equal(2, fileSystem.Reads);
        AssertDocument(document, companionId, rows);
        Assert.Equal(originalDump, Dump(document, token));
        for (var index = 0; index < rows.Length; index++)
        {
            var bytes = await ReadBoundedAsync(rows[index].GetProperty("path").GetString()!, 65536, token);
            Assert.Equal(rows[index].GetProperty("sha256").GetString(), Hash(bytes));
        }
        Assert.Equal(inputBytes, await ReadBoundedAsync(inputPath, 1024 * 1024, token));
        var assemblyAfter = await AssembliesAsync(token);
        Assert.Equal(assemblyBefore, assemblyAfter);
        await WriteReceiptAsync(Path.Combine(outputPath, "producer.json"), inputPath, Hash(inputBytes), rows,
            document, companionId, accounted, packagePath, originalPath, assemblyAfter, token);
        Console.WriteLine("BMT_HALF_READER_PRODUCER_COMPLETED");
    }

    /// <summary>Checks literal source placements and image metadata without using the writer's output as expectations.</summary>
    private static void AssertDocument(ModelDocument document, string companionId, IReadOnlyList<JsonElement> rows)
    {
        Assert.Equal("AssetReference { SourceId = bmt-half-native-fixture, Path = meshes/half-native/normal-pair.nif }", document.SourceIdentity);
        Assert.NotNull(document.SourceProvenance);
        Assert.Equal(VirtualPaths[0], document.SourceProvenance.RelativePath);
        Assert.Equal(rows[0].GetProperty("sha256").GetString(), document.SourceProvenance.Sha256);
        Assert.Equal(3, document.Nodes.Count);
        Assert.Equal(2, document.Meshes.Count);
        Assert.Equal(2, document.Materials.Count);
        Assert.Equal(2, document.Images.Count);
        Assert.Empty(document.Animations);
        Assert.Empty(document.Skins);
        Assert.Empty(document.Cameras);
        Assert.Empty(document.LayerSets);
        Assert.Equal(SceneRoots, Assert.Single(document.Scenes).RootNodeIndices);
        Assert.NotNull(document.Units);
        Assert.NotNull(document.SourceBasis);
        Assert.Equal(1.0 / 69.99125, document.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, document.Units.Provenance);
        Assert.Contains("bmt.game=fnv (synthetic-half-native-fixture)", document.Units.Evidence, StringComparison.Ordinal);
        Assert.Equal(Vector3.UnitZ, document.SourceBasis.Up);
        Assert.Equal(Vector3.UnitY, document.SourceBasis.Forward);
        Assert.Equal(SceneHandedness.RightHanded, document.SourceBasis.Handedness);
        Assert.False(document.SourceBasis.NormalizedByReader);
        Assert.Equal(SceneValueProvenance.Assumed, document.SourceBasis.Provenance);
        Assert.Equal("Root", document.Nodes[0].Name);
        Assert.Equal(Matrix4x4.Identity, document.Nodes[0].LocalTransform);
        Assert.Null(document.Nodes[0].MeshIndex);
        Assert.Equal(RootChildren, document.Nodes[0].Children);
        var sampler = Assert.Single(document.Samplers);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat), sampler);
        for (var index = 0; index < 2; index++)
        {
            var node = document.Nodes[index + 1];
            Assert.Equal(ShapeNames[index], node.Name);
            Assert.Equal(Matrix4x4.CreateTranslation(index * 2, 0, 0), node.LocalTransform);
            Assert.Equal(index, node.MeshIndex);
            Assert.Empty(node.Children);
            var primitive = Assert.Single(document.Meshes[index].Primitives);
            Assert.Equal(index, primitive.MaterialIndex);
            Assert.Equal(TriangleIndices, primitive.Indices);
            Assert.Equal(4, primitive.Vertices.Count);
            for (var vertex = 0; vertex < 4; vertex++)
            {
                Assert.Equal(Positions[vertex], primitive.Vertices[vertex].Position);
                Assert.Equal(Vector3.UnitZ, primitive.Vertices[vertex].Normal);
                Assert.Equal(TexCoords[vertex], primitive.Vertices[vertex].TexCoord);
            }
            var layer = Assert.Single(document.Materials[index].Layers);
            Assert.Equal(SceneTextureLayerRole.Normal, layer.Role);
            Assert.Equal(new SceneTextureBinding(index, 0), layer.Binding);
            Assert.NotNull(document.Materials[index].Source);
            Assert.Null(document.Materials[index].Source!.RequiredPreparation);
            Assert.NotNull(document.Materials[index].NormalGreen);
            Assert.Equal(SceneNormalGreen.Down, document.Materials[index].NormalGreen!.Green);
            Assert.Equal(SceneValueProvenance.Assumed, document.Materials[index].NormalGreen!.Provenance);
            var image = document.Images[index];
            Assert.Equal(VirtualPaths[index + 1], image.Name);
            var imageSource = Assert.IsType<SceneImageSource>(image.Source);
            Assert.Equal(SceneImageOrigin.SourceReference, imageSource.Origin);
            Assert.Equal("dds", imageSource.Container);
            var original = Assert.IsType<SceneImagePayload>(imageSource.Original);
            Assert.Equal(212, original.ByteLength);
            Assert.Equal(rows[index + 1].GetProperty("sha256").GetString(), original.Sha256);
            Assert.Equal(original.Sha256, Hash(original.CopyContent()));
            var location = Assert.IsType<SceneSourceLocation>(imageSource.Location);
            Assert.Equal(companionId, location.SourceIdentity);
            Assert.Null(location.ElementIdentity);
            Assert.Null(location.ByteOffset);
            Assert.Null(location.ByteLength);
            Assert.NotNull(location.AssetReference);
            Assert.Equal(companionId, location.AssetReference.SourceId);
            Assert.Equal(VirtualPaths[index + 1], location.AssetReference.Path);
            Assert.Equal((index + 1).ToString(CultureInfo.InvariantCulture), location.AssetReference.OccurrenceId);
            AssertDescriptor(imageSource.Descriptor, false);
            var selected = Assert.IsType<SceneStandardImagePayload>(imageSource.StandardPayload);
            AssertDescriptor(selected.Descriptor, true);
            Assert.Equal("exr", selected.Payload.Container);
            Assert.Equal(427, selected.Payload.ByteLength);
            Assert.Equal(SelectedHashes[index], selected.Payload.Sha256);
            Assert.Equal(SelectedHashes[index], Hash(selected.Payload.CopyContent()));
            Assert.Null(imageSource.Derivation);
            Assert.Empty(imageSource.DisplayTransforms);
            AssertTextureFacts(document, index, companionId, original.Sha256);
        }
    }

    /// <summary>Checks source requests, numeric-domain retention and the adapter's deliberately unqualified native claim.</summary>
    private static void AssertTextureFacts(ModelDocument document, int index, string companionId, string originalHash)
    {
        var row = Assert.Single(document.NativeStates, value => value.Kind == "bmt.nif.texture" &&
            value.Target.Kind == SceneElementKind.Image && value.Target.Index == index);
        Assert.NotNull(row.SourceLocation);
        Assert.Equal(document.Images[index].Source!.Location!.AssetReference, row.SourceLocation.AssetReference);
        Assert.Equal(companionId, row.SourceLocation.SourceIdentity);
        using var payload = JsonDocument.Parse(row.PayloadJson);
        var root = payload.RootElement;
        Assert.Equal(1, root.GetProperty("requestCount").GetInt32());
        var request = Assert.Single(root.GetProperty("requests").EnumerateArray());
        Assert.Equal(VirtualPaths[index + 1], request.GetProperty("authored").GetString());
        Assert.Equal("Normal", request.GetProperty("role").GetString());
        Assert.Equal(index == 0 ? 4 : 8, request.GetProperty("sourceBlock").GetInt32());
        Assert.Equal("BSShaderTextureSet", request.GetProperty("sourceType").GetString());
        var resolution = root.GetProperty("resolution");
        Assert.Equal("resolved", resolution.GetProperty("outcome").GetString());
        Assert.Equal(companionId, resolution.GetProperty("sourceId").GetString());
        Assert.Equal(VirtualPaths[index + 1], resolution.GetProperty("path").GetString());
        Assert.Equal("half-native-literal-layer", resolution.GetProperty("provenance").GetString());
        Assert.Equal(originalHash, resolution.GetProperty("sha256").GetString());
        Assert.Equal(212, resolution.GetProperty("bytes").GetInt32());
        Assert.False(resolution.GetProperty("extensionFallback").GetBoolean());
        Assert.Equal(JsonValueKind.Null, resolution.GetProperty("basenameRetry").ValueKind);
        var fallback = root.GetProperty("dds").GetProperty("halfFallback");
        Assert.Equal("finite-half-standard-payload", fallback.GetProperty("status").GetString());
        Assert.Equal(SelectedHashes[index], fallback.GetProperty("outputSha256").GetString());
        Assert.Equal(427, fallback.GetProperty("outputBytes").GetInt32());
        Assert.False(fallback.GetProperty("nativePixelsQualified").GetBoolean());
        var domain = Assert.Single(document.NativeStates, value => value.Kind == "bmt.nif.texture-domain" &&
            value.Target.Kind == SceneElementKind.Image && value.Target.Index == index);
        using var domainPayload = JsonDocument.Parse(domain.PayloadJson);
        Assert.Equal("R16G16B16A16_FLOAT", domainPayload.RootElement.GetProperty("format").GetString());
        Assert.Equal("float", domainPayload.RootElement.GetProperty("domain").GetString());
        Assert.Equal("none", domainPayload.RootElement.GetProperty("compression").GetString());
        Assert.False(domainPayload.RootElement.GetProperty("srgb").GetBoolean());
    }

    /// <summary>Separates Unknown original color/alpha/mip evidence from the validated selected representation.</summary>
    private static void AssertDescriptor(SceneTextureDescriptor descriptor, bool selected)
    {
        Assert.Equal(4, descriptor.Width);
        Assert.Equal(2, descriptor.Height);
        Assert.Equal(SceneTextureChannels.Rgba, descriptor.Channels);
        Assert.Equal(64d, descriptor.BitsPerPixel);
        Assert.Null(descriptor.Depth);
        if (selected)
        {
            Assert.Null(descriptor.ArrayLayers);
            Assert.Null(descriptor.Compression);
        }
        else
        {
            Assert.Equal(1, descriptor.ArrayLayers);
            Assert.Equal("none", descriptor.Compression);
        }
        Assert.Equal(false, descriptor.IsCube);
        Assert.Equal("linear", descriptor.Layout);
        Assert.Equal(SceneColorSpace.Unknown, descriptor.ColorSpace);
        Assert.Equal(SceneValueProvenance.Unknown, descriptor.ColorSpaceProvenance);
        Assert.Null(descriptor.ColorSpaceEvidence);
        Assert.Equal(selected ? "OpenEXR" : "DXGI", descriptor.PixelFormatNamespace);
        Assert.Equal(selected ? "HALF" : "10", descriptor.PixelFormatCode);
        Assert.Equal(selected ? SceneAlphaMeaning.Straight : SceneAlphaMeaning.Unknown, descriptor.AlphaMeaning);
        Assert.Equal(selected ? SceneTextureMipPresence.Authored : SceneTextureMipPresence.Unknown,
            Assert.Single(descriptor.MipLevels).Presence);
    }

    /// <summary>Serializes the immutable writer input through the supported non-reflection source-dump writer.</summary>
    private static byte[] Dump(ModelDocument document, CancellationToken token)
    {
        using var memory = new NifHalfFixtureDumpStream();
        ModelDocumentJsonWriter.Write(memory, document, token);
        Assert.InRange(memory.Length, 1L, 4L * 1024 * 1024);
        return memory.CopyContent();
    }

    /// <summary>Rejects duplicate, extra or absent JSON members before trusting named fields.</summary>
    private static void AssertMembers(JsonElement value, IReadOnlyList<string> expected)
    {
        var actual = value.EnumerateObject().Select(static property => property.Name).ToArray();
        Assert.Equal(expected.Count, actual.Length);
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    /// <summary>Rejects reparse points on every existing source or output-parent component.</summary>
    private static void RequirePlainPath(string path)
    {
        var current = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(current))
        {
            Assert.False((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0, "Reparse paths are outside this fixture.");
            current = Path.GetDirectoryName(current);
        }
    }

    /// <summary>Reads a small immutable input through an open handle after checking its length, with cancellation.</summary>
    private static async Task<byte[]> ReadBoundedAsync(string path, int maximum, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        Assert.InRange(stream.Length, 1L, maximum);
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token);
        Assert.Equal(stream.Length, stream.Position);
        return bytes;
    }

    /// <summary>Hashes immutable content without changing it.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Hashes a bounded existing assembly or produced artifact without a whole-file memory copy.</summary>
    private static async Task<string> HashFileAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        Assert.InRange(stream.Length, 1L, 128L * 1024 * 1024);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
    }

    /// <summary>Captures the actual loaded assemblies of the reader, writer and codec dependency types.</summary>
    private static async Task<(string Name, string Path, string Hash, long Bytes, Guid Mvid)[]> AssembliesAsync(CancellationToken token)
    {
        var assemblies = AssemblyAnchors.Select(static type => type.Assembly).Distinct()
            .OrderBy(static assembly => assembly.GetName().Name, StringComparer.Ordinal).ToArray();
        Assert.Equal(7, assemblies.Length);
        var result = new List<(string Name, string Path, string Hash, long Bytes, Guid Mvid)>();
        foreach (var assembly in assemblies)
        {
            Assert.False(assembly.IsDynamic);
            Assert.True(Path.IsPathFullyQualified(assembly.Location));
            result.Add((assembly.GetName().Name!, assembly.Location, await HashFileAsync(assembly.Location, token),
                new FileInfo(assembly.Location).Length, assembly.ManifestModule.ModuleVersionId));
        }
        return result.ToArray();
    }

    /// <summary>Publishes a fresh immutable file, never replacing an earlier attempt.</summary>
    private static async Task WriteNewAsync(string path, byte[] bytes, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        await stream.WriteAsync(bytes, token);
    }

    /// <summary>Retains a started receipt even when the real reader or a later assertion fails.</summary>
    private static async Task WriteStartAsync(string path, string inputPath, string inputHash, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        using var json = new Utf8JsonWriter(stream);
        json.WriteStartObject();
        json.WriteString("schema", "bmt.half-reader-producer-start/1");
        json.WriteString("status", "started");
        json.WriteString("inputPath", inputPath);
        json.WriteString("inputSha256", inputHash);
        json.WriteNumber("processId", Environment.ProcessId);
        json.WriteBoolean("blenderExecuted", false);
        json.WriteEndObject();
        await json.FlushAsync(token);
    }

    /// <summary>Emits the exact agreed terminal interface only after actual reader, ownership and package checks pass.</summary>
    private static async Task WriteReceiptAsync(string path, string inputPath, string inputHash,
        IReadOnlyList<JsonElement> files, ModelDocument document, string companionId, long accounted,
        string packagePath, string originalPath,
        IReadOnlyList<(string Name, string Path, string Hash, long Bytes, Guid Mvid)> assemblies, CancellationToken token)
    {
        var packageHash = await HashFileAsync(packagePath, token);
        var originalHash = await HashFileAsync(originalPath, token);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        json.WriteStartObject();
        json.WriteString("schema", "bmt.half-reader-producer/1");
        json.WriteString("status", "package-produced-native-unexecuted");
        json.WriteString("id", "normal-pair-dxgi10");
        json.WriteString("inputPath", inputPath);
        json.WriteString("inputSha256", inputHash);
        json.WriteStartArray("files");
        foreach (var file in files) { file.WriteTo(json); }
        json.WriteEndArray();
        json.WriteString("modelSourceIdentity", document.SourceIdentity);
        json.WriteString("companionSourceId", companionId);
        json.WriteString("fileSystemLayer", "half-native-literal-layer");
        json.WriteString("packagePath", packagePath);
        json.WriteString("packageSha256", packageHash);
        json.WriteNumber("packageBytes", new FileInfo(packagePath).Length);
        json.WriteString("originalPath", originalPath);
        json.WriteString("originalSha256", originalHash);
        json.WriteStartArray("images");
        for (var index = 0; index < document.Images.Count; index++)
        {
            var source = document.Images[index].Source!;
            json.WriteStartObject();
            json.WriteNumber("index", index);
            json.WriteString("virtualPath", source.Location!.AssetReference!.Path);
            json.WriteString("occurrenceId", source.Location.AssetReference.OccurrenceId);
            json.WriteString("originalSha256", source.Original!.Sha256);
            json.WriteNumber("originalBytes", source.Original.ByteLength);
            json.WriteString("selectedSha256", source.StandardPayload!.Payload.Sha256);
            json.WriteNumber("selectedBytes", source.StandardPayload.Payload.ByteLength);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteStartArray("assemblies");
        foreach (var assembly in assemblies)
        {
            json.WriteStartObject();
            json.WriteString("name", assembly.Name);
            json.WriteString("path", assembly.Path);
            json.WriteString("sha256", assembly.Hash);
            json.WriteNumber("bytes", assembly.Bytes);
            json.WriteString("mvid", assembly.Mvid);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteNumber("companionReads", 2);
        json.WriteNumber("accountedBeforeDisposal", accounted);
        json.WriteNumber("accountedAfterDisposal", 0);
        json.WriteBoolean("sourceScopesDisposedBeforeWriter", true);
        json.WriteBoolean("callerArraysClearedBeforeWriter", true);
        json.WriteBoolean("sourceImmutable", true);
        json.WriteString("readPurpose", "Conversion");
        json.WriteString("layerSelection", "Default");
        json.WriteBoolean("blenderExecuted", false);
        json.WriteBoolean("nativePixelsQualified", false);
        json.WriteBoolean("completeT4", false);
        json.WriteBoolean("completeT5", false);
        json.WriteEndObject();
        await json.FlushAsync(token);
    }
}
