using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The accessible names of generated list and tree rows. On 2026-11-16 every record browser row announced itself to
///     UI Automation as "BethesdaMultitool.EsmBrowserNode": a row whose template root is a panel is named by its data
///     object's ToString. These pin the name a row type now builds from the texts the row shows.
/// </summary>
public sealed class RowAccessibleNameTests
{
    /// <summary>
    ///     The row read through UI Automation on 2026-11-16 (02-quest-stages-proj-t3, steps.jsonl lines 10 and 11): its
    ///     two texts were "Frag Mine" and "(MineFragProjectile) [Use 2]". A join with ", " or without the space fails.
    /// </summary>
    [Fact]
    public void NameAndDetail_JoinsTheDisplayNameAndTheDetailWithOneSpace()
    {
        Assert.Equal("Frag Mine (MineFragProjectile) [Use 2]",
            RowAccessibleName.NameAndDetail("Frag Mine", "(MineFragProjectile) [Use 2]"));
    }

    /// <summary>A category row has no detail: its name is its display text alone, with no trailing space.</summary>
    [Fact]
    public void NameAndDetail_WithoutADetailIsTheDisplayNameAlone()
    {
        Assert.Equal("Other Records (29,188)", RowAccessibleName.NameAndDetail("Other Records (29,188)", null));
        Assert.Equal("Other Records (29,188)", RowAccessibleName.NameAndDetail("Other Records (29,188)", ""));
    }

    /// <summary>
    ///     A column row joins its visible texts with ", " in display order and leaves out a column that shows nothing,
    ///     so a pending status adds no stray separator ("a.esm, , 12.0 MB" is the near miss).
    /// </summary>
    [Fact]
    public void Columns_SkipsEmptyColumnsAndKeepsDisplayOrder()
    {
        Assert.Equal("Fallout3.esm, 12.00 MB, Pending",
            RowAccessibleName.Columns("Fallout3.esm", "", null, "12.00 MB", "  ", "Pending"));
    }

    /// <summary>Surrounding white space is not text a sighted user reads; it is trimmed from each column.</summary>
    [Fact]
    public void Columns_TrimsEachColumn()
    {
        Assert.Equal("meshes\\armor, 1,024 bytes", RowAccessibleName.Columns(" meshes\\armor ", "1,024 bytes\t"));
    }

    /// <summary>A row that shows no text at all has an empty name rather than a separator.</summary>
    [Fact]
    public void Columns_WithNoTextIsEmpty()
    {
        Assert.Equal(string.Empty, RowAccessibleName.Columns(null, "", " "));
    }

    /// <summary>
    ///     The F1 dialog's row for F1 itself, from the registry: the chord, then the action. The generated record text
    ///     "KeyboardShortcut { Group = Help, ... }" and a name that carries the group heading both fail.
    /// </summary>
    [Fact]
    public void KeyboardShortcut_IsNamedByItsChordAndAction()
    {
        var help = Assert.Single(KeyboardShortcutRegistry.ForGroup("Help"));

        Assert.Equal("F1, Show this keyboard shortcuts dialog", help.ToString());
    }

    /// <summary>
    ///     A Shadowkey slot row shows its index and its models.txt name; a slot without a name shows the index alone.
    ///     The generated record text "ShadowkeyModelPackEntry { Index = 12, Offset = ... }" fails.
    /// </summary>
    [Fact]
    public void ShadowkeySlot_IsNamedByItsIndexAndFileName()
    {
        var named = new ShadowkeyModelPackEntry(12, 4096, 512, "chest.mdl", 0, 64, 64);
        var unnamed = new ShadowkeyModelPackEntry(1012, 0, 0, null, 0, 0, 0);

        Assert.Equal("12, chest.mdl", named.ToString());
        Assert.Equal("1012", unnamed.ToString());
    }
}
