namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The General MIDI renderer the GUI previews with: MeltySynth over the bank shipped beside the executable
///     (<see cref="GeneralMidiBank.LoadShipped()" />), loaded on first use and kept for the process, since parsing the
///     32 MB bank takes a moment and every render shares it. A failure (no bank, a different file) is not kept, so a
///     bank put in place later is found by the next preview.
/// </summary>
internal static class ShippedGmRenderer
{
    private static readonly Lock Gate = new();
    private static MeltySynthGmRenderer? _renderer;

    /// <summary>The renderer, loading the shipped bank on first use.</summary>
    /// <returns>The renderer.</returns>
    /// <exception cref="FileNotFoundException">The bank is not beside the executable.</exception>
    /// <exception cref="InvalidDataException">The file there is not the pinned bank.</exception>
    public static MeltySynthGmRenderer Get()
    {
        lock (Gate)
        {
            return _renderer ??= new MeltySynthGmRenderer(GeneralMidiBank.LoadShipped());
        }
    }
}
