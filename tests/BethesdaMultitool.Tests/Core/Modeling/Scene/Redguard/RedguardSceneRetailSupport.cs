using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Reads reviewed source-value expectations and bounded retail bytes, never renderer or writer output.</summary>
internal static class RedguardSceneRetailSupport
{
    /// <summary>
    ///     Resolves the install through the existing resolver; absence is an explicit skip. Every caller passes the
    ///     Bucket-B guard first, in its own test method, so the guard and the category trait stay in one file (the
    ///     category consistency scan requires that of every file that calls the guard).
    /// </summary>
    internal static string RequireRoot()
    {
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard S2 source fixtures"));
        return root;
    }

    /// <summary>Loads the committed small field cover, distinct from optional copyrighted retail fixtures.</summary>
    internal static async Task<JsonDocument> CoverAsync(CancellationToken token)
    {
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Core", "Modeling",
            "Samples", "cut2-redguard-source-cover.json");
        Assert.InRange(new FileInfo(path).Length, 1, 512 * 1024);
        var document = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
        Assert.Equal("bmt.redguard-s2-source-cover/2", document.RootElement.GetProperty("schema").GetString());
        Assert.Equal("redguard-scene-source/2", document.RootElement.GetProperty("oracleVersion").GetString());
        Assert.Equal(27, document.RootElement.GetProperty("maps").GetArrayLength());
        Assert.Equal(25, document.RootElement.GetProperty("samples").GetArrayLength());
        Assert.Equal(3, document.RootElement.GetProperty("selectedPins").GetArrayLength());
        return document;
    }

    /// <summary>Resolves only a reviewed relative retail path without allowing a fixture to escape its data root.</summary>
    internal static string RequirePath(string root, string relative)
    {
        var resolvedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Assert.False(Path.IsPathRooted(relative));
        var path = Path.GetFullPath(Path.Combine(resolvedRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        Assert.True(path.StartsWith(resolvedRoot, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(relative));
        return path;
    }

    /// <summary>Reads one whole-file pin under its exact observed size and a separate absolute source allowance.</summary>
    internal static async Task<byte[]> WholeAsync(string root, JsonElement expected, int limit, CancellationToken token)
    {
        var path = RequirePath(root, expected.GetProperty("path").GetString()!);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var length = expected.GetProperty("length").GetInt32();
        Assert.InRange(length, 0, limit);
        Assert.Equal(length, stream.Length);
        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, token);
        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(expected.GetProperty("sha256").GetString(), Hash(bytes));
        return bytes;
    }

    /// <summary>Reads the source component through a disposable borrowed stream while retaining owned bytes.</summary>
    internal static async Task<RedguardSceneSource> SourceAsync(string root, JsonElement map, CancellationToken token)
    {
        var bytes = await WholeAsync(root, map, RedguardSceneSource.MaximumSourceBytes, token);
        RedguardSceneSource source;
        using (var borrowed = new MemoryStream(bytes, false))
        {
            source = RedguardSceneSource.Read(borrowed, map.GetProperty("stem").GetString()! + ".RGM", token);
            Assert.True(borrowed.CanRead);
        }
        Assert.Equal(bytes, source.Bytes.ToArray());
        Assert.Equal(map.GetProperty("sha256").GetString(), source.Sha256);
        return source;
    }

    /// <summary>Hashes retained source bytes without selecting an interpretation.</summary>
    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Finds the unique reviewed map identity.</summary>
    internal static JsonElement Map(JsonElement cover, string stem) =>
        Assert.Single(cover.GetProperty("maps").EnumerateArray(), row => row.GetProperty("stem").GetString() == stem);

    /// <summary>Finds one whole-file pin; ROB directory and texture-prefix hashes do not enter this table.</summary>
    internal static JsonElement WholePin(JsonElement cover, string path) =>
        Assert.Single(cover.GetProperty("wholeFiles").EnumerateArray(), row =>
            string.Equals(row.GetProperty("path").GetString(), path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns original signed words without normalization.</summary>
    internal static int[] Integers(JsonElement row) => row.EnumerateArray().Select(static value => value.GetInt32()).ToArray();

    /// <summary>Returns double source-oracle matrix values in row-major column-vector convention.</summary>
    internal static double[] Numbers(JsonElement row) => row.EnumerateArray()
        .SelectMany(static values => values.EnumerateArray().Select(static value => value.GetDouble())).ToArray();

    /// <summary>Changes only matrix convention, without evaluating or altering the native transform.</summary>
    internal static double[] Columns(Matrix4x4 value) =>
        [value.M11, value.M21, value.M31, value.M41, value.M12, value.M22, value.M32, value.M42,
            value.M13, value.M23, value.M33, value.M43, value.M14, value.M24, value.M34, value.M44];

    /// <summary>Compares exact translation/homogeneous values and bounded Float32 rotation rounding separately.</summary>
    internal static void Matrix(JsonElement expected, Matrix4x4 actual, double rotationAllowance)
    {
        var values = Numbers(expected);
        var observed = Columns(actual);
        Assert.Equal(16, values.Length);
        for (var index = 0; index < 16; index++)
        {
            var allowance = index % 4 == 3 || index >= 12 ? 0 : rotationAllowance;
            Assert.InRange(Math.Abs(values[index] - observed[index]), 0, allowance);
        }
    }

    /// <summary>Checks the separately collected raw fields before any typed transform comparison.</summary>
    internal static void ObjectFields(JsonElement expected, RedguardRgmPlacement actual)
    {
        Assert.Equal(expected.GetProperty("index").GetInt32(), actual.Index);
        Assert.Equal(expected.GetProperty("type").GetInt32(), actual.Type);
        Assert.Equal(expected.GetProperty("objectName").GetString(), actual.ObjectName);
        Assert.Equal(expected.GetProperty("meshName").GetString(), actual.MeshName);
        Assert.Equal(expected.GetProperty("meshStem").GetString(), actual.MeshStem);
        Assert.Equal(expected.GetProperty("hasMesh").GetBoolean(), actual.HasMesh);
        Assert.Equal(expected.GetProperty("meshSlot").GetInt32(), actual.MeshSlot);
        Assert.Equal(expected.GetProperty("worldIndex").GetInt32(), actual.WorldIndex);
        Assert.Equal(expected.GetProperty("lightRadius").GetInt32(), actual.LightRadius);
        Assert.Equal(Integers(expected.GetProperty("positionRaw")), new[] { actual.Position.X, actual.Position.Y, actual.Position.Z });
        Assert.Equal(Integers(expected.GetProperty("anglesRaw")), new[] { actual.Rotation.X, actual.Rotation.Y, actual.Rotation.Z });
    }

    /// <summary>Independently hashes only ROB prologue, ordered 80-byte headers and END, skipping every payload.</summary>
    internal static async Task RequireDirectoryAsync(Stream stream, JsonElement expected, CancellationToken token)
    {
        var saved = stream.Position;
        try
        {
            Assert.Equal(expected.GetProperty("length").GetInt64(), stream.Length);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var prologue = new byte[20];
            stream.Position = 0;
            await stream.ReadExactlyAsync(prologue, token);
            Assert.Equal(expected.GetProperty("prologueHex").GetString(), Convert.ToHexStringLower(prologue));
            hash.AppendData(prologue);
            var count = expected.GetProperty("directoryCount").GetInt32();
            Assert.InRange(count, 1, RedguardSceneRob.MaximumSegments);
            Assert.Equal(count, BinaryPrimitives.ReadInt32LittleEndian(prologue.AsSpan(8)));
            var header = new byte[80];
            long offset = 20;
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                Assert.InRange(offset, 20, stream.Length - 84);
                stream.Position = offset;
                await stream.ReadExactlyAsync(header, token);
                hash.AppendData(header);
                var forward = BinaryPrimitives.ReadUInt32LittleEndian(header);
                Assert.Equal(80L + BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(76)), forward);
                offset += forward;
            }
            Assert.Equal(stream.Length - 4, offset);
            stream.Position = offset;
            var end = new byte[4];
            await stream.ReadExactlyAsync(end, token);
            Assert.Equal("END "u8.ToArray(), end);
            hash.AppendData(end);
            Assert.Equal(expected.GetProperty("sha256").GetString(), Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        finally
        {
            stream.Position = saved;
        }
    }
}
