// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using System.Text;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Checks stale-companion, missing-material and inconsistent-read cache boundaries.</summary>
public sealed class NifBrowserPreparationInputsTests
{
    [Theory]
    [InlineData("skeleton")]
    [InlineData("rigid-sibling")]
    [InlineData("external-geometry")]
    public void ContentAndWinningSourceInvalidateEachCompanionKind(string kind)
    {
        string? Digest(string source, byte[]? bytes)
        {
            var inputs = new NifBrowserPreparationInputs();
            inputs.AddPayload("primary", "model.nif", null, [1, 2]);
            inputs.AddPayload(kind, "companion.nif", source, bytes);
            return inputs.Finish();
        }
        var original = Digest("first.bsa", [3, 4]);
        Assert.NotNull(original);
        Assert.Equal(original, Digest("first.bsa", [3, 4]));
        Assert.NotEqual(original, Digest("first.bsa", [4, 3]));
        Assert.NotEqual(original, Digest("second.bsa", [3, 4]));
        Assert.NotEqual(original, Digest("first.bsa", null));
    }

    [Fact]
    public void LookupOrderAndRepeatedEqualReadsDoNotChangeIdentity()
    {
        var first = new NifBrowserPreparationInputs();
        first.AddPayload("primary", "model.nif", null, [1]);
        first.AddPayload("skeleton", @"meshes\rig.nif", "root", [2]);
        var second = new NifBrowserPreparationInputs();
        second.AddPayload("skeleton", "MESHES/RIG.NIF", "root", [2]);
        second.AddPayload("primary", "model.nif", null, [1]);
        second.AddPayload("primary", "model.nif", null, [1]);
        Assert.Equal(first.Finish(), second.Finish());
    }

    [Fact]
    public void ConflictingReadsOrExplicitFailureNeverAdmitPersistence()
    {
        var changing = new NifBrowserPreparationInputs();
        changing.AddPayload("skeleton", "rig.nif", "root", [1]);
        changing.AddPayload("skeleton", "rig.nif", "root", [2]);
        Assert.Null(changing.Finish());
        var failed = new NifBrowserPreparationInputs();
        failed.AddPayload("primary", "model.nif", null, [1]);
        failed.Refuse();
        Assert.Null(failed.Finish());
        Assert.Null(new NifBrowserPreparationInputs().Finish());
    }

    [Fact]
    public void MaterialPresenceAndBytesAreContentDependencies()
    {
        var root = Directory.CreateTempSubdirectory("nif-material-inputs-").FullName;
        try
        {
            (string? Digest, string? Diffuse) Prepare()
            {
                using var resolver = new NifTextureResolver(AssetSourcePlan.FromPaths([root]));
                using var reads = resolver.AssetSelection!.CaptureReads();
                var material = resolver.TryGetMaterial("materials/material.bgsm");
                var inputs = new NifBrowserPreparationInputs();
                inputs.AddPayload("primary", "model.nif", null, [1]);
                inputs.AddMaterialReads(reads.Receipts);
                return (inputs.Finish(), material?.Diffuse);
            }
            var missing = Prepare();
            Assert.NotNull(missing.Digest);
            Assert.Null(missing.Diffuse);
            Directory.CreateDirectory(Path.Combine(root, "materials"));
            var path = Path.Combine(root, "materials", "material.bgsm");
            File.WriteAllBytes(path, Material(@"textures\first.dds"));
            var original = Prepare();
            Assert.Equal(@"textures\first.dds", original.Diffuse);
            Assert.NotEqual(missing.Digest, original.Digest);
            var stamp = File.GetLastWriteTimeUtc(path);
            var length = new FileInfo(path).Length;
            File.WriteAllBytes(path, Material(@"textures\other.dds"));
            File.SetLastWriteTimeUtc(path, stamp);
            Assert.Equal(length, new FileInfo(path).Length);
            var changed = Prepare();
            Assert.Equal(@"textures\other.dds", changed.Diffuse);
            Assert.NotEqual(original.Digest, changed.Digest);
        }
        finally { Directory.Delete(root, true); }
    }

    private static byte[] Material(string diffuse)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.ASCII, leaveOpen: true);
        writer.Write("BGSM"u8);
        writer.Write(22u);
        writer.Write(new byte[52]);
        var path = Encoding.ASCII.GetBytes(diffuse);
        writer.Write((uint)path.Length + 1);
        writer.Write(path);
        writer.Write((byte)0);
        writer.Flush();
        return buffer.ToArray();
    }
}
