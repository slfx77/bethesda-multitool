using BethesdaMultitool.Core.EsmView.Dialogue;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     "Where this came from in the dump" (DUMP-PROVENANCE-GUI): a platform Expander, collapsed, the last part of a
///     memory dump's opened row's Details (and of the footer's Details for a topic without responses), named by its
///     header (Dialogue.Provenance). Its content is built the first time it opens, as Details' is
///     (DialogueTreeRenderer.BuildDetails): a status line in Caption secondary, a polite live region
///     (Dialogue.Provenance.Status) saying "Reading the dump...", then its opened callback asks for the read.
///     <see cref="Show" /> turns the line into what the record was read from (announced once) and adds each section
///     as Details draws one (DialogueTreeRenderer.BuildDetailSection: a heading at level 4, a banded grid, a recovered
///     script as a code block with Copy, the only link a mismatched header's FormID); <see cref="Fail" /> says why it
///     could not be read; <see cref="Release" /> drops the content, so the next expand reads again. Keyboard: Tab
///     reaches the header, Enter or Space toggles it, the content is reached only once it is open. Styles come from
///     App.xaml and the type ramp only, no brush.
/// </summary>
internal sealed class DialogueProvenanceView
{
    private readonly IStringCatalog _strings;
    private readonly Func<string, uint, int, bool, FrameworkElement> _link;
    private readonly Expander _expander;
    private StackPanel? _content;
    private TextBlock? _status;

    /// <summary>The collapsed expander, its content not built yet.</summary>
    /// <param name="strings">The display strings.</param>
    /// <param name="link">The tab's FormID link (CreateFormIdLink), for a mismatched header's FormID.</param>
    /// <param name="opened">Asks for the read, once the content is built on the first opening.</param>
    internal DialogueProvenanceView(IStringCatalog strings, Func<string, uint, int, bool, FrameworkElement> link,
        Action<DialogueProvenanceView> opened)
    {
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(opened);
        _strings = strings;
        _link = link;
        var header = strings.GetString("Dialogue_Provenance");
        _expander = new Expander
        {
            Header = header,
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            // Stretched, so a recovered script's code block is as wide as Details, as in Details itself (N3).
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(_expander, header);
        AutomationProperties.SetAutomationId(_expander, "Dialogue.Provenance");
        _expander.Expanding += (_, _) =>
        {
            if (_expander.Content is not null)
            {
                return;
            }

            BuildContent();
            opened(this);
        };
    }

    /// <summary>The collapsed Expander to place in Details.</summary>
    internal Expander Element => _expander;

    /// <summary>The read's result: the status line becomes its sentence, then its sections follow.</summary>
    internal void Show(DialogueProvenancePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (_content is not { } content || _status is not { } status)
        {
            return;
        }

        status.Text = plan.ReadFrom;
        Announce(status);
        foreach (var section in plan.Sections)
        {
            var panel = DialogueTreeRenderer.BuildDetailSection(
                new DialogueDetailSection(section.Title, [], section.Rows), _link, _strings);
            if (section.Note is { } note)
            {
                panel.Children.Add(DialogueTreeRenderer.Caption(note));
            }

            content.Children.Add(panel);
        }
    }

    /// <summary>A read that failed: "This could not be read from the dump: ..." on the status line.</summary>
    internal void Fail(string message)
    {
        if (_status is not { } status)
        {
            return;
        }

        status.Text = _strings.Format("Dialogue_Provenance_Failed", message);
        Announce(status);
    }

    /// <summary>
    ///     A read cancelled or superseded: the content goes and the expander closes, so the next expand reads again.
    /// </summary>
    internal void Release()
    {
        _content = null;
        _status = null;
        _expander.Content = null;
        _expander.IsExpanded = false;
    }

    private void BuildContent()
    {
        var status = DialogueTreeRenderer.Caption(_strings.GetString("Dialogue_Provenance_Reading"));
        AutomationProperties.SetAutomationId(status, "Dialogue.Provenance.Status");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(status);
        _status = status;
        _content = content;
        _expander.Content = content;
    }

    /// <summary>
    ///     Raises the status line's live region change once. CreatePeerForElement returns the existing peer, else makes
    ///     one, and is never null (build 29t's CA1508).
    /// </summary>
    private static void Announce(FrameworkElement element)
    {
        FrameworkElementAutomationPeer.CreatePeerForElement(element)
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
