using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the template characters' bodies and heads on the six Oblivion PSP
///     prototype builds, against <c>p2-&lt;build&gt;.txt</c> of <c>psp_actors_p15.py</c>
///     (<c>TestOutput/mobile-20261111/PSP-ACTORS/measure/survey/</c>), which shares no code with the reader: its
///     <c>HASOWN</c> lines give each template's own CLUMP and its <c>PART</c> lines the part a stored name finds.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspActorBodyRetailTests
{
    /// <summary>
    ///     Per build: the characters, those with a body of their own, those with a body part, those with no body, and those
    ///     whose head part is found. The survey has the enemy templates only and counts 2007-4-27's paper doll, of another
    ///     class (24 for 23); the player template with a CLUMP is one more in 2006-6-9 and 2006-11-21. June has no part
    ///     names and no survey lines: its three templates are its three members of the four prefixes.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="characters">The characters.</param>
    /// <param name="own">Those drawn from their own CLUMP.</param>
    /// <param name="parts">Those drawn from a body part.</param>
    /// <param name="none">Those with no body.</param>
    /// <param name="heads">Those whose head part is found.</param>
    [Theory]
    [InlineData("2006-6-9", 3, 3, 0, 0, 0)]
    [InlineData("2006-11-21", 39, 36, 3, 0, 19)]
    [InlineData("2007-1-11", 33, 29, 4, 0, 12)]
    [InlineData("2007-1-31", 33, 29, 4, 0, 12)]
    [InlineData("2007-2-1", 33, 29, 4, 0, 12)]
    [InlineData("2007-4-27", 23, 20, 0, 3, 0)]
    public void Characters_HaveTheMeasuredBodies(string build, int characters, int own, int parts, int none, int heads)
    {
        var bodies = Bodies(build);

        Assert.Equal((characters, own, parts, none, heads), (bodies.Count,
            bodies.Values.Count(static body => body is { BodyAddress: not null, BodySet: null }),
            bodies.Values.Count(static body => body is { BodyAddress: not null, BodySet: not null }),
            bodies.Values.Count(static body => body is { BodyAddress: null, UnavailableReason: not null }),
            bodies.Values.Count(static body => body.HeadAddress is not null)));
    }

    /// <summary>
    ///     The characters drawn from a part, one of a build with an own CLUMP, and their heads: the January 2007 Zurul and
    ///     paper doll are in Body2 only; November stores the names one index higher.
    /// </summary>
    [Fact]
    public void NamedParts_AreTheMeasuredModels()
    {
        var january = Bodies("2007-1-31");
        Check(january, "PaperDoll", "Body2/0043.clump", "Body2", "Heads/0005.clump");
        Check(january, "Zurul", "Body2/0043.clump", "Body2", null);
        Check(january, "PrisonGuard", "Body/0032.clump", "Body", "Heads/0001.clump");
        Check(january, "RhaltaMage", "Body/0001.clump", "Body", "Heads/0003.clump");
        Check(january, "GiantRat", "CEnemyBehaviourLoot.GiantRat/0009.clump", null, null);

        var november = Bodies("2006-11-21");
        Check(november, "PrisonGuard", "Body/0034.clump", "Body", "Heads/0001.clump");
        Check(november, "Zurul", "CEnemyBehaviourLoot.Zurul/0057.clump", null, null);
    }

    private static void Check(Dictionary<string, OblivionPspActorBody> bodies, string name, string body, string? set,
        string? head)
    {
        var actual = bodies["CEnemyBehaviourLoot." + name];
        Assert.Equal((body, set, head), (actual.BodyAddress, actual.BodySet, actual.HeadAddress));
    }

    /// <summary>The build's characters by template member, or a skip naming the build that is not staged.</summary>
    private static Dictionary<string, OblivionPspActorBody> Bodies(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
        Assert.NotNull(pack);
        var set = OblivionPspActorSet.Load(pack, TestContext.Current.CancellationToken);
        var bodies = new Dictionary<string, OblivionPspActorBody>(StringComparer.Ordinal);
        foreach (var template in set.Templates)
        {
            if (OblivionPspActorBody.Resolve(template, set.SpareParts, build) is { } body)
            {
                bodies.Add(template.MemberName, body);
            }
        }

        return bodies;
    }
}
