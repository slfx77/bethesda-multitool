using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A PSP record's links are kept beside the record instance, not in a type derived from
///     <see cref="GenericEsmRecord" /> (the record union refuses derived instances and only model types carry the
///     trimming marker: RecordModelUnionTypeTests and EsmModelTrimmingMarkerTests hold both).
/// </summary>
public sealed class OblivionPspRecordLinksTests
{
    /// <summary>
    ///     Attach returns the record itself, still a plain <see cref="GenericEsmRecord" />, and Of finds its links; an
    ///     equal copy, another object and null have none. Catches links keyed by the record's value (the copy equals it)
    ///     and a record type changed to carry them.
    /// </summary>
    [Fact]
    public void Links_FollowTheRecordInstance()
    {
        var record = new GenericEsmRecord { FormId = 0x6E563F4C, RecordType = "OPAC", EditorId = "Hub_1_c1f4db5b" };
        var links = new OblivionPspRecordLinks
        {
            ZoneRecordId = 0x4F000001,
            MapPlacement = new OblivionPspMapPlacement("oblivion-psp/zone/hub_1", 31)
        };

        Assert.Same(record, OblivionPspRecordLinks.Attach(record, links));
        Assert.Same(links, OblivionPspRecordLinks.Of(record));
        Assert.Equal(typeof(GenericEsmRecord), record.GetType());

        var copy = record with { };
        Assert.Equal(record, copy);
        Assert.Null(OblivionPspRecordLinks.Of(copy));
        Assert.Null(OblivionPspRecordLinks.Of(new object()));
        Assert.Null(OblivionPspRecordLinks.Of(null));
    }
}
