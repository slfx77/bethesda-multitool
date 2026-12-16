using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     New Vegas on the Xbox 360 against its PC release: the packed collision shapes of every model that both hold with
///     the same number of them. Such a shape states its radius and scale twice, on the console in two byte orders; the
///     converted shape must hold the PC's values in both places.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifNewVegasXboxCollisionTwinRetailTests
{
    private const string Shape = "bhkPackedNiTriStripsShape";
    private const string Archive = "Fallout - Meshes.bsa";
    private const string Xbox = @"Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data\";
    private const string Pc = @"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\";

    [Fact]
    public void EveryPackedShape_HasThePcReleasesRadiusAndScale()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        using var xbox = Open(Xbox);
        using var pc = Open(Pc);
        var twins = pc.Archive.AllFiles.ToDictionary(file => file.FullPath, StringComparer.OrdinalIgnoreCase);
        var different = new ConcurrentQueue<string>();
        var counts = new int[3];
        var models = xbox.Archive.AllFiles.Where(file => twins.ContainsKey(file.FullPath) &&
                                                         file.FullPath.EndsWith(".nif", StringComparison.Ordinal));
        foreach (var batch in models.Chunk(256))
        {
            var pairs = batch.Select(file => (file.FullPath, Xbox: xbox.ExtractFile(file),
                Pc: pc.ExtractFile(twins[file.FullPath]))).ToArray();
            Parallel.ForEach(pairs, new ParallelOptions { CancellationToken = token }, pair =>
            {
                if (Shapes(pair.Xbox).Length == 0)
                {
                    return;
                }

                var converted = Shapes(Assert.IsType<byte[]>(NifConverter.Convert(pair.Xbox).OutputData));
                var stored = Shapes(pair.Pc);
                if (converted.Length != stored.Length)
                {
                    Interlocked.Increment(ref counts[2]);
                    return;
                }

                Interlocked.Increment(ref counts[0]);
                Interlocked.Add(ref counts[1], stored.Length);
                if (!converted.SequenceEqual(stored))
                {
                    different.Enqueue($"{pair.FullPath}: {string.Join(' ', converted)} and {string.Join(' ', stored)}");
                }
            });
        }

        Assert.True(different.IsEmpty, $"{different.Count} differ: " + string.Join('\n', different.Order().Take(40)));
        Assert.Equal("models 6259, shapes 7419, other counts 0",
            $"models {counts[0]}, shapes {counts[1]}, other counts {counts[2]}");
    }

    /// <summary>The radius, the scale and their copies of each packed shape, in file order.</summary>
    private static string[] Shapes(byte[] model)
    {
        return (NifParser.Parse(model)?.Blocks ?? []).Where(static block => block.TypeName == Shape)
            .Select(block => Convert.ToHexString(model.AsSpan(block.DataOffset + 8, 4)) +
                             Convert.ToHexString(model.AsSpan(block.DataOffset + 16, 36))).ToArray();
    }

    private static BsaExtractor Open(string data)
    {
        var path = RealAssetPaths.SampleFile(data + Archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(data + Archive));
        return new BsaExtractor(path!);
    }
}
