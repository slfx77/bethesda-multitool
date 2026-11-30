using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.WinUI.Documents;

namespace BethesdaMultitool;

/// <summary>
///     One Daggerfall quest page: a polite status line, a links note and the quest's faces
///     (<see cref="DaggerfallQuestFaceStrip" />) over Shared's <see cref="StructuredDetailsView" />, which shows the
///     quest document and reports a followed link as <see cref="ReferenceInvoked" /> (the view itself rejects a stale
///     or inactive command and clears its rows when the source retires). Code-built like
///     <see cref="DialogueAudioControl" />; it reads no source, starts no work and owns no lease. Use on the UI thread.
/// </summary>
/// <remarks>
///     The scroll anchor is an interim lookup of the details view's list scroller in its template (the
///     <c>AssetBrowserTab.ImageSheetViewport</c> precedent) until Shared offers row anchors (the quest view design's
///     Q5): exact when the page was only hidden, a best-effort offset after a rebuild.
/// </remarks>
internal sealed class DaggerfallQuestPage : UserControl, IDisposable
{
    /// <summary>How many layout passes a restored offset waits for the list to grow tall enough.</summary>
    private const int AnchorAttempts = 3;

    private readonly TextBlock _status = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(12, 8, 12, 0),
        Visibility = Visibility.Collapsed
    };

    private readonly TextBlock _note = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(12, 4, 12, 0),
        Visibility = Visibility.Collapsed
    };

    private readonly StructuredDetailsView _details = new();
    private readonly DaggerfallQuestFaceStrip _faces;
    private long _binding;
    private bool _disposed;

    /// <summary>Creates the status line, the links note, the faces and the details view; shows nothing yet.</summary>
    /// <param name="automationPrefix">
    ///     The host's stable automation prefix (<c>Records.Quest</c>, <c>Assets.Quest</c>).
    /// </param>
    /// <exception cref="ArgumentException">The prefix is blank.</exception>
    internal DaggerfallQuestPage(string automationPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(automationPrefix);
        AutomationProperties.SetAutomationId(this, automationPrefix + ".Page");
        AutomationProperties.SetAutomationId(_status, automationPrefix + ".Status");
        AutomationProperties.SetAutomationId(_note, automationPrefix + ".LinksNote");
        AutomationProperties.SetAutomationId(_details, automationPrefix + ".Details");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        RuntimeLocalization.Set(_status, AutomationProperties.NameProperty, DaggerfallQuestPageStatus.StatusNameKey);
        RuntimeLocalization.Set(_details, AutomationProperties.NameProperty, DaggerfallQuestPageStatus.DetailsNameKey);
        _faces = new DaggerfallQuestFaceStrip(automationPrefix);
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // The details view virtualizes its rows, so it needs the bounded remaining height.
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(_note, 1);
        Grid.SetRow(_faces, 2);
        Grid.SetRow(_details, 3);
        layout.Children.Add(_status);
        layout.Children.Add(_note);
        layout.Children.Add(_faces);
        layout.Children.Add(_details);
        Content = layout;
    }

    /// <summary>Raised on the UI thread for a link the user followed on the shown document.</summary>
    internal event Action<InspectionTarget>? ReferenceInvoked;

    /// <summary>The document shown, or null.</summary>
    internal StructuredDocument? Document { get; private set; }

    /// <summary>
    ///     Shows a document whose links stay valid while <paramref name="sourceCancellation" /> (the source opening's
    ///     lifetime, not a new owner) is not canceled; a retired source shows nothing.
    /// </summary>
    /// <param name="document">The quest or status document.</param>
    /// <param name="sourceCancellation">The opening's cancellation token, or none for a document without links.</param>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ObjectDisposedException">The page was disposed.</exception>
    internal void Present(StructuredDocument document, CancellationToken sourceCancellation)
    {
        ArgumentNullException.ThrowIfNull(document);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (sourceCancellation.IsCancellationRequested)
        {
            Clear();
            return;
        }

        _binding++;
        Document = document;
        _details.SetDocument(document, OnNavigate, sourceCancellation);
    }

    /// <summary>Shows a status line above the document, re-rendered on a language change; null hides it.</summary>
    /// <param name="text">The text, or null.</param>
    internal void SetStatus(DocumentText? text)
    {
        if (!_disposed)
        {
            ShowLine(_status, text);
        }
    }

    /// <summary>
    ///     Shows why the document's display-only links of each kind the host refused do not open, under the status line
    ///     and re-rendered on a language change; null hides it. A link's message replaces the status line, never this.
    /// </summary>
    /// <param name="text">The text, or null.</param>
    internal void SetNote(DocumentText? text)
    {
        if (!_disposed)
        {
            ShowLine(_note, text);
        }
    }

    /// <summary>
    ///     Shows the quest's candidate faces between the notes and the document, stepped by their own buttons; null, or
    ///     a quest without a face action, hides them.
    /// </summary>
    /// <param name="gallery">The prepared faces (<c>DaggerfallQuestPreview.Faces</c>), or null.</param>
    internal void SetFaces(DaggerfallQuestFaceGallery? gallery)
    {
        if (!_disposed)
        {
            _faces.Show(gallery);
        }
    }

    /// <summary>Suspends or resumes link commands while keeping the document and scroll position.</summary>
    /// <param name="active">Whether the page is presented.</param>
    internal void SetActive(bool active)
    {
        if (!_disposed)
        {
            _details.SetPresentationActive(active);
        }
    }

    /// <summary>Drops the document (revoking its links), the status line, the links note and the faces.</summary>
    internal void Clear()
    {
        if (_disposed)
        {
            return;
        }

        _binding++;
        Document = null;
        _details.Clear();
        SetStatus(null);
        SetNote(null);
        SetFaces(null);
    }

    /// <summary>Where the page is scrolled now, and the link occurrence followed.</summary>
    /// <param name="occurrence">The followed link's occurrence index, or null.</param>
    /// <returns>The anchor.</returns>
    internal DaggerfallQuestPageAnchor CaptureAnchor(int? occurrence)
    {
        return new DaggerfallQuestPageAnchor(FindScroller()?.VerticalOffset ?? 0, occurrence);
    }

    /// <summary>
    ///     Scrolls back to an anchor's offset after layout, retrying while the list is still shorter than the offset; a
    ///     later document drops the restore.
    /// </summary>
    /// <param name="anchor">The anchor.</param>
    internal void RestoreAnchor(DaggerfallQuestPageAnchor anchor)
    {
        if (_disposed || Document is null || anchor.VerticalOffset <= 0)
        {
            return;
        }

        ScheduleRestore(anchor.VerticalOffset, _binding, AnchorAttempts);
    }

    /// <summary>Retires the details view; the host owns nothing else of the page.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _binding++;
        Document = null;
        _details.Dispose();
    }

    /// <summary>Shows a line of text, re-rendered on a language change, or hides it for null.</summary>
    private static void ShowLine(TextBlock line, DocumentText? text)
    {
        if (text is null)
        {
            RuntimeLocalization.SetRaw(line, TextBlock.TextProperty, string.Empty);
            line.Visibility = Visibility.Collapsed;
            return;
        }

        RuntimeLocalization.Bind(line, TextBlock.TextProperty, catalog => text.Resolve(catalog));
        line.Visibility = Visibility.Visible;
    }

    private void OnNavigate(InspectionTarget target)
    {
        if (!_disposed)
        {
            ReferenceInvoked?.Invoke(target);
        }
    }

    private void ScheduleRestore(double offset, long binding, int attempts)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_disposed || binding != _binding || FindScroller() is not { } scroller)
            {
                return;
            }

            scroller.ChangeView(null, Math.Min(offset, scroller.ScrollableHeight), null, disableAnimation: true);
            if (scroller.ScrollableHeight < offset && attempts > 1)
            {
                ScheduleRestore(offset, binding, attempts - 1);
            }
        });
    }

    /// <summary>
    ///     The first visible scroller under the details view: its flat list's (a quest document has no property
    ///     children, so the view's tree stays collapsed).
    /// </summary>
    /// <returns>The scroller, or null before the template is applied.</returns>
    private ScrollViewer? FindScroller()
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(_details);
        while (pending.TryPop(out var current))
        {
            if (current is UIElement { Visibility: Visibility.Collapsed })
            {
                continue;
            }

            if (current is ScrollViewer scroller)
            {
                return scroller;
            }

            for (var child = VisualTreeHelper.GetChildrenCount(current) - 1; child >= 0; child--)
            {
                pending.Push(VisualTreeHelper.GetChild(current, child));
            }
        }

        return null;
    }
}
