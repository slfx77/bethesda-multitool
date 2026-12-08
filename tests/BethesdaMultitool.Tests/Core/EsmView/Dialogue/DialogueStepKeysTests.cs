using System.Xml.Linq;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     CHOICES-STEPPER M4: one meaning per key. Backspace steps the conversation path back and Shift+Backspace
///     forward; the window's Back and Forward move the path first only while the Dialogue tab is in front and the path
///     can move; the F1 reference's "Dialogue choices" rows are the keys the stepper and the Choices list handle.
/// </summary>
public sealed class DialogueStepKeysTests
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     Backspace (VirtualKey "Back") steps back, with Shift forward; no other key moves the path, Shift or not.
    ///     Near misses: Shift alone deciding Forward (Shift+Left), Delete taken for Backspace, or Shift ignored.
    /// </summary>
    [Theory]
    [InlineData("Back", false, DialogueStepMove.Back)]
    [InlineData("Back", true, DialogueStepMove.Forward)]
    [InlineData("Left", false, DialogueStepMove.None)]
    [InlineData("Left", true, DialogueStepMove.None)]
    [InlineData("Delete", false, DialogueStepMove.None)]
    [InlineData("Delete", true, DialogueStepMove.None)]
    [InlineData("Enter", false, DialogueStepMove.None)]
    internal void MoveFor_maps_the_path_keys(string keyName, bool shift, DialogueStepMove move)
    {
        Assert.Equal(move, DialogueStepKeys.MoveFor(keyName, shift));
    }

    /// <summary>
    ///     The window's Back or Forward moves the path only when the Dialogue tab is in front AND the path can move
    ///     that way; otherwise it moves the window history. Near misses: the path first whenever it can move (another
    ///     tab in front), or whenever the Dialogue tab is in front (a path at its end).
    /// </summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void PathFirst_only_with_dialogue_in_front(bool dialogueInFront, bool pathCanMove, bool pathFirst)
    {
        Assert.Equal(pathFirst, DialogueStepKeys.PathFirst(dialogueInFront, pathCanMove));
    }

    /// <summary>
    ///     The F1 reference's "Dialogue choices" group holds three rows: Enter or Space picks (the list's ItemClick,
    ///     platform ListView behavior: the markup's DialogueChoicesList enables ItemClick with no selection, and
    ///     DialogueChoicesView subscribes it; a source check, as App is compiled by no test), and every other row is a
    ///     chord MoveFor handles, its action naming the way it moves: Backspace back, Shift+Backspace forward. Near
    ///     misses: a row MoveFor ignores, the two actions swapped, or a list without ItemClick (a pick row nothing
    ///     handles).
    /// </summary>
    [Fact]
    public void Every_dialogue_choices_row_is_handled()
    {
        var rows = KeyboardShortcutRegistry.ForGroup("Dialogue choices");

        Assert.Equal(3, rows.Count);
        var pick = Assert.Single(rows, row => row.Keys == "Enter or Space");
        var back = Assert.Single(rows, row => row.Keys == "Backspace");
        var forward = Assert.Single(rows, row => row.Keys == "Shift+Backspace");
        Assert.Equal(KeyboardShortcutRegistry.DialogueChoicesGroup, pick.Group);
        Assert.All(rows.Where(row => !ReferenceEquals(row, pick)),
            row => Assert.NotEqual(DialogueStepMove.None, MoveOf(row.Keys)));
        Assert.Equal(DialogueStepMove.Back, MoveOf(back.Keys));
        Assert.Equal(DialogueStepMove.Forward, MoveOf(forward.Keys));
        Assert.Contains("back", back.Action, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("forward", forward.Action, StringComparison.OrdinalIgnoreCase);

        var markup = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var list = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(XamlNs + "Name") == "DialogueChoicesList");
        Assert.Equal("True", (string?)list.Attribute("IsItemClickEnabled"));
        Assert.Equal("None", (string?)list.Attribute("SelectionMode"));
        Assert.Contains("list.ItemClick +=", SourceContract.ReadAppSource("DialogueChoicesView.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The move a registry chord makes: its last part is the key, spelled as the F1 reference spells it
    ///     ("Backspace", which VirtualKey names "Back"), and a "Shift" part before it holds Shift down.
    /// </summary>
    private static DialogueStepMove MoveOf(string chord)
    {
        var parts = chord.Split('+');
        var key = parts[^1];
        var shift = parts[..^1].Contains("Shift", StringComparer.Ordinal);
        var keyName = string.Equals(key, "Backspace", StringComparison.Ordinal) ? "Back" : key;
        return DialogueStepKeys.MoveFor(keyName, shift);
    }
}
