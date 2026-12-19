using Slfx77.Multitool.Core.Workflows;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Captures one retained BMT pane's source authority for the Shared status controller.</summary>
/// <remarks>Generation changes invalidate display messages only; source lifetime and cancellation stay with their existing owners.</remarks>
internal sealed class PaneStatusOwner
{
    private readonly WorkflowStatusController _controller;
    private readonly string _paneId;
    private long _generation;
    private bool _retired;

    /// <summary>Associates this existing pane with an already registered Shared status slot.</summary>
    /// <param name="controller">The window's borrowed status controller.</param>
    /// <param name="paneId">The exact registered pane identity.</param>
    internal PaneStatusOwner(WorkflowStatusController controller, string paneId)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentException.ThrowIfNullOrWhiteSpace(paneId);
        _controller = controller;
        _paneId = paneId;
    }

    /// <summary>Captures authority before an operation or its queued callbacks begin.</summary>
    /// <returns>A reporter whose authority cannot migrate to a replacement source.</returns>
    internal WorkflowStatusReporter Capture()
    {
        var generation = _generation;
        return _controller.CreateReporter(_paneId, () => !_retired && generation == _generation);
    }

    /// <summary>Discard expired request messages when the active view changes within this source.</summary>
    internal void RefreshValidity() => _controller.RefreshValidity();

    /// <summary>Expires prior-source messages before source clearing or analysis replacement starts.</summary>
    internal void RenewSource()
    {
        _generation++;
        _controller.RefreshValidity();
    }

    /// <summary>Invalidates every captured reporter when this retained pane retires.</summary>
    internal void Retire()
    {
        _retired = true;
        _controller.RefreshValidity();
    }
}
