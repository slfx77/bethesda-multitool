using System.Buffers.Binary;
using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>Exercises parsed layer selections through conversion and resolved fidelity on two synthetic NIF roots.</summary>
public sealed class MeshLayerWorkflowTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-layers-").FullName;

    /// <summary>Removes only the private test directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // The assertions still stand if a test runner retains a temporary file handle.
        }
    }

    /// <summary>
    ///     A hidden root is absent from the default scene, present in explicit selection, and present only in the
    ///     alternative All scene. Exact mesh-bearing names and resolved omission rows catch dropped forwarding.
    /// </summary>
    [Theory]
    [InlineData(null, false, 1)]
    [InlineData("default", false, 1)]
    [InlineData("all", true, 2)]
    [InlineData("hidden:3", true, 1)]
    public async Task ConversionAndFidelityUseTheSameRequestedLayers(string? value, bool includesHidden, int sceneCount)
    {
        var model = WriteNif();
        var output = Path.Combine(_directory, "model.glb");
        var text = new StringWriter();
        var error = new StringWriter();
        var convertLayers = ParseLayers("convert", value);
        var convertExit = await MeshCommand.ExecuteConvertAsync(model, output, null, "fnv", "glb", 1, false,
            text, error, TestContext.Current.CancellationToken, AmpleMemory(), layers: convertLayers);
        Assert.True(convertExit == 0, text + Environment.NewLine + error);
        Assert.True(File.Exists(output));

        var bytes = await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken);
        Assert.Equal("glTF"u8.ToArray(), bytes[..4]);
        Assert.Equal(0x4E4F534Au, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4)));
        var jsonLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4)));
        using var glb = JsonDocument.Parse(bytes.AsMemory(20, jsonLength));
        var root = glb.RootElement;
        Assert.Equal(includesHidden ? 2 : 1, root.GetProperty("meshes").GetArrayLength());
        Assert.Equal(sceneCount, root.GetProperty("scenes").GetArrayLength());
        Assert.Equal(0, root.GetProperty("scene").GetInt32());
        Assert.Equal(value == "hidden:3" ? new[] { "HiddenShape", "VisibleShape" } : new[] { "VisibleShape" },
            DrawnNames(root, 0));
        if (value == "all")
        {
            Assert.Equal(new[] { "HiddenShape", "VisibleShape" }, DrawnNames(root, 1));
        }

        using var fidelityOutput = new MemoryStream();
        var fidelityError = new StringWriter();
        var fidelityExit = await MeshDebugCommands.ExecuteFidelityAsync(model, null, "fnv", "glb", 1, true,
            new StringWriter(), fidelityOutput, fidelityError, TestContext.Current.CancellationToken,
            AmpleMemory(), layers: ParseLayers("fidelity", value));
        Assert.True(fidelityExit == 0, fidelityError.ToString());
        using var fidelity = JsonDocument.Parse(fidelityOutput.ToArray());
        var writer = Assert.Single(fidelity.RootElement.GetProperty("writers").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, writer.GetProperty("failure").ValueKind);
        Assert.Equal(0, writer.GetProperty("fidelity").GetProperty("pending").GetInt32());
        var omissions = writer.GetProperty("fidelity").GetProperty("rows").EnumerateArray()
            .Where(row => row.GetProperty("reasonCode").GetString() == "draw.node-layer-hidden").ToArray();
        if (includesHidden)
        {
            Assert.Empty(omissions);
        }
        else
        {
            var omission = Assert.Single(omissions);
            Assert.Equal("Node", omission.GetProperty("target").GetProperty("kind").GetString());
            Assert.Equal("Dropped", omission.GetProperty("outcome").GetString());
        }
    }

    /// <summary>An unknown but syntactically valid ID reaches document validation and cannot silently use defaults.</summary>
    [Fact]
    public async Task UnknownIdFailsBothOperationsWithoutPublishingAGlb()
    {
        var model = WriteNif();
        var output = Path.Combine(_directory, "unknown.glb");
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = await MeshCommand.ExecuteConvertAsync(model, output, null, "fnv", "glb", 1, false,
            text, error, TestContext.Current.CancellationToken, AmpleMemory(),
            layers: ParseLayers("convert", "hidden:999"));
        Assert.Equal(1, exit);
        Assert.False(File.Exists(output));
        Assert.Contains("Unknown layer ID: hidden:999", text + Environment.NewLine + error, StringComparison.Ordinal);

        using var json = new MemoryStream();
        var fidelityExit = await MeshDebugCommands.ExecuteFidelityAsync(model, null, "fnv", "glb", 1, true,
            new StringWriter(), json, new StringWriter(), TestContext.Current.CancellationToken,
            AmpleMemory(), layers: ParseLayers("fidelity", "hidden:999"));
        Assert.Equal(1, fidelityExit);
        using var fidelity = JsonDocument.Parse(json.ToArray());
        var writer = Assert.Single(fidelity.RootElement.GetProperty("writers").EnumerateArray());
        Assert.Contains("Unknown layer ID: hidden:999", writer.GetProperty("failure").GetString(), StringComparison.Ordinal);
    }

    private static ModelLayerSelection ParseLayers(string command, string? value)
    {
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());
        string[] args = command == "convert"
            ? ["mesh", "convert", "a.nif", "out"]
            : ["mesh", "fidelity", "a.nif", "--format", "glb"];
        var parse = root.Parse(value is null ? args : [.. args, "--layers", value]);
        Assert.Empty(parse.Errors);
        var option = Assert.IsType<Option<ModelLayerSelection>>(
            Assert.Single(parse.CommandResult.Command.Options, candidate => candidate.Name == "--layers"));
        return Assert.IsType<ModelLayerSelection>(parse.GetValue(option));
    }

    private static string[] DrawnNames(JsonElement glb, int sceneIndex)
    {
        var nodes = glb.GetProperty("nodes");
        var pending = new Stack<int>(glb.GetProperty("scenes")[sceneIndex].GetProperty("nodes").EnumerateArray()
            .Select(root => root.GetInt32()));
        var seen = new HashSet<int>();
        var names = new List<string>();
        while (pending.TryPop(out var index))
        {
            Assert.True(seen.Add(index), "The synthetic tree must not contain repeated node visits.");
            var node = nodes[index];
            if (node.TryGetProperty("mesh", out var mesh))
            {
                Assert.InRange(mesh.GetInt32(), 0, glb.GetProperty("meshes").GetArrayLength() - 1);
                names.Add(node.GetProperty("name").GetString()!);
            }

            if (node.TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                {
                    pending.Push(child.GetInt32());
                }
            }
        }

        return names.Order(StringComparer.Ordinal).ToArray();
    }

    private string WriteNif()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var streams = new NifTestGeometryStreams
        {
            Vertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]
        };
        NifModelTestSupport.AddNode(builder, builder.AddString("VisibleRoot"), [1]);
        NifModelTestSupport.AddTriShape(builder, builder.AddString("VisibleShape"), 2);
        NifModelTestSupport.AddTriShapeData(builder, streams, [0, 1, 2]);
        NifModelTestSupport.AddNode(builder, builder.AddString("HiddenRoot"), [4], flags: 0x0F);
        NifModelTestSupport.AddTriShape(builder, builder.AddString("HiddenShape"), 5);
        NifModelTestSupport.AddTriShapeData(builder, streams, [0, 1, 2]);
        var path = Path.Combine(_directory, "model.nif");
        File.WriteAllBytes(path, builder.WithRoot(0).WithRoot(3).Build());
        return path;
    }

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}
