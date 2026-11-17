using System.Globalization;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP member catalog on every member of the six dated UMD
///     builds, against the PSP-CLUMP member census
///     (<c>TestOutput/mobile-20261111/PSP-CLUMP/measure/census-&lt;date&gt;.txt</c>, printed by
///     <c>OblivionPspMemberCensusTool</c>, which walks the members with the entry, RWS and zone readers on its own and
///     does not call the catalog). Every pinned number names its census line, except the six suffixed-member counts,
///     which the first run measured (see <c>SuffixedMembers</c>).
/// </summary>
/// <remarks>
///     The census and the catalog share the readers underneath (the strict entry reader, the RWS top-level reader, the
///     zone rule), so these tests check how the catalog puts them together (ordinals, roles, models, labels, addresses,
///     refusals), not the readers themselves; the census's name rule is the catalog's name rule by construction.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspMemberCatalogRetailTests(ITestOutputHelper output)
{
    private const string StrictPrefix = "the member does not read strictly: ";

    /// <summary>The census numbers per build (see <see cref="BuildPins" /> for the line of each).</summary>
    private static readonly Dictionary<string, BuildPins> Pins = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = new BuildPins(64, 2, 6, 56, 92, 91, 182, 9, 6, 3, 0, 50, 50, 5, 0),
        ["2006-11-21"] = new BuildPins(126, 61, 93, 449, 201, 200, 2_715, 115, 93, 22, 0, 11, 11, 0, 1),
        ["2007-1-11"] = new BuildPins(137, 71, 99, 481, 193, 192, 1_346, 126, 99, 27, 1, 11, 11, 0, 0),
        ["2007-1-31"] = new BuildPins(138, 72, 101, 510, 200, 199, 1_433, 127, 101, 26, 1, 11, 11, 0, 0),
        ["2007-2-1"] = new BuildPins(138, 72, 101, 510, 200, 199, 1_433, 127, 101, 26, 1, 11, 11, 0, 0),
        ["2007-4-27"] = new BuildPins(87, 3, 55, 147, 80, 79, 598, 74, 55, 19, 3, 13, 13, 0, 1)
    };

    // Measured: the members in which ANY resource label (models, dictionaries, animations and every other resource)
    // carries the " (resource N)" suffix. No census line counts it (M4L counts model labels only); the values are the
    // first run's ("suffixed members" in the test output of Addresses_AreUnique; the Mobile clone's run of November 17,
    // 2026, the package as first authored: TestOutput/mobile-20261111/BUILDS/test-031-retail-psp.log).
    private static readonly Dictionary<string, int> SuffixedMembers = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = 0,
        ["2006-11-21"] = 15,
        ["2007-1-11"] = 2,
        ["2007-1-31"] = 2,
        ["2007-2-1"] = 2,
        ["2007-4-27"] = 5
    };

    /// <summary>
    ///     Every member of the build reads as the census counts it: the members, the zones, the members with a model and
    ///     the models; the largest resource count and the largest ordinal; the resources of every strictly read member;
    ///     the RenderWare-named members, of which every one holds a model or only dictionaries; the RWS resources without
    ///     a CLUMP. Catches: an RWS without a CLUMP counted as a model (the model total moves by M6R's 1 or 3); ordinals
    ///     over every chunk (the largest ordinal moves); a RenderWare member refused (neither would not be 0); a zone rule
    ///     other than the catalog's (the zone count moves).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void EveryMember_ReadsAsTheCensus(string date)
    {
        var pins = Pins[date];
        var rows = ReadBuild(date);
        var catalogs = rows.Select(static row => row.Catalog).OfType<OblivionPspMemberCatalog>().ToArray();
        var renderWare = rows.Where(static row => OblivionPspMemberCatalog.IsRenderWareMemberName(row.Name)).ToArray();

        Assert.Equal(pins.Members, rows.Count);
        Assert.Equal(pins.Zones, catalogs.Count(static catalog => catalog.DeclaresZone));
        Assert.Equal(pins.ModelMembers, catalogs.Count(static catalog => catalog.Models.Count > 0));
        Assert.Equal(pins.Models, catalogs.Sum(static catalog => catalog.Models.Count));
        Assert.Equal(pins.MaxResources, catalogs.Max(static catalog => catalog.Resources.Count));
        Assert.Equal(pins.MaxOrdinal, catalogs.SelectMany(static catalog => catalog.Resources)
            .Max(static resource => resource.Ordinal));
        Assert.Equal(pins.Resources, catalogs.Sum(static catalog => catalog.Resources.Count));
        Assert.Equal(pins.RenderWareMembers, renderWare.Length);
        Assert.Equal(pins.RenderWareWithModel, renderWare.Count(static row => row.Catalog?.Models.Count > 0));
        Assert.Equal(pins.RenderWareDictionariesOnly, renderWare.Count(static row =>
            row.Catalog is { } catalog && catalog.Models.Count == 0 && catalog.TextureDictionaries.Count > 0));
        Assert.Equal(0, renderWare.Count(static row =>
            row.Catalog is null || (row.Catalog.Models.Count == 0 && row.Catalog.TextureDictionaries.Count == 0)));
        Assert.Equal(pins.RwsWithoutClump, catalogs.SelectMany(static catalog => catalog.Resources)
            .Count(static resource => resource.Role == OblivionPspMemberRole.RwsWithoutClump));
        Assert.All(catalogs.SelectMany(static catalog => catalog.Resources), static resource =>
            Assert.Equal(resource.Role == OblivionPspMemberRole.Rws, resource.FirstClump.HasValue));
    }

    /// <summary>
    ///     ADDENDUM section 4's kind rule, BY NAME for every member: the catalog refuses a member, with the strict reader's
    ///     prefix, exactly when its name is not a RenderWare member's and does not end in ".txd"; a ".txd" member reads as
    ///     a loose dictionary and no other member does. The counts are the census's (refused M11, ext|other M10, ext|txd
    ///     M10). Catches: a RenderWare-named member the strict reader refuses (the census prints the refused names of five
    ///     builds in full and 20 of 2006-6-9's 50; this test names every member); a non-RenderWare member read as a model
    ///     member; a loose dictionary refused or read by the strict reader.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void StrictRefusals_AreTheExtOtherMembers(string date)
    {
        var pins = Pins[date];
        var rows = ReadBuild(date);

        foreach (var row in rows)
        {
            var loose = row.Name.EndsWith(".txd", StringComparison.OrdinalIgnoreCase);
            var refused = !OblivionPspMemberCatalog.IsRenderWareMemberName(row.Name) && !loose;
            Assert.True(refused == (row.Catalog is null), row.Name + ": " + (row.Error ?? "reads"));
            if (row.Catalog is null)
            {
                Assert.StartsWith(StrictPrefix, row.Error, StringComparison.Ordinal);
            }
            else
            {
                Assert.True(loose == (row.Catalog.Shape == OblivionPspMemberShape.LooseDictionary), row.Name);
            }
        }

        var refusedCount = rows.Count(static row => row.Catalog is null);
        Assert.Equal(pins.StrictRefused, refusedCount);
        Assert.Equal(pins.ExtOther, refusedCount);
        Assert.Equal(pins.LooseDictionaries,
            rows.Count(static row => row.Catalog?.Shape == OblivionPspMemberShape.LooseDictionary));
    }

    /// <summary>
    ///     Every model of the pack has an address, no other resource has one, no two addresses of the pack fold equal,
    ///     and each reads back to its member, ordinal and role; every label is unique within its member after the suffix;
    ///     the members whose MODELS repeat a label before the suffix are the census's (M4L tierA_dupLabels: one in
    ///     2006-11-21 and one in 2007-4-27), and each such model carries " (resource N)". The members with ANY suffixed
    ///     label are measured by the first run (no census line holds them). Catches: an address by label (it would not read
    ///     back to an ordinal, and the repeated labels of M4L would collide); no suffix (labels repeat in two builds); a
    ///     suffix on every label (the measured count and the per-model check); addresses compared with case (no two fold
    ///     equal: M4A namesFoldingEqual 0).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void Addresses_AreUnique(string date)
    {
        var pins = Pins[date];
        var catalogs = ReadBuild(date).Select(static row => row.Catalog).OfType<OblivionPspMemberCatalog>().ToArray();
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var repeatedModelLabels = new List<string>();
        var suffixed = 0;
        foreach (var catalog in catalogs)
        {
            foreach (var resource in catalog.Resources)
            {
                Assert.Equal(resource.IsModel, resource.Address is not null);
                if (resource.Address is null)
                {
                    continue;
                }

                Assert.True(addresses.Add(resource.Address), resource.Address);
                Assert.True(OblivionPspMemberCatalog.TryParseAddress(resource.Address, out var entryName,
                    out var ordinal, out var role), resource.Address);
                Assert.Equal(catalog.EntryName, entryName);
                Assert.Equal(resource.Ordinal, ordinal);
                Assert.Equal(resource.Role, role);
            }

            var labels = catalog.Resources.Select(static resource => resource.Label).ToArray();
            Assert.Equal(labels.Length, labels.Distinct(StringComparer.Ordinal).Count());

            var rawLabels = catalog.Resources.Select(static resource => OblivionPspMemberCatalog.LabelOf(
                resource.Wrapper, resource.Ordinal, resource.Role, resource.AttachedBy)).ToArray();
            suffixed += catalog.Resources.Any(resource => resource.Label != rawLabels[resource.Ordinal]) ? 1 : 0;
            var repeatedModels = catalog.Models
                .GroupBy(model => rawLabels[model.Ordinal], StringComparer.Ordinal)
                .Where(static group => group.Count() > 1)
                .SelectMany(static group => group)
                .ToArray();
            if (repeatedModels.Length == 0)
            {
                continue;
            }

            repeatedModelLabels.Add(catalog.EntryName);
            Assert.All(repeatedModels, model => Assert.Equal(
                rawLabels[model.Ordinal] + " (resource " + model.Ordinal.ToString(CultureInfo.InvariantCulture) + ")",
                model.Label));
        }

        output.WriteLine(date + ": members whose models repeat a label: " + string.Join(", ", repeatedModelLabels));
        output.WriteLine(date + ": suffixed members " + suffixed.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(pins.Models, addresses.Count);
        Assert.Equal(pins.RepeatedModelLabelMembers, repeatedModelLabels.Count);
        // Measured by the first run (see SuffixedMembers).
        Assert.Equal(SuffixedMembers[date], suffixed);
    }

    /// <summary>
    ///     Three resources the census lists by name (M4S): 2006-6-9 1_1_Prison 5, a CLUMP with no Name, labeled by its
    ///     authoring stem; 1_1_Prison 6, an RWS labeled by its Name (extension kept, as the Name stores it); 2007-1-31
    ///     Armour 7, a CLUMP labeled by its Name. Catches: the stem before the Name (6 would read its GUID stem); the
    ///     extension dropped from a Name; an ordinal off by one.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="member">The member's name.</param>
    /// <param name="ordinal">The resource's ordinal.</param>
    /// <param name="label">The census's label column (Name, else stem).</param>
    /// <param name="rowText">The row text.</param>
    /// <param name="address">The address.</param>
    [Theory]
    [InlineData("2006-6-9", "1_1_Prison", 5, "{BFA982CC-0DAC-43D0-BD69-ED774BDBCE09}",
        "0005 clump: {BFA982CC-0DAC-43D0-BD69-ED774BDBCE09}", "1_1_Prison/0005.clump")]
    [InlineData("2006-6-9", "1_1_Prison", 6, "SFX_Wall_Torchc.rws", "0006 rws: SFX_Wall_Torchc.rws",
        "1_1_Prison/0006.rws")]
    [InlineData("2007-1-31", "Armour", 7, "ARM_HEAVYDAEDRIC", "0007 clump: ARM_HEAVYDAEDRIC", "Armour/0007.clump")]
    public void Labels_KnownCases(string date, string member, int ordinal, string label, string rowText, string address)
    {
        var root = BuildRoot(date);
        using var install = OblivionPspWorldInstall.Open(root);
        var entry = install.Archive.Find(member);
        Assert.NotNull(entry);
        var catalog = OblivionPspMemberCatalog.TryRead(entry.Name, install.Read(entry), out var error);
        Assert.True(catalog is not null, error);

        var resource = catalog.Resources[ordinal];
        Assert.Equal(label, resource.Label);
        Assert.Equal(rowText, resource.RowText);
        Assert.Equal(address, resource.Address);
    }

    /// <summary>Every member of the build, read one at a time, with its catalog or its refusal.</summary>
    private static List<MemberRow> ReadBuild(string date)
    {
        var root = BuildRoot(date);
        var token = TestContext.Current.CancellationToken;
        var rows = new List<MemberRow>();
        using var install = OblivionPspWorldInstall.Open(root);
        // Bound: the pack's entries (at most 138 in a retail pack), one entry's bytes held at a time.
        foreach (var entry in install.Archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var catalog = OblivionPspMemberCatalog.TryRead(entry.Name, install.Read(entry), out var error);
            rows.Add(new MemberRow(entry.Name, catalog, error));
        }

        return rows;
    }

    /// <summary>The build's root, or a skip when Bucket B is off or the build is not staged.</summary>
    private static string BuildRoot(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return root;
    }

    /// <summary>One member: its name and its catalog, or the reason it has none.</summary>
    /// <param name="Name">The member's name.</param>
    /// <param name="Catalog">The catalog, or null.</param>
    /// <param name="Error">The refusal, or null.</param>
    private sealed record MemberRow(string Name, OblivionPspMemberCatalog? Catalog, string? Error);

    /// <summary>The census numbers of one build.</summary>
    /// <param name="Members">M1T members.</param>
    /// <param name="Zones">M1T zones.</param>
    /// <param name="ModelMembers">M1T modelMembers.</param>
    /// <param name="Models">M1T modelsTotal (and M4 models).</param>
    /// <param name="MaxResources">M3 maxResources.</param>
    /// <param name="MaxOrdinal">M3 maxOrdinal.</param>
    /// <param name="Resources">M11 strictWrappers (the resources of every strictly read member).</param>
    /// <param name="RenderWareMembers">M10 rw|entry and M10R rwMembers.</param>
    /// <param name="RenderWareWithModel">M10R withModel.</param>
    /// <param name="RenderWareDictionariesOnly">M10R dictionariesOnly.</param>
    /// <param name="RwsWithoutClump">M6R noClump.</param>
    /// <param name="StrictRefused">M11 strictRefused.</param>
    /// <param name="ExtOther">M10 ext|other.</param>
    /// <param name="LooseDictionaries">M10 ext|txd (no line: 0).</param>
    /// <param name="RepeatedModelLabelMembers">M4L tierA_dupLabels.</param>
    private sealed record BuildPins(
        int Members,
        int Zones,
        int ModelMembers,
        int Models,
        int MaxResources,
        int MaxOrdinal,
        int Resources,
        int RenderWareMembers,
        int RenderWareWithModel,
        int RenderWareDictionariesOnly,
        int RwsWithoutClump,
        int StrictRefused,
        int ExtOther,
        int LooseDictionaries,
        int RepeatedModelLabelMembers);
}
