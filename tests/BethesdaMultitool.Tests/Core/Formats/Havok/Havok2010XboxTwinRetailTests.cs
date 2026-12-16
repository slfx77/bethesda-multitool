using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>
///     Skyrim's Xbox 360 disc holds the same 6,145 Havok files as the PC disc, written big-endian. Every one of them,
///     the behavior graphs included, must read to the objects of its PC twin, on which the reader has long been tested.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Havok2010XboxTwinRetailTests
{
    private const string Archive = "Skyrim - Animations.bsa";

    private const string Xbox = @"Builds\The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)\extracted\Data\";
    private const string Pc = @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data\";

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Properties = new();

    /// <summary>
    ///     Thirteen paired moves whose animations the two releases store differently, and three files in which the name
    ///     of one clip ends in .HKX on the Xbox disc and in .hkx on the PC's: a behavior graph and the lists of the two
    ///     default characters. All other files hold the same data.
    /// </summary>
    private static readonly string[] Different =
    [
        @"meshes\actors\character\animations\paired_1hmkillmovec.hkx",
        @"meshes\actors\character\animations\paired_1hmkillmoveg.hkx",
        @"meshes\actors\character\animations\paired_1hmkillmovej.hkx",
        @"meshes\actors\character\animations\paired_1hmkillmovem.hkx",
        @"meshes\actors\character\behaviors\1hm_behavior.hkx",
        @"meshes\actors\character\characters female\defaultfemale.hkx",
        @"meshes\actors\character\characters\defaultmale.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_1hmkillmovedragonrodeoslash.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_1hmkillmovedragonrodeostabshort.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_2hmkillmovedragonslash.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_2hwkillmovedragonrodeoslash.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_2hwkillmovedragonslash.hkx",
        @"meshes\actors\sharedkillmoves\human&dragon\paired_dragonmount.hkx",
        @"meshes\actors\sharedkillmoves\human&werewolf\paired_ww_pairedfeedingwithhuman.hkx",
        @"meshes\actors\sharedkillmoves\human&werewolf\paired_ww_pairedmaulingwithhuman.hkx",
        @"meshes\actors\sharedkillmoves\human&wolf\paired_extractwerewolfspirit.hkx"
    ];

    [Fact]
    public void EveryXboxFileReadsToTheObjectsOfItsPcTwin()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        using var xbox = Open(Xbox);
        using var pc = Open(Pc);
        var twins = pc.Archive.AllFiles.ToDictionary(file => file.FullPath, StringComparer.OrdinalIgnoreCase);
        var different = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var count = 0;
        var files = xbox.Archive.AllFiles.Where(static file =>
            file.FullPath.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase));
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            var bytes = xbox.ExtractFile(file);
            Assert.Equal(0, bytes[17]);
            var first = Havok2010PackfileReader.Read(bytes, token);
            var twin = pc.ExtractFile(twins[file.FullPath]);
            var second = Havok2010PackfileReader.Read(twin, token);
            count++;
            if (Difference(first, second, "") is { } where)
            {
                different.Add(file.FullPath.ToLowerInvariant(), where);
            }
        }

        Assert.Equal(6145, count);
        Assert.True(Different.SequenceEqual(different.Keys),
            string.Join('\n', different.Select(static item => item.Key + item.Value)));
    }

    private static BsaExtractor Open(string data)
    {
        var path = RealAssetPaths.SampleFile(data + Archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(data + Archive));
        return new BsaExtractor(path!);
    }

    /// <summary>The first property in which two object trees differ; the stored bytes are left out.</summary>
    private static string? Difference(object? first, object? second, string at)
    {
        if (first is null || second is null)
        {
            return ReferenceEquals(first, second) ? null : at;
        }

        if (first is ImmutableArray<byte> data)
        {
            return data.AsSpan().SequenceEqual(((ImmutableArray<byte>)second).AsSpan()) ? null : at;
        }

        if (first is IEnumerable list and not string)
        {
            var left = list.Cast<object?>().ToArray();
            var right = ((IEnumerable)second).Cast<object?>().ToArray();
            return left.Length != right.Length
                ? $"{at}: {left.Length} and {right.Length}"
                : left.Select((item, index) => Difference(item, right[index], $"{at}[{index}]"))
                    .FirstOrDefault(found => found is not null);
        }

        var type = first.GetType();
        if (type.IsPrimitive || type.IsEnum || type.Namespace!.StartsWith("System", StringComparison.Ordinal))
        {
            return first.Equals(second) ? null : $"{at}: {first} and {second}";
        }

        return Properties.GetOrAdd(type, owner => owner.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => property.Name != nameof(Havok2010Packfile.SourceBytes))
            .Select(property =>
                Difference(property.GetValue(first), property.GetValue(second), $"{at}.{property.Name}"))
            .FirstOrDefault(found => found is not null);
    }
}
