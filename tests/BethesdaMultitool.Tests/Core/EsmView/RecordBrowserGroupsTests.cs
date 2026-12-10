using System.Collections;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class RecordBrowserGroupsTests
{
    [Theory]
    [InlineData("QUST")]
    [InlineData("DIAL")]
    public void TakesSchemaDetailAndRetainsTypedOnlyRecords(string signature)
    {
        var matching = new GenericEsmRecord { RecordType = signature, FormId = 10 };
        var schemaOnly = new GenericEsmRecord { RecordType = signature, FormId = 11 };
        var other = new GenericEsmRecord { RecordType = "INFO", FormId = 12 };
        var byType = new Dictionary<string, IList>
        {
            [signature] = new[] { matching, schemaOnly },
            ["INFO"] = new[] { other }
        };
        var duplicate = new TypedRecord(10);
        var typedOnly = new TypedRecord(13);
        var typed = new List<TypedRecord> { duplicate, typedOnly };

        var group = RecordBrowserGroups.TakeSchemaPreferred(byType, signature, typed, record => record.FormId);

        Assert.Collection(group.Cast<object>(),
            item => Assert.Same(matching, item),
            item => Assert.Same(schemaOnly, item),
            item => Assert.Same(typedOnly, item));
        Assert.Equal("INFO", Assert.Single(byType).Key);
        Assert.Same(typed, RecordBrowserGroups.TakeSchemaPreferred(byType, signature, typed, record => record.FormId));
    }

    private sealed record TypedRecord(uint FormId);
}
