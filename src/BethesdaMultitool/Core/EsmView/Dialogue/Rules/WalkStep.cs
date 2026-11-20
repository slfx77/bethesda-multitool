namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     What one line of a walk states (DIALOGUE-SYSTEM-RE design A.4 and C.3): the line kinds of the walk, each a fact
///     a later package words (no screen string is attached here).
/// </summary>
internal enum WalkStep
{
    /// <summary>The entries are tried in the game's order.</summary>
    InOrder,

    /// <summary>The entry's quest (its group's, New Vegas rule 4) does not run.</summary>
    QuestNotRunning,

    /// <summary>The entry does not pass; the line's text names the first failing test.</summary>
    DoesNotPass,

    /// <summary>Play decides whether the entry passes; the line's text names the first undecided test.</summary>
    DependsOnPlay,

    /// <summary>The entry passes.</summary>
    Passes,

    /// <summary>A Random entry passes and joins the pool.</summary>
    JoinsPool,

    /// <summary>A Random entry joins the pool on some outcomes of play only.</summary>
    MayJoinPool,

    /// <summary>A Random End entry ends the walk.</summary>
    EndsRandomRun,

    /// <summary>
    ///     A non-Random entry passes after the pool began: it ends the walk and is not said (New Vegas rule 8).
    /// </summary>
    PassesButEndsRandomRun,

    /// <summary>A non-Random entry play decides, after the pool began: if it passes it ends the walk, unsaid.</summary>
    MayEndRandomRun,

    /// <summary>Stop: the one entry is said; later entries are not tried.</summary>
    Says,

    /// <summary>Stop: one of the certain pool is said at random.</summary>
    SaysOneAtRandom,

    /// <summary>Stop: the first of the candidates that passes is said (or one of a random run among them).</summary>
    SaysFirstThatPasses,

    /// <summary>Fallback: nothing passes; the entry that failed only on disposition is kept, marked refused.</summary>
    Refused,

    /// <summary>Fallback on some outcomes: if nothing passes, the named entry is kept, marked refused.</summary>
    MayBeRefused,

    /// <summary>Nothing passes and no fallback answers: nothing is said.</summary>
    Nothing
}
