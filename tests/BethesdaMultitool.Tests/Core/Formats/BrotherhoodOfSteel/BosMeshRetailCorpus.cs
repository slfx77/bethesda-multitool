using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>One section of a retail clump, by its clump's path relative to the data root.</summary>
/// <param name="Relative">The clump's path relative to <c>DATA</c> or <c>resx</c>.</param>
/// <param name="Path">The clump's full path.</param>
/// <param name="Section">The section.</param>
internal readonly record struct BosRetailSection(string Relative, string Path, BosClumpSection Section);

/// <summary>
///     The retail clumps the S8 Bucket-B tests walk (BoS level plan, slice S8): every <c>.clp</c> under the PS2 build's
///     <c>DATA</c> or the Xbox build's <c>extracted/resx</c>, opened by header, table and page 0 only
///     (<see cref="BosClumpFile.TryOpen" />), sections read one at a time.
/// </summary>
/// <remarks>
///     Every caller is a Bucket-B class, <c>[Trait("Category", TestCategories.BucketB)]</c>: the two lookups call
///     <see cref="BucketBTestGuard.SkipUnlessEnabled" />, which also checks the calling test's effective trait at run
///     time.
/// </remarks>
internal static class BosMeshRetailCorpus
{
    /// <summary>The bytes of a section's head the shape gates read (the offset table of 127 submeshes ends at 0x228).</summary>
    public const int HeadLength = 4096;

    /// <summary>The PS2 build's <c>DATA</c> directory, or a skip.</summary>
    public static string RequirePs2Data()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("the Fallout: Brotherhood of Steel PS2 build"));
        var data = System.IO.Path.Combine(build, "DATA");
        Assert.SkipWhen(!Directory.Exists(data), RealAssetPaths.SkipMessage("the PS2 build's DATA directory"));
        return data;
    }

    /// <summary>The Xbox build's <c>extracted/resx</c> directory, or a skip.</summary>
    public static string RequireXboxResx()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null,
            RealAssetPaths.SkipMessage("the extracted Fallout: Brotherhood of Steel Xbox disc"));
        var resx = System.IO.Path.Combine(extracted, "resx");
        Assert.SkipWhen(!Directory.Exists(resx), RealAssetPaths.SkipMessage("the Xbox disc's resx directory"));
        return resx;
    }

    /// <summary>Every <c>.clp</c> file under <paramref name="root" />, in ordinal path order.</summary>
    public static List<string> ClumpFiles(string root)
    {
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(static path => string.Equals(System.IO.Path.GetExtension(path), ".clp",
                StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Every section of every clump under <paramref name="root" /> that opens; the refused clumps counted.</summary>
    public static List<BosRetailSection> Sections(string root, out int opened, out int refused)
    {
        var sections = new List<BosRetailSection>();
        opened = 0;
        refused = 0;
        foreach (var path in ClumpFiles(root))
        {
            using var stream = File.OpenRead(path);
            if (!BosClumpFile.TryOpen(stream, System.IO.Path.GetFileName(path), out var clump, out _))
            {
                refused++;
                continue;
            }

            opened++;
            var relative = System.IO.Path.GetRelativePath(root, path);
            sections.AddRange(clump.Sections.Select(section => new BosRetailSection(relative, path, section)));
        }

        return sections;
    }

    /// <summary>The first <paramref name="limit" /> bytes of a section (all of it when shorter).</summary>
    public static byte[] Read(BosRetailSection section, int limit = int.MaxValue)
    {
        using var stream = File.OpenRead(section.Path);
        var length = Math.Min(section.Section.Size, limit);
        var bytes = new byte[length];
        stream.Seek(section.Section.Offset, SeekOrigin.Begin);
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The twin key of a section: its clump's relative path in lower case with forward slashes, and its tag.</summary>
    public static (string Clump, uint Tag) TwinKey(BosRetailSection section)
    {
        return (section.Relative.Replace('\\', '/').ToLowerInvariant(), section.Section.Tag);
    }
}
