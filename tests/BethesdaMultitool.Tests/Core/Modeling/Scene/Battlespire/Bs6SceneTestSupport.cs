using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>Independent source fixtures and reader plumbing for scene acceptance.</summary>
internal static class Bs6SceneTestSupport
{
    /// <summary>A textured four-point model with the Battlespire ten-byte plane header.</summary>
    public static byte[] Mesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10);
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.BattlespireKey("wall"),
            [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)], (0, -256, 0));
        return mesh.Build();
    }

    /// <summary>A raw 2 by 2 BSI with an authored six-bit palette.</summary>
    public static byte[] Sprite()
    {
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(2, 2,
            [[0, 1, 2, 3]], Enumerable.Range(0, 768).Select(static n => (byte)(n % 64)).ToArray(),
            new byte[256], null));
    }

    /// <summary>Reads one level with explicit in-memory companions and disposes its per-read cache.</summary>
    public static ModelDocument Read(byte[] bytes, IReadOnlyDictionary<string, byte[]>? companions = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        ModelCompanionResolver? resolver = null, CancellationToken cancellationToken = default)
    {
        var source = new InMemoryAssetSource("scene-level");
        foreach (var pair in companions ?? new Dictionary<string, byte[]>())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("LEVEL.BS6", bytes));
        using var stream = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: resolver, purpose: purpose);
            var result = new Bs6SceneModelReader(codec ?? XnGineTextureCodec.Instance).Read(item, context,
                cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result.Document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Checks all matrix components against an independent column-major-action oracle array.</summary>
    public static void MatrixMatches(Matrix4x4 actual, IReadOnlyList<double> columnRows, double tolerance = 0.000001)
    {
        Assert.Equal(16, columnRows.Count);
        var lanes = ColumnRows(actual);
        for (var i = 0; i < lanes.Length; i++)
        {
            Assert.True(Math.Abs(lanes[i] - columnRows[i]) <= tolerance,
                $"matrix lane {i}: actual {lanes[i]:R}, oracle {columnRows[i]:R}");
        }
    }

    /// <summary>Transposes the row-vector matrix into the oracle's column-vector rows.</summary>
    public static double[] ColumnRows(Matrix4x4 value)
    {
        return [value.M11, value.M21, value.M31, value.M41, value.M12, value.M22, value.M32, value.M42,
            value.M13, value.M23, value.M33, value.M43, value.M14, value.M24, value.M34, value.M44];
    }
}
