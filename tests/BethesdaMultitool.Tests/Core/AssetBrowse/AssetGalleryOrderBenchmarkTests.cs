using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A measurement, never a gate: the gallery order index on a synthetic listing shaped like Fallout 4's root with
///     Include subfolders on (505,630 rows; paths of four to seven segments; names with digit runs and shared
///     prefixes; the extensions .dds, .nif, .hkx, .wav, .fuz and .bgsm in shares like the game's; generated from a
///     fixed seed, no game data). It prints, with the processor count, the milliseconds of the index build (keys and
///     ranks), of ordering for the first sort (Name ascending, a stored sort), a Name sort descending (a header
///     click), a Type sort and a Size sort, and of the old comparison sort for the same Name order. It asserts nothing
///     about time (a machine under load must not fail a suite); it asserts that the index's order equals the
///     comparison sort's on a 5,000-row sample. Explicit: run it by name (--explicit on).
/// </summary>
[Trait("Category", TestCategories.Benchmark)]
public sealed class AssetGalleryOrderBenchmarkTests
{
    /// <summary>Fallout 4's root with Include subfolders on, as look 24 counted it.</summary>
    private const int ListingRows = 505_630;

    /// <summary>The rows of the sample whose order is checked against the comparison sort.</summary>
    private const int SampleRows = 5_000;

    /// <summary>The generator's seed.</summary>
    private const int Seed = 20261117;

    /// <summary>Folder segments; a path takes four to seven of them, some numbered.</summary>
    private static readonly string[] Segments =
    [
        "meshes",
        "textures",
        "sound",
        "voice",
        "materials",
        "precombined",
        "actors",
        "character",
        "facegendata",
        "facegeom",
        "Fallout4.esm",
        "architecture",
        "buildings",
        "interiors",
        "landscape",
        "effects",
        "weapons",
        "clutter",
        "setdressing",
        "npcs"
    ];

    /// <summary>Name prefixes shared by many files.</summary>
    private static readonly string[] Prefixes =
    [
        "",
        "0001A2",
        "000F",
        "Chair",
        "rock",
        "fx_",
        "Wall",
        "NPCM",
        "DLC01",
        "trim_"
    ];

    /// <summary>The extensions and their Type captions, each repeated to its share (of twenty).</summary>
    private static readonly (string Extension, string Type)[] Extensions =
    [
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("dds", "Texture"),
        ("nif", "Model"),
        ("nif", "Model"),
        ("nif", "Model"),
        ("nif", "Model"),
        ("nif", "Model"),
        ("nif", "Model"),
        ("hkx", "Raw"),
        ("hkx", "Raw"),
        ("wav", "Audio"),
        ("fuz", "Audio"),
        ("fuz", "Audio"),
        ("fuz", "Audio"),
        ("bgsm", "Text")
    ];

