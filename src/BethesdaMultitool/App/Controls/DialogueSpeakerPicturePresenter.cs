using BethesdaMultitool.Core.Actors.Dialogue;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>Samples a classic dialogue sprite on presentation using the line's native audio clock.</summary>
internal sealed class DialogueSpeakerPicturePresenter
{
    internal Image View { get; } = new() { Height = 320, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
    private IDialogueSpeakerPicture? picture;
    private DialogueSpeakerFrame? visible;
    private Func<TimeSpan?>? readPosition;
    private bool active;
    private bool subscribed;

    internal void Set(IDialogueSpeakerPicture? value, Func<TimeSpan?>? position = null)
    {
        picture = value;
        readPosition = position;
        visible = null;
        View.Source = null;
        View.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        if (value is not null) Display(value.Rest);
        Subscribe();
    }

    internal void SetPresentationActive(bool value)
    {
        active = value;
        Subscribe();
    }

    private void Subscribe()
    {
        var needed = active && picture is not null;
        if (needed == subscribed) return;
        if (needed) CompositionTarget.Rendering += Render;
        else CompositionTarget.Rendering -= Render;
        subscribed = needed;
    }

    private void Render(object? sender, object args)
    {
        if (picture is not { } source) return;
        try
        {
            Display(readPosition?.Invoke() is { } time ? source.At(time) : source.Rest);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException or
            ObjectDisposedException or System.Runtime.InteropServices.COMException)
        {
            Core.Diagnostics.Logger.Instance.Warn("Dialogue picture stopped: {0}", error.Message);
            Set(null);
        }
    }

    private void Display(DialogueSpeakerFrame frame)
    {
        if (ReferenceEquals(visible, frame)) return;
        if (frame.Width <= 0 || frame.Height <= 0 ||
            checked((long)frame.Width * frame.Height * 4) != frame.PremultipliedBgra.LongLength)
            throw new InvalidDataException("Invalid dialogue sprite canvas.");
        View.Source = AssetBitmapFactory.FromPremultipliedBgra(frame.Width, frame.Height, frame.PremultipliedBgra);
        visible = frame;
    }
}
