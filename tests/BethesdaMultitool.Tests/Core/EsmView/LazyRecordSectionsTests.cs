using BethesdaMultitool.Core.EsmView;
using Slfx77.Multitool.Core.Records;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>A record's sections are built on the first read only, once; a failed build is tried again.</summary>
public sealed class LazyRecordSectionsTests
{
    /// <summary>Listing a record builds nothing; reading it builds once. Fails a list that builds when made.</summary>
    [Fact]
    public void Sections_are_built_once_on_the_first_read()
    {
        var builds = 0;
        var sections = new LazyRecordSections(() =>
        {
            builds++;
            return [new RecordSection("Stats", [new RecordField("Health", "100")])];
        });

        Assert.Equal(0, builds);
        Assert.False(sections.IsBuilt);
        Assert.Equal("Stats", Assert.Single(sections).Title);
        Assert.Equal("Health", sections[0].Fields[0].Name);
        Assert.Equal(1, builds);
        Assert.True(sections.IsBuilt);
    }

    /// <summary>A build that throws is not kept. Fails a list that caches the failure or an empty result.</summary>
    [Fact]
    public void A_failed_build_is_tried_again()
    {
        var builds = 0;
        var sections = new LazyRecordSections(() =>
        {
            if (++builds == 1)
            {
                throw new InvalidOperationException("first");
            }

            return [new RecordSection("", [])];
        });

        Assert.Throws<InvalidOperationException>(() => sections.Count);
        Assert.Single(sections);
        Assert.Equal(2, builds);
    }
}