    /// <summary>Source labels: the loose folder and archives.</summary>
    private static readonly string[] Sources =
    [
        "Data",
        "Fallout4 - Meshes.ba2",
        "Fallout4 - MeshesExtra.ba2",
        "Fallout4 - Textures1.ba2",
        "Fallout4 - Voices.ba2",
        "Fallout4 - Sounds.ba2"
    ];

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the benchmark.</summary>
    /// <param name="output">Where the figures are written.</param>
    public AssetGalleryOrderBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Measures the build and four orders of the full listing; checks the order on a sample.</summary>
    [Fact(Explicit = true)]
    public void OrderIndex_Fallout4ShapedRoot_Cost()
    {
        var token = TestContext.Current.CancellationToken;
        var rows = GeneratedRows(ListingRows);
        var all = Enumerable.Range(0, rows.Length).ToList();
        var nameAscending = new AssetGallerySort(AssetGalleryColumn.Name, true);
        var nameDescending = new AssetGallerySort(AssetGalleryColumn.Name, false);
        var typeAscending = new AssetGallerySort(AssetGalleryColumn.Type, true);
        var sizeDescending = new AssetGallerySort(AssetGalleryColumn.Size, false);

        var timer = Stopwatch.StartNew();
        var index = AssetGalleryOrderIndex.Build(rows, token);
        var build = timer.Elapsed;
        var first = Time(() => index.Order(nameAscending, all, null, token));
        var name = Time(() => index.Order(nameDescending, all, null, token));
        var type = Time(() => index.Order(typeAscending, all, null, token));
        var size = Time(() => index.Order(sizeDescending, all, null, token));
        var old = Time(() => nameAscending.Order(all, row => rows[row]));

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{rows.Length:N0} rows; {Environment.ProcessorCount} logical processors."));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"index build (keys and ranks): {build.TotalMilliseconds:F1} ms"));
        var firstTotal = build + first;
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"first sort (Name ascending): order {first.TotalMilliseconds:F1} ms"));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"first sort, total with the build: {firstTotal.TotalMilliseconds:F1} ms"));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Name sort descending: order {name.TotalMilliseconds:F1} ms"));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Type sort: order {type.TotalMilliseconds:F1} ms"));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Size sort descending: order {size.TotalMilliseconds:F1} ms"));
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"old comparison sort, Name ascending: {old.TotalMilliseconds:F1} ms"));

        var sample = rows.Take(SampleRows).ToArray();
        var sampleRows = Enumerable.Range(0, sample.Length).ToList();
        var sampleIndex = AssetGalleryOrderIndex.Build(sample, token);
        List<AssetGallerySort> sorts = [nameAscending, nameDescending, typeAscending, sizeDescending];
        foreach (var sort in sorts)
        {
            var present = sort.Order(sampleRows, row => sample[row]);
            Assert.True(present.SequenceEqual(sampleIndex.Order(sort, sampleRows, null, token)),
                $"The {sort} order of the sample differs from the comparison sort.");
        }
    }

    /// <summary>The time one call takes.</summary>
    /// <param name="action">The call.</param>
    /// <returns>Its wall time.</returns>
    private static TimeSpan Time(Func<int[]> action)
    {
        var timer = Stopwatch.StartNew();
        _ = action();
        return timer.Elapsed;
    }

    /// <summary>The synthetic listing, the same on every run.</summary>
    /// <param name="count">The rows.</param>
    /// <returns>The rows in a listing's order: folder by folder, names in each folder in builder order.</returns>
    private static AssetGalleryRowValues[] GeneratedRows(int count)
    {
        var random = new Random(Seed);
        var stamp = new DateTime(2015, 11, 10, 0, 0, 0, DateTimeKind.Utc);
        var rows = new AssetGalleryRowValues[count];
        var row = 0;
        while (row < count)
        {
            var depth = random.Next(4, 8);
            var segments = new string[depth];
            for (var level = 0; level < depth; level++)
            {
                var segment = Segments[random.Next(Segments.Length)];
                segments[level] = random.Next(3) == 0
                    ? segment + random.Next(0, 40).ToString("00", CultureInfo.InvariantCulture)
                    : segment;
            }

            var folder = string.Join('\\', segments);
            var source = Sources[random.Next(Sources.Length)];
            var files = Math.Min(count - row, random.Next(1, 400));
            var prefix = Prefixes[random.Next(Prefixes.Length)];
            var names = new string[files];
            for (var file = 0; file < files; file++)
            {
                var (extension, _) = Extensions[random.Next(Extensions.Length)];
                var digits = random.Next(0, 3) switch
                {
                    0 => random.Next(0, 100_000).ToString("X8", CultureInfo.InvariantCulture),
                    1 => random.Next(0, 1000).ToString(CultureInfo.InvariantCulture),
                    _ => random.Next(0, 50).ToString("000", CultureInfo.InvariantCulture)
                };
                var tail = random.Next(4) == 0 ? "_d" : string.Empty;
                var shown = random.Next(10) == 0 ? extension.ToUpperInvariant() : extension;
                names[file] = prefix + digits + tail + "." + shown;
            }

            Array.Sort(names, StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                var extension = name[(name.LastIndexOf('.') + 1)..].ToLowerInvariant();
                var type = Array.Find(Extensions, entry => entry.Extension == extension).Type;
                DateTime? modified = source == "Data" ? stamp.AddMinutes(random.Next(0, 100_000)) : null;
                rows[row++] = new AssetGalleryRowValues(name, type, random.Next(64, 4_000_000), modified, null, null,
                    source, folder);
            }
        }

        return rows;
    }
}
