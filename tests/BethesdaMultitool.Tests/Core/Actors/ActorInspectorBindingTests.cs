using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors;

/// <summary>
///     Pins when the Actors view binds its inspector: the browser of a classified game other than Skyrim (seen on
///     Fallout 3 and New Vegas) is published before the semantic parse, so the inspector must bind when the parsed
///     records appear, once per collection.
/// </summary>
public sealed class ActorInspectorBindingTests
{
    /// <summary>
    ///     The state of the defect: the browser was published with no inspector and the parse has ended. Catches a rule
    ///     that never binds (the tree before the fix).
    /// </summary>
    [Fact]
    public void No_inspector_binds_when_records_exist()
    {
        var records = new RecordCollection();

        Assert.True(ActorInspectorBinding.NeedsBinding(null, records));
    }

    /// <summary>
    ///     While the parse runs there are no effective records. Catches a rule of "inspector is null" alone, which
    ///     would create an inspector over a null collection.
    /// </summary>
    [Fact]
    public void No_records_never_binds()
    {
        var inspector = new ActorInspector(new RecordCollection());

        Assert.False(ActorInspectorBinding.NeedsBinding(null, null));
        Assert.False(ActorInspectorBinding.NeedsBinding(inspector, null));
    }

    /// <summary>
    ///     Every later populate of a published browser asks again. Catches a rule that always rebinds, which would drop
    ///     a generated inventory preview bound to the current inspector.
    /// </summary>
    [Fact]
    public void Same_collection_keeps_its_inspector()
    {
        var records = new RecordCollection();
        var inspector = new ActorInspector(records);

        Assert.False(ActorInspectorBinding.NeedsBinding(inspector, records));
    }

    /// <summary>
    ///     The effective records became another collection. Catches "inspector is null" alone (a stale inspector), and,
    ///     through a value-equal copy, a rule that compares the records with Equals instead of by reference.
    /// </summary>
    [Fact]
    public void Another_collection_rebinds()
    {
        var records = new RecordCollection();
        var inspector = new ActorInspector(records);
        var copy = records with { };

        Assert.True(ActorInspectorBinding.NeedsBinding(inspector, new RecordCollection()));
        Assert.Equal(records, copy);
        Assert.True(ActorInspectorBinding.NeedsBinding(inspector, copy));
    }

    /// <summary>The inspector exposes the very collection it indexed. Catches a copy.</summary>
    [Fact]
    public void Records_returns_the_indexed_collection()
    {
        var records = new RecordCollection();

        Assert.Same(records, new ActorInspector(records).Records);
    }
}
