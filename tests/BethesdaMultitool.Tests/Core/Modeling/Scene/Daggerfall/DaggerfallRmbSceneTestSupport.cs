using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>Reader plumbing for the RMB exterior scene tests (the RDB tests' fixtures and in-memory sources).</summary>
internal static class DaggerfallRmbSceneTestSupport
{
    /// <summary>The ARCH3D id of <see cref="DaggerfallSceneTestSupport.MeshName" />.</summary>
    public const uint MeshId = 5090;

    /// <summary>The ARCH3D id of <see cref="DaggerfallSceneTestSupport.OtherMeshName" />.</summary>
    public const uint OtherMeshId = 42536;

    /// <summary>
    ///     The block units FALL.EXE 1.07 raises a sub-block's models and flats above the terrain (RE-31: sub_1E854's
    ///     H(slot) - 6), restated here from the report rather than read from the reader.
    /// </summary>
    public const int SubBlockRaise = 6;

    /// <summary>
    ///     Reads one RMB block, named <paramref name="path" /> in an in-memory source beside its companions, under a climate
    ///     set (the reader's presentation default when null) and a ground shift (none by default), and disposes the per-read
    ///     cache.
    /// </summary>
    public static ModelReadResult ReadBlock(byte[] block, IReadOnlyDictionary<string, byte[]>? companions = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        IReadOnlyDictionary<string, string>? options = null, ModelNativeDetail detail = ModelNativeDetail.Metadata,
        ModelCompanionResolver? resolver = null, string path = "TESTAA00.RMB", DaggerfallRmbClimate? climate = null,
        bool groundShifted = false, CancellationToken cancellationToken = default)
    {
        var source = new InMemoryAssetSource("daggerfall-rmb-scene");
        foreach (var pair in companions ?? new Dictionary<string, byte[]>())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add(path, block));
        using var stream = new MemoryStream(block, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, detail, options, resolver, purpose);
            var result = new DaggerfallRmbSceneModelReader(codec ?? XnGineTextureCodec.Instance,
                    climate ?? DaggerfallRmbClimate.Default, groundShifted)
                .Read(item, context, cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>
    ///     Composes a location whose blocks are in-memory siblings of an owner entry (<c>location.bin</c>, never read) and
    ///     disposes the per-read cache.
    /// </summary>
    public static ModelReadResult ReadLocation(DaggerfallRmbSceneLayout layout, IReadOnlyDictionary<string, byte[]> files,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        ModelCompanionResolver? resolver = null, CancellationToken cancellationToken = default)
    {
        var source = new InMemoryAssetSource("daggerfall-rmb-location");
        foreach (var pair in files)
        {
            source.Add(pair.Key, pair.Value);
        }

        var owner = new byte[] { 0 };
        var item = new ModelSourceItem(source, source.Add("location.bin", owner));
        using var stream = new MemoryStream(owner, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, null, resolver, purpose);
            var result = new DaggerfallRmbSceneModelReader(codec ?? XnGineTextureCodec.Instance)
                .ReadLocation(context, layout, cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The placement root a document names with an identity.</summary>
    public static SceneNode Root(ModelDocument document, string identity)
    {
        return DaggerfallSceneTestSupport.Root(document, identity);
    }

    /// <summary>Whether a document holds a node of a name.</summary>
    public static bool HasNode(ModelDocument document, string identity)
    {
        return document.Nodes.Any(node => string.Equals(node.Name, identity, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The document transform the legacy <c>DaggerfallBlockSceneAssembler</c>'s native-frame transform stands for: a
    ///     legacy instance maps a mesh point n/256 (block units, native frame) to W; the scene maps W to
    ///     256 (Q W + (0, 0, 4096)) and a document vertex d = Q n, so the document transform is (Q L Q) with the translation
    ///     256 (tx, -ty, 4096 - tz), Q = diag(1, -1, -1), worked out here from the legacy matrix alone.
    /// </summary>
    /// <param name="legacy">The legacy row-vector transform (native frame, block units).</param>
    /// <returns>The document-space row-vector transform.</returns>
    public static Matrix4x4 LegacyInDocument(Matrix4x4 legacy)
    {
        return LegacyInDocument(legacy, 0);
    }

    /// <summary>
    ///     <see cref="LegacyInDocument(Matrix4x4)" /> with the engine Y lowered by <paramref name="raise" /> block units (Y is
    ///     down): the legacy assembler keeps a sub-block model's stored y, where FALL.EXE stands it at H - 6 + y (RE-31), so
    ///     the scene's translation is the legacy one plus 256 x <paramref name="raise" /> along document +Y.
    /// </summary>
    /// <param name="legacy">The legacy row-vector transform (native frame, block units).</param>
    /// <param name="raise">The block units the engine raises the model above its stored y.</param>
    /// <returns>The document-space row-vector transform.</returns>
    public static Matrix4x4 LegacyInDocument(Matrix4x4 legacy, int raise)
    {
        float[] q = [1f, -1f, -1f];
        var m = new Matrix4x4(
            q[0] * legacy.M11 * q[0], q[0] * legacy.M12 * q[1], q[0] * legacy.M13 * q[2], 0f,
            q[1] * legacy.M21 * q[0], q[1] * legacy.M22 * q[1], q[1] * legacy.M23 * q[2], 0f,
            q[2] * legacy.M31 * q[0], q[2] * legacy.M32 * q[1], q[2] * legacy.M33 * q[2], 0f,
            (float)(256d * legacy.M41), (float)(-256d * (legacy.M42 - raise)), (float)(256d * (4096d - legacy.M43)), 1f);
        return m;
    }

    /// <summary>The largest absolute difference of the linear parts and of the translations of two transforms.</summary>
    public static (double Linear, double Translation) Difference(Matrix4x4 a, Matrix4x4 b)
    {
        double[] linear =
        [
            a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13, a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23,
            a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33
        ];
        double[] translation = [a.M41 - b.M41, a.M42 - b.M42, a.M43 - b.M43];
        return (linear.Max(static value => Math.Abs(value)), translation.Max(static value => Math.Abs(value)));
    }
}
