using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>Reader plumbing for the S4 scene tests: one read over an in-memory, case-insensitive source.</summary>
internal static class BosLevelSceneTestSupport
{
    /// <summary>
    ///     Reads the file at <paramref name="itemPath" /> of <paramref name="files" /> with the production reader (or one
    ///     with <paramref name="codec" />), the context's own within-source resolver unless <paramref name="resolver" />
    ///     is given, and checks the document's structure.
    /// </summary>
    public static ModelReadResult Read(IReadOnlyDictionary<string, byte[]> files,
        string itemPath = BosLevelSceneFixture.DataFilePath, ModelReadPurpose purpose = ModelReadPurpose.Conversion,
        ModelNativeDetail detail = ModelNativeDetail.Metadata, IReadOnlyDictionary<string, string>? options = null,
        IBosLevelSceneTextureCodec? codec = null, ModelCompanionResolver? resolver = null)
    {
        var token = TestContext.Current.CancellationToken;
        var source = new InMemoryAssetSource("bos-level", StringComparer.OrdinalIgnoreCase);
        AssetEntryHolder? held = null;
        foreach (var (path, bytes) in files)
        {
            var entry = source.Add(path, bytes);
            if (string.Equals(path, itemPath, StringComparison.OrdinalIgnoreCase))
            {
                held = new AssetEntryHolder(entry, bytes);
            }
        }

        Assert.NotNull(held);
        var item = new ModelSourceItem(source, held.Entry);
        using var stream = new MemoryStream(held.Bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, detail, options, resolver, purpose);
            var reader = codec is null ? new BosLevelSceneModelReader() : new BosLevelSceneModelReader(codec);
            var result = reader.Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The node named <paramref name="name" />, exactly once.</summary>
    public static SceneNode Node(ModelDocument document, string name)
    {
        return Assert.Single(document.Nodes, node => node.Name == name);
    }

    /// <summary>The index of the node named <paramref name="name" />.</summary>
    public static int NodeIndex(ModelDocument document, string name)
    {
        var index = document.Nodes.ToList().FindIndex(node => node.Name == name);
        Assert.True(index >= 0, name);
        return index;
    }

    /// <summary>The world matrix of node <paramref name="index" />: its local transform times every ancestor's.</summary>
    public static Matrix4x4 World(ModelDocument document, int index)
    {
        var parents = new Dictionary<int, int>();
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            foreach (var child in document.Nodes[i].Children)
            {
                parents[child] = i;
            }
        }

        var matrix = document.Nodes[index].LocalTransform;
        for (var at = index; parents.TryGetValue(at, out var parent); at = parent)
        {
            matrix *= document.Nodes[parent].LocalTransform;
        }

        return matrix;
    }

    /// <summary>The payload of the one native row of <paramref name="kind" /> (or of its first page).</summary>
    public static JsonObject Row(ModelDocument document, string kind)
    {
        var state = document.NativeStates.First(row => row.Kind == kind);
        return JsonNode.Parse(state.PayloadJson)!.AsObject();
    }

    /// <summary>The message of the one diagnostic with <paramref name="code" />.</summary>
    public static string Diagnostic(ModelDocument document, string code)
    {
        var diagnostic = Assert.Single(document.Diagnostics, row => row.Code == code);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>A borrowed entry and its bytes.</summary>
    private sealed record AssetEntryHolder(AssetEntry Entry, byte[] Bytes);
}
