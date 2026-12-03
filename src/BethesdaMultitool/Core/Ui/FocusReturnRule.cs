namespace BethesdaMultitool.Core.Ui;

/// <summary>Recognizes focus displaced by the removal of a control's Settings content.</summary>
internal sealed class FocusReturnRule
{
    private readonly object _beforeClose;
    private readonly object _target;
    private object? _afterClear;
    private object? _firstTabStop;
    private bool _captured;

    private FocusReturnRule(object beforeClose, object target)
    {
        _beforeClose = beforeClose;
        _target = target;
    }

    /// <summary>Captures ownership while the controls still have their original parents.</summary>
    internal static FocusReturnRule? TryBegin<T>(T? focused, T target, T? consumerSettings, T? sceneSettings,
        Func<T, T?> parent) where T : class
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(parent);
        if (focused is null)
        {
            return null;
        }

        for (T? element = focused; element is not null; element = parent(element))
        {
            if (ReferenceEquals(element, target) || ReferenceEquals(element, consumerSettings) ||
                ReferenceEquals(element, sceneSettings))
            {
                return new FocusReturnRule(focused, target);
            }
        }

        return null;
    }

    /// <summary>Remembers where focus went when Settings was cleared.</summary>
    internal void CaptureFallback(object? afterClear, Func<object?> firstTabStop)
    {
        ArgumentNullException.ThrowIfNull(firstTabStop);
        _afterClear = afterClear;
        // XAML can keep reporting the removed control or no focus until it moves focus to the first tab stop.
        _firstTabStop = afterClear is null || ReferenceEquals(afterClear, _beforeClose) ? firstTabStop() : null;
        _captured = true;
    }

    /// <summary>Allows the original target, no current owner, or a fallback captured during this clear.</summary>
    internal bool MayRestore(object? current, bool disposed, bool interrupted, bool isCurrent)
    {
        return _captured && !disposed && !interrupted && isCurrent &&
               (current is null || ReferenceEquals(current, _target) || ReferenceEquals(current, _afterClear) ||
                ReferenceEquals(current, _firstTabStop));
    }
}
