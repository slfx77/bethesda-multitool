namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>One frame's sky image: its size, the viewport it is for, the camera terms and its content key.</summary>
internal readonly record struct ArenaSkyImage
{
    /// <summary>The image width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>The image height in pixels.</summary>
    public required int Height { get; init; }

    /// <summary>The viewport width the image is drawn over.</summary>
    public required int ViewportWidth { get; init; }

    /// <summary>The viewport height the image is drawn over.</summary>
    public required int ViewportHeight { get; init; }

    /// <summary>The game's heading word, 0 to 511.</summary>
    public required int Heading { get; init; }

    /// <summary>The band's shift in image rows (<see cref="ArenaSkyCamera.Shift" />).</summary>
    public required int Shift { get; init; }

    /// <summary>A key that changes whenever the pixels do at the same size.</summary>
    public required ulong ContentKey { get; init; }
}
