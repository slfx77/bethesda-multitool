using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     What the actor view's one playback bar (App's <c>ActorPlaybackBar</c>) shows and drives, for every game: the
///     animation picker, play and pause, loop, frame step and the timeline, and for a sprite actor the direction it
///     faces (a 3D actor turns with the camera instead and lists no directions). Every member is used on the UI thread;
///     <see cref="Changed" /> follows every change the model makes, so the bar re-reads it.
/// </summary>
internal interface IActorPlaybackModel
{
    /// <summary>Raised after any state the bar shows has changed.</summary>
    event EventHandler? Changed;

    /// <summary>The animation picker's entries (the clips of the current variant).</summary>
    IReadOnlyList<string> ClipLabels { get; }

    /// <summary>The selected entry of <see cref="ClipLabels" />, or -1.</summary>
    int SelectedClip { get; }

    /// <summary>Selects an animation; an index outside the list is ignored.</summary>
    /// <param name="index">The entry's index in <see cref="ClipLabels" />.</param>
    void SelectClip(int index);

    /// <summary>The directions the actor can face, or empty when the view turns a camera instead.</summary>
    IReadOnlyList<string> DirectionLabels { get; }

    /// <summary>The direction shown.</summary>
    int SelectedDirection { get; }

    /// <summary>Faces a direction; an index outside the list is ignored.</summary>
    /// <param name="index">The direction's index in <see cref="DirectionLabels" />.</param>
    void SelectDirection(int index);

    /// <summary>
    ///     Turns by whole directions, skipping those the clip has no art for: positive steps turn clockwise as seen from
    ///     above (the actor turns to its right), negative counterclockwise.
    /// </summary>
    /// <param name="steps">The number of directions to turn.</param>
    void Turn(int steps);

    /// <summary>Whether the shown direction has two or more frames to play.</summary>
    bool CanPlay { get; }

    /// <summary>Whether the animation is playing.</summary>
    bool IsPlaying { get; }

    /// <summary>Plays or pauses; playing a finished, non-looping animation starts it again.</summary>
    /// <param name="playing">True to play.</param>
    void SetPlaying(bool playing);

    /// <summary>Whether playback loops; it starts true, as the 3D viewer's Loop button does.</summary>
    bool IsLooping { get; }

    /// <summary>Loops or plays once.</summary>
    /// <param name="looping">True to loop.</param>
    void SetLooping(bool looping);

    /// <summary>The frames of the shown direction, or 0 while nothing is loaded.</summary>
    int FrameCount { get; }

    /// <summary>The zero-based frame shown.</summary>
    int Frame { get; }

    /// <summary>Pauses and moves by whole frames, wrapping at either end.</summary>
    /// <param name="frames">The number of frames to move.</param>
    void Step(int frames);

    /// <summary>Shows a frame; playing continues from it. A frame outside the run is clamped.</summary>
    /// <param name="frame">The zero-based frame.</param>
    void Seek(int frame);

    /// <summary>The shown direction's rate and its source, or null while nothing is loaded.</summary>
    SpriteFrameRate? Rate { get; }

    /// <summary>The frame the file stores as the action's, or null.</summary>
    int? ActionFrame { get; }

    /// <summary>The file or record the shown frames come from, or null.</summary>
    string? Source { get; }

    /// <summary>A stated reason that replaces the status line (loading, a refusal, a read failure), or null.</summary>
    string? Status { get; }
}
