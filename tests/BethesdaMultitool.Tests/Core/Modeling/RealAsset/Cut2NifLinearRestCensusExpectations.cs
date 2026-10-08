using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The two in-scope linear-rest census rows (<c>cut2-nif-linear-rest-census.jsonl</c>): the only NiAVObjects of the
///     460,212 the exact-rest census walked whose stored rotation fails the cut-1a TRS rule (E &gt; 1e-5), Oblivion
///     <c>slaughterfish/skeleton.nif</c> block 16 'Bip01 Pelvis' and FO3 <c>2handhandle/minigunshellcasing.nif</c>
///     block 2 'Root'.
/// </summary>
/// <remarks>
///     Measured, not written by hand: <c>TestOutput/exact-rest-b1-20261007/scripts/linear_rest_census_rows.py</c> derives
///     each row from the census (<c>TestOutput/exact-rest-census-20261006/hits.json</c>, sha256 bd76cd13...) and re-reads
///     every pinned word from the archive bytes with the unmodified probe; its receipt
///     (<c>receipts/linear-rest-census-receipt.json</c>) records the input digests and the controls (the true read leaves
///     exactly one node over the tolerance, the read two words early leaves every NiAVObject over it). The
///     slaughterfish row also carries its threshold neighbour 'Bip01 Tail' (E 5.79e-6, still TRS), its embedded driver
///     chain, its 18 paired <c>.kf</c> files (digests, sizes and the probe's admission) and the writer-side rest
///     displacement on two paths: the design recheck's (a binary64 rotation matrix rounded once) and Shared's Float32
///     path (SceneTrs.ToMatrix), emulated by the same script.
/// </remarks>
internal static class Cut2NifLinearRestCensusExpectations
{
    /// <summary>The SHA-256 of the slaughterfish skeleton.</summary>
    public const string SlaughterfishSha256 = "acbbcfdedbe2771975e554e0acef51e40a4d399b26a6ef62d30621106f7b9fc7";

    /// <summary>The SHA-256 of the FO3 minigun shell casing.</summary>
    public const string MinigunSha256 = "6d8f160c4a7d0df9c91ec2d3b46e29b71dfa6cade806d9ab83138c0d26bdb9a7";

    private const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-linear-rest-census.jsonl";

    private const string FileSha256 = "cd86703d1914a8a14cd9fc9bee8a20b837d9baea5ae110e395da6af2b172a129";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRows = new(Load);

    /// <summary>The row of one in-scope file; missing or changed evidence is a failure, never a skip.</summary>
    public static JsonObject Require(string sha256)
    {
        Assert.True(LazyRows.Value.TryGetValue(sha256, out var row), $"No linear-rest census row for {sha256}.");
        return row;
    }

    /// <summary>
    ///     Every way a node's linear-slot components differ from the row's stored words: translation, scale on every axis
    ///     and the slot (element (r, c) the stored word 3c + r), each bit for bit, plus the slot's affine column and
    ///     translation row and the composite against the element rule evaluated from the words. Never derived from
    ///     NifModelTransform.
    /// </summary>
    public static List<string> LinearProblems(SceneNode node, JsonObject row)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(row);
        var problems = new List<string>();
        if (node.LocalTrs is not null)
        {
            problems.Add("the node declares TRS components");
        }

        if (node.LocalLinearTrs is not { } linear)
        {
            problems.Add("the node has no linear-slot components");
            return problems;
        }

        var translation = Words(row["translationBits"]!);
        var rotation = Words(row["rotationBits"]!);
        var scale = row["scaleBits"]!.GetValue<uint>();
        uint[] actualTranslation = [Bits(linear.Translation.X), Bits(linear.Translation.Y), Bits(linear.Translation.Z)];
        uint[] actualScale = [Bits(linear.Scale.X), Bits(linear.Scale.Y), Bits(linear.Scale.Z)];
        for (var axis = 0; axis < 3; axis++)
        {
            if (actualTranslation[axis] != translation[axis])
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"translation[{axis}]"));
            }

            if (actualScale[axis] != scale)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"scale[{axis}]"));
            }
        }

        var slot = Elements(linear.RotationSlot);
        var composite = Elements(node.LocalTransform);
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                if (Bits(slot[r * 4 + c]) != rotation[3 * c + r])
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $"slot[{r},{c}]"));
                }

                if (Bits(composite[r * 4 + c]) != Bits(Single(scale) * Single(rotation[3 * c + r])))
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $"composite[{r},{c}]"));
                }
            }
        }

        if (new Vector4(slot[3], slot[7], slot[11], slot[15]) != Vector4.UnitW ||
            new Vector3(slot[12], slot[13], slot[14]) != Vector3.Zero)
        {
            problems.Add("slot affine column or translation row");
        }

        for (var axis = 0; axis < 3; axis++)
        {
            if (Bits(composite[12 + axis]) != translation[axis])
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"composite translation[{axis}]"));
            }
        }

        return problems;
    }

    /// <summary>The sixteen elements of a matrix in row-major order.</summary>
    public static float[] Elements(Matrix4x4 m)
    {
        return
        [
            m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24,
            m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44
        ];
    }

    /// <summary>The raw bits of a float.</summary>
    public static uint Bits(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    private static float Single(uint bits)
    {
        return BitConverter.UInt32BitsToSingle(bits);
    }

    private static uint[] Words(JsonNode words)
    {
        return words.AsArray().Select(static word => word!.GetValue<uint>()).ToArray();
    }

    private static Dictionary<string, JsonObject> Load()
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath)
            ?? throw new InvalidDataException("The linear-rest census expectation file is missing.");
        using (var stream = File.OpenRead(path))
        {
            if (Convert.ToHexStringLower(SHA256.HashData(stream)) != FileSha256)
            {
                throw new InvalidDataException("The linear-rest census bytes differ from the measured rows.");
            }
        }

        var rows = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            var row = JsonNode.Parse(line)!.AsObject();
            if (row["schema"]!.GetValue<int>() != 1 || !rows.TryAdd(row["sha256"]!.GetValue<string>(), row))
            {
                throw new InvalidDataException("Unexpected schema or repeated linear-rest census identity.");
            }
        }

        if (rows.Count != 2 || !rows.ContainsKey(SlaughterfishSha256) || !rows.ContainsKey(MinigunSha256))
        {
            throw new InvalidDataException("The linear-rest census must hold exactly the two in-scope rows.");
        }

        return rows;
    }
}
