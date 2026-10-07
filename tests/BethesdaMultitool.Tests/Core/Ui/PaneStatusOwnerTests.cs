using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Workflows;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>Exercises BMT source authority with the actual Shared status projection and queued dispatcher boundary.</summary>
public sealed class PaneStatusOwnerTests
{
    /// <summary>Independent Recovery work cannot replace visible Explore status; Settings retains both pane slots.</summary>
    [Fact]
    public void InactiveRecoveryAndSettings_PreserveIndependentPaneMessages()
    {
        WorkflowStatusMessage? displayed = null;
        var controller = Controller(action => action(), message => displayed = message);
        var explore = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        var recovery = new PaneStatusOwner(controller, "RecoveryFile");
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        explore.Capture().SetStatus("plugin ready");
        recovery.Capture().SetStatus("recovering dump");
        Assert.Equal("plugin ready", displayed?.Text);
        controller.SetActivePane(null);
        Assert.Null(displayed);
        recovery.Capture().SetStatus("dump finished");
        Assert.Null(displayed);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        Assert.Equal("plugin ready", displayed?.Text);
        controller.SetActivePane("RecoveryFile");
        Assert.Equal("dump finished", displayed?.Text);
    }

    /// <summary>A progress callback queued before source replacement cannot publish after the replacement.</summary>
    [Fact]
    public void QueuedPriorSourceReport_IsRejectedWhenDispatcherFinallyRuns()
    {
        var queue = new Queue<Action>();
        WorkflowStatusMessage? displayed = null;
        var published = new List<string?>();
        var controller = Controller(queue.Enqueue, message =>
        {
            displayed = message;
            published.Add(message?.Text);
        });
        var owner = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        var stale = owner.Capture();
        stale.SetStatus("old queued progress");
        owner.RenewSource();
        owner.Capture().SetStatus("replacement ready");
        while (queue.TryDequeue(out var work))
        {
            work();
        }
        Assert.Equal("replacement ready", displayed?.Text);
        Assert.DoesNotContain("old queued progress", published);
        stale.SetStatus("old delayed completion");
        while (queue.TryDequeue(out var work))
        {
            work();
        }
        Assert.Equal("replacement ready", displayed?.Text);
        Assert.DoesNotContain("old delayed completion", published);
    }

    /// <summary>Clearing one source invalidates its hidden slot while retaining independent Recovery output.</summary>
    [Fact]
    public void SourceClear_ExpiresOnlyItsOwnRetainedSlot()
    {
        WorkflowStatusMessage? displayed = null;
        var controller = Controller(action => action(), message => displayed = message);
        var explore = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        var recovery = new PaneStatusOwner(controller, "RecoveryFile");
        explore.Capture().SetStatus("old plugin");
        recovery.Capture().SetStatus("dump ready");
        controller.SetActivePane("RecoveryFile");
        explore.RenewSource();
        Assert.Equal("dump ready", displayed?.Text);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        Assert.Null(displayed);
        explore.Capture().SetStatus("new plugin");
        Assert.Equal("new plugin", displayed?.Text);
    }

    /// <summary>Retirement suppresses both previously captured callbacks and accidental later captures.</summary>
    [Fact]
    public void RetiredOwner_CannotResurrectStatus()
    {
        WorkflowStatusMessage? displayed = null;
        var controller = Controller(action => action(), message => displayed = message);
        var owner = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        var reporter = owner.Capture();
        reporter.SetStatus("before retirement");
        owner.Retire();
        Assert.Null(displayed);
        reporter.SetStatus("late old callback");
        owner.RenewSource();
        owner.Capture().SetStatus("late new callback");
        Assert.Null(displayed);
    }

    /// <summary>Window closure prevents queued publication from touching a retired status control.</summary>
    [Fact]
    public void WindowClosing_SuppressesQueuedNativePublication()
    {
        var queue = new Queue<Action>();
        var closing = false;
        var publications = 0;
        var controller = new WorkflowStatusController([ExploreViewPolicy.DataPane], queue.Enqueue,
            _ => publications++, () => closing);
        var owner = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        owner.Capture().SetStatus("queued completion");
        closing = true;
        while (queue.TryDequeue(out var work))
        {
            work();
        }
        Assert.Equal(0, publications);
    }

    /// <summary>Keyed status keeps immutable arguments while hidden so live localization can format it on return.</summary>
    [Fact]
    public void KeyedStatus_RetainsResourceAndCapturedArgumentsAcrossSettings()
    {
        WorkflowStatusMessage? displayed = null;
        var controller = Controller(action => action(), message => displayed = message);
        var owner = new PaneStatusOwner(controller, ExploreViewPolicy.DataPane);
        object?[] arguments = [17];
        owner.Capture().SetStatusResource("Status_ParsedRecords", arguments);
        arguments[0] = 999;
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        Assert.Equal("Status_ParsedRecords", displayed?.ResourceKey);
        Assert.Equal(17, Assert.Single(displayed!.Arguments));
        controller.SetActivePane(null);
        Assert.Null(displayed);
        controller.SetActivePane(ExploreViewPolicy.DataPane);
        Assert.Equal("Status_ParsedRecords", displayed?.ResourceKey);
        Assert.Equal(17, Assert.Single(displayed!.Arguments));
    }

    /// <summary>Creates the same finite pane registry used by BMT's two independent document owners.</summary>
    private static WorkflowStatusController Controller(Action<Action> dispatch, Action<WorkflowStatusMessage?> publish) =>
        new([ExploreViewPolicy.DataPane, "RecoveryFile"], dispatch, publish, () => false);
}
