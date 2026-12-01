using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Records search box's sets made by code (SearchBoxTextSets, look 114 X1): WinUI raises TextChanged after the
///     set returns, so each test makes the set, then hands the handler the box's text as WinUI would deliver it, later.
///     The texts are look 114's: the filter "core\mission01.mis" it typed, the empty box a link's reveal leaves, and
///     the trigger's form ID 5A151D3A as the filter jump writes it.
/// </summary>
public sealed class SearchBoxTextSetsTests
{
    private const string MissionFilter = @"core\mission01.mis";
    private const string TriggerFormId = "5A151D3A";

    /// <summary>
    ///     A reveal clears the filter: the change WinUI raises after the set returned is the set's own, so the tree the
    ///     reveal is expanding stands; the next change is the user's again. Near miss: the flag raised and lowered
    ///     around the set (the code before), already down when the change arrives, which rebuilt the tree.
    /// </summary>
    [Fact]
    public void AClearedFilter_ItsLateChangeIsItsOwn()
    {
        var sets = new SearchBoxTextSets();

        Assert.True(sets.Begin(MissionFilter, string.Empty));
        Assert.True(sets.IsOwnChange(string.Empty));
        Assert.False(sets.IsOwnChange(string.Empty));
        Assert.False(sets.IsOwnChange("jimGrimm"));
    }

    /// <summary>
    ///     A set that changes nothing records nothing (no change follows it), so the user's next change is searched.
    ///     Near misses: a null box read as anything but empty; the user's change to the same text swallowed.
    /// </summary>
    [Fact]
    public void ASetThatChangesNothing_RecordsNothing()
    {
        var sets = new SearchBoxTextSets();

        Assert.False(sets.Begin(string.Empty, string.Empty));
        Assert.False(sets.Begin(null, string.Empty));
        Assert.False(sets.Begin(TriggerFormId, TriggerFormId));
        Assert.False(sets.IsOwnChange(string.Empty));
        Assert.False(sets.IsOwnChange(TriggerFormId));
    }

    /// <summary>
    ///     The user types before the set's change arrives: the box holds the user's text, so the change is the user's,
    ///     and the user's own change after it too. Near miss: the set's record kept and spent on a later change.
    /// </summary>
    [Fact]
    public void ATypedTextBeforeTheChange_IsTheUsers()
    {
        var sets = new SearchBoxTextSets();

        Assert.True(sets.Begin(MissionFilter, string.Empty));
        Assert.False(sets.IsOwnChange("j"));
        Assert.False(sets.IsOwnChange("j"));
        Assert.False(sets.IsOwnChange(string.Empty));
    }

    /// <summary>
    ///     Two sets made before either change is handled. A reveal normally lets the clear's change in during its 50 ms
    ///     waits, before the jump's set; the count is a safeguard that keeps both changes the sets' own should one come
    ///     late (or the reveal's waits shrink): both find the jump's text in the box, and a third change is not own.
    ///     Near misses: only the newest set remembered (the clear's late change would then rebuild the jump's filtered
    ///     tree and lose the selection); the clear's own text compared (the box no longer holds it).
    /// </summary>
    [Fact]
    public void TwoSetsBeforeTheirChanges_AreBothOwn()
    {
        var sets = new SearchBoxTextSets();

        Assert.True(sets.Begin(MissionFilter, string.Empty));
        Assert.True(sets.Begin(string.Empty, TriggerFormId));
        Assert.True(sets.IsOwnChange(TriggerFormId));
        Assert.True(sets.IsOwnChange(TriggerFormId));
        Assert.False(sets.IsOwnChange(TriggerFormId));
    }

    /// <summary>
    ///     A null box reads as empty, as the handler's own trim does. Near miss: null compared as a text of its own.
    /// </summary>
    [Fact]
    public void ANullBox_ReadsAsEmpty()
    {
        var sets = new SearchBoxTextSets();

        Assert.True(sets.Begin(TriggerFormId, string.Empty));
        Assert.True(sets.IsOwnChange(null));
    }
}
