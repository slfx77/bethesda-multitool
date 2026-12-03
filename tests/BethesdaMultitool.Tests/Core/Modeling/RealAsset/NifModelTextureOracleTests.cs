using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Hop A4 (design section 7.2; plan section 6, slices 6 and 11) over every model of the cut-1a cover manifest, both
///     byte orders: each texture the reader's typed materials reference is read through
///     <see cref="BethesdaTextureCompanions" /> over the build's own Data folder (X360, PS3, FO3, the FNV Steam Final
///     build or Skyrim, as the manifest's primary source says). The resolved archive or loose bytes and the native
///     row must match the independent Python BSA reader's SHA-256 at the same virtual path. Xbox DDX and plain DDS
///     preserve those bytes in the image. New Vegas PS3 exports a DDS rebuilt from the stored 3PZO member.
/// </summary>
/// <remarks>
///     The Python walk pins path, layer and bytes, including the .dds to .ddx fallback and Xbox specular companions.
///     Each accepted 3PZO image is checked against a separate reconstruction from the pinned member. A one-byte
///     mutation in a loose copy must change both the native row digest and the image in the predicted way.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifModelTextureOracleTests
{
    [Theory]
    [MemberData(nameof(Cut1aCoverManifest.Rows), MemberType = typeof(Cut1aCoverManifest))]
    public void TextureBytes_MatchTheIndependentBsaReader(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1aCoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut1aProbeExpectations.Require(file);
        Assert.SkipWhen(file.IsDeclinedControl || expectation["declined"] is not null,
            $"{file}: declined by the probe; hop A2 asserts the reader declines it too.");
        Assert.SkipWhen(file.IsAnimationStream, $"{file}: a .kf animation stream; it binds no texture.");
        var textures = expectation["textures"] as JsonObject;
        Assert.SkipWhen(textures is null, $"{file}: the expectation names no texture build for this file.");
        var build = Text(textures!["build"])!;
        var folder = Cut1aFixtureResolver.DataFolder(build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage($"the Data folder {build}"));
        var bytes = Cut1aFixtureResolver.Require(file);

        var entries = textures["entries"]!.AsObject();
        var byPath = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var (_, value) in entries)
        {
            if (Text(value!["path"]) is { } path)
            {
                byPath.TryAdd(path, value.AsObject());
            }
        }

        var document = ReadWithCompanions(bytes, file, folder!);
        var rows = IndexedRows(document, NifModelTextureSource.TextureKind);
        Assert.SkipWhen(rows.Count == 0, $"{file}: the reader's materials reference no texture; nothing to compare.");

        var mismatches = new List<string>();
        var resolved = 0;
        var missingOnBothSides = 0;
        (int Image, string Path, string Sha256)? control = null;
        foreach (var (index, payload) in rows)
        {
            var name = Text(payload["name"]);
            var resolution = payload["resolution"]!.AsObject();
            var outcome = Text(resolution["outcome"]);
            var where = $"{file} image {index} '{name}'";
            switch (outcome)
            {
                case "resolved":
                    var path = Text(resolution["path"])!;
                    var rowDigest = Text(resolution["sha256"]);
                    if (!byPath.TryGetValue(path, out var expected))
                    {
                        mismatches.Add($"{where}: resolved at {path}, which the independent walk of {build} does not reach.");
                    }
                    else if (Text(expected["sha256"]) is not { } digest)
                    {
                        mismatches.Add($"{where}: the independent reader could not read {path} ({Text(expected["error"])}).");
                    }
                    else
                    {
                        var member = Assert.IsType<byte[]>(folder!.TryReadAllBytes(path));
                        var memberDigest = Cut1aFixtureResolver.Sha256(member);
                        Assert.Equal(digest, memberDigest);
                        if (!string.Equals(rowDigest, digest, StringComparison.Ordinal))
                        {
                            mismatches.Add($"{where}: row SHA-256 {rowDigest} vs independent {digest} at {path}.");
                        }

                        var imageDigest = document.Images[index].Source!.Original!.Sha256;
                        var expectedImage = ExpectedImageDigest(member, memberDigest);
                        if (!string.Equals(imageDigest, expectedImage, StringComparison.Ordinal))
                        {
                            mismatches.Add($"{where}: image SHA-256 {imageDigest} vs expected {expectedImage}.");
                        }

                        CompareLayer(expected, Text(resolution["provenance"]), where, mismatches);
                        control ??= (index, path, digest);
                        resolved++;
                    }

                    foreach (var alias in (payload["sameContent"] as JsonArray)?.OfType<JsonObject>() ?? [])
                    {
                        var aliasPath = Text(alias["path"])!;
                        if (!byPath.TryGetValue(aliasPath, out var aliasExpected) ||
                            !string.Equals(Text(aliasExpected["sha256"]), rowDigest, StringComparison.Ordinal))
                        {
                            mismatches.Add($"{where}: alias {aliasPath} does not carry the same digest on the independent side.");
                        }
                    }

                    break;
                case "missing":
                case "ambiguous":
                case "unread":
                    var key = Text(resolution["lookupKey"])!;
                    if (!entries.TryGetPropertyValue(key, out var missing) || missing is not JsonObject missingEntry)
                    {
                        mismatches.Add($"{where}: the reader looked up '{key}', which the probe never authored.");
                    }
                    else if (Text(missingEntry["path"]) is { } found)
                    {
                        mismatches.Add($"{where}: {outcome} for the reader, but the independent walk finds it at {found}.");
                    }
                    else
                    {
                        missingOnBothSides++;
                    }

                    break;
                default:
                    // Embedded pixel data (later-cut 2) has no bytes to compare.
                    break;
            }

            if (payload["xboxSpecularCompanion"] is JsonObject companion)
            {
                CompareCompanion(entries, companion, where, mismatches);
            }
        }

        Assert.True(mismatches.Count == 0,
            $"{file}: {mismatches.Count} texture mismatch(es):{Environment.NewLine}{string.Join(Environment.NewLine, mismatches)}");
        Assert.SkipWhen(control is null,
            $"{file}: every referenced texture is missing on both sides ({missingOnBothSides}); no bytes to compare.");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: {resolved} image(s) match the independent reader in {build}; {missingOnBothSides} missing on both sides."));

        // Control: one byte changed in a loose copy above the real folder changes the reader's digest.
        var (image, controlPath, controlDigest) = control!.Value;
        var mutated = Assert.IsType<byte[]>(folder!.TryReadAllBytes(controlPath));
        Assert.Equal(controlDigest, Cut1aFixtureResolver.Sha256(mutated));
        // A reserved DDS header byte survives PS3 reconstruction without corrupting either compressed stream.
        var position = mutated.AsSpan().StartsWith("3PZO"u8) ? 0x2B : mutated.Length / 2;
        mutated[position] ^= 0xFF;
        var mutatedDigest = Cut1aFixtureResolver.Sha256(mutated);
        Assert.NotEqual(controlDigest, mutatedDigest);
        using var layered = new LayeredGameFileSystem([new MemoryGameFileSystem("control", (controlPath, mutated)), folder!],
            ownsLayers: false);
        var controlDocument = ReadWithCompanions(bytes, file, layered);
        var controlRow = IndexedRows(controlDocument, NifModelTextureSource.TextureKind)
            .Single(r => string.Equals(Text(r.Payload["resolution"]!["path"]), controlPath, StringComparison.Ordinal));
        var controlSha = controlDocument.Images[controlRow.Index].Source!.Original!.Sha256;
        Assert.Equal(mutatedDigest, Text(controlRow.Payload["resolution"]!["sha256"]));
        Assert.NotEqual(document.Images[image].Source!.Original!.Sha256, controlSha);
        Assert.Equal(ExpectedImageDigest(mutated, mutatedDigest), controlSha);
    }

    /// <summary>Hashes the retail image independently of the model reader and its decoder.</summary>
    private static string ExpectedImageDigest(byte[] member, string memberDigest)
    {
        if (!member.AsSpan().StartsWith("3PZO"u8))
        {
            return memberDigest;
        }

        // The embedded DDS header has 31 big-endian words after its magic. The exported DDS is little-endian.
        Span<byte> header = stackalloc byte[128];
        "DDS "u8.CopyTo(header);
        for (var offset = 4; offset < header.Length; offset += 4)
        {
            var word = BinaryPrimitives.ReadUInt32BigEndian(member.AsSpan(8 + offset));
            BinaryPrimitives.WriteUInt32LittleEndian(header[offset..], word);
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);
        var split = BinaryPrimitives.ReadInt32BigEndian(member.AsSpan(136));
        // A zero split has one zlib stream. With two, the second holds the top mip and precedes the first in the DDS.
        AppendInflated(140 + split, member.Length - 140 - split);
        if (split > 0)
        {
            AppendInflated(140, split);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());

        void AppendInflated(int offset, int length)
        {
            using var input = new MemoryStream(member, offset, length, writable: false);
            using var stream = new ZLibStream(input, CompressionMode.Decompress);
            Span<byte> buffer = stackalloc byte[4096];
            int count;
            while ((count = stream.Read(buffer)) > 0)
            {
                hash.AppendData(buffer[..count]);
            }
        }
    }

    /// <summary>Reads the model with BMT's companion resolver over the given file system (not owned by the resolver).</summary>
    private static ModelDocument ReadWithCompanions(byte[] bytes, Cut1aCoverFile file, IGameFileSystem fileSystem)
    {
        var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label, ownsFileSystem: false);
        try
        {
            return NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: file.DataRelativePath).Document;
        }
        finally
        {
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The layer the reader read from must be the layer the independent walk found first.</summary>
    private static void CompareLayer(JsonObject expected, string? provenance, string where, List<string> mismatches)
    {
        var layer = Text(expected["layer"]);
        if (layer is null || provenance is null)
        {
            return;
        }

        var actualLayer = provenance.EndsWith(".bsa", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(provenance)
            : "loose";
        if (!string.Equals(layer, actualLayer, StringComparison.OrdinalIgnoreCase))
        {
            mismatches.Add($"{where}: read from '{actualLayer}', the independent walk resolves it in '{layer}' first.");
        }
    }

    /// <summary>An Xbox companion the reader did (not) add must be one the independent walk did (not) find.</summary>
    private static void CompareCompanion(JsonObject entries, JsonObject companion, string where, List<string> mismatches)
    {
        var path = Text(companion["path"])!;
        var key = path.Replace('/', '\\').ToLowerInvariant();
        if (!entries.TryGetPropertyValue(key, out var value) || value is not JsonObject expected)
        {
            mismatches.Add($"{where}: the reader looked for the companion '{path}', which the probe did not consider.");
            return;
        }

        var readerFound = companion["image"] is JsonValue image && image.TryGetValue<int>(out _);
        var walkFound = Text(expected["path"]) is not null;
        if (readerFound != walkFound)
        {
            mismatches.Add($"{where}: the companion '{path}' is {(readerFound ? "bound" : "absent")} for the reader but " +
                           $"{(walkFound ? "present" : "absent")} for the independent walk.");
        }
    }
}
