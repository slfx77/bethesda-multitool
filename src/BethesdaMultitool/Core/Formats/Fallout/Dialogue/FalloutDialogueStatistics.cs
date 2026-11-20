namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The counts <c>dialogue stats</c> prints for a Fallout or Fallout 2 install (DESIGN-F12 R1 to R5), summed over
///     the conversations of its scripts. Measured with the package's model on the two CDs (November 20, 2026; the
///     design's and its review's numbers, reproduced): R1 283 and 468 scripts with a reached reply or option of 283 and
///     601 with one; R2 637 of 5,811 and 584 of 9,544 procedures with a line not reached; R4 8,617 and 24,271 reached
///     options; R5 1,118 and 3,774 float_msg, 2,774 and 17,015 display_msg.
/// </summary>
internal sealed class FalloutDialogueStatistics
{
    private readonly HashSet<string> _runTimeScripts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Scripts read.</summary>
    public int Scripts { get; private set; }

    /// <summary>Scripts that could not be read.</summary>
    public int Unread { get; private set; }

    /// <summary>R1: scripts with a reply or option call.</summary>
    public int WithReplyOrOption { get; private set; }

    /// <summary>R1: scripts with a reply or option call reached from start or a handler.</summary>
    public int WithConversation { get; private set; }

    /// <summary>R1: of those, listed in SCRIPTS.LST.</summary>
    public int Listed { get; private set; }

    /// <summary>R1: of those, not in SCRIPTS.LST.</summary>
    public int Unlisted { get; private set; }

    /// <summary>R2: procedures with a line, in the scripts with a reply or option call.</summary>
    public int ProceduresWithLine { get; private set; }

    /// <summary>R2: of those, not reached.</summary>
    public int NotReached { get; private set; }

    /// <summary>Steps (Start and nodes) of the conversations.</summary>
    public int Steps { get; private set; }

    /// <summary>Choice steps of the conversations.</summary>
    public int ChoiceSteps { get; private set; }

    /// <summary>R3: steps with a line, over the steps and the option targets.</summary>
    public int StepsWithLine { get; private set; }

    /// <summary>R3: with one line.</summary>
    public int OneLine { get; private set; }

    /// <summary>R3: with alternatives of one moment only.</summary>
    public int Alternatives { get; private set; }

    /// <summary>R3: with two moments or more (a SEQUENCE).</summary>
    public int Sequences { get; private set; }

    /// <summary>R3: sequences with two of the procedure's own lines on one path.</summary>
    public int SequencesOfOwnLines { get; private set; }

    /// <summary>R3: sequences with a line of a called procedure.</summary>
    public int SequencesWithCalledLine { get; private set; }

    /// <summary>Steps whose walk stopped at its bound.</summary>
    public int StepsCut { get; private set; }

    /// <summary>R4: options of reached procedures.</summary>
    public int ReachedOptions { get; private set; }

    /// <summary>R4: leading to a step with a line.</summary>
    public int ToLine { get; private set; }

    /// <summary>R4: leading to no new line but options.</summary>
    public int ToNoNewLine { get; private set; }

    /// <summary>R4: leading to a run-time call.</summary>
    public int ToRunTimeCall { get; private set; }

    /// <summary>R4: the scripts with an option leading to a run-time call.</summary>
    public int RunTimeScripts => _runTimeScripts.Count;

    /// <summary>R4: leading to a float only.</summary>
    public int ToFloatOnly { get; private set; }

    /// <summary>R4: leading to nothing (No reply follows).</summary>
    public int ToNothing { get; private set; }

    /// <summary>R4: whose target is no procedure with a body.</summary>
    public int WithoutTarget { get; private set; }

    /// <summary>R5: every float_msg.</summary>
    public int Floats { get; private set; }

    /// <summary>R5: over the speaker.</summary>
    public int FloatsOverSpeaker { get; private set; }

    /// <summary>R5: over the player.</summary>
    public int FloatsOverPlayer { get; private set; }

    /// <summary>R5: over another object.</summary>
    public int FloatsOverOther { get; private set; }

    /// <summary>R5: every display_msg.</summary>
    public int MessageWindowLines { get; private set; }

    /// <summary>R5: scripts with floats and no reply or option call.</summary>
    public int FloatsWithoutConversation { get; private set; }

    /// <summary>Counts a script that could not be read.</summary>
    public void AddUnread()
    {
        Scripts++;
        Unread++;
    }

    /// <summary>Counts one script's conversation.</summary>
    /// <param name="conversation">The conversation.</param>
    public void Add(FalloutConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        Scripts++;
        Floats += conversation.Floats.Count;
        FloatsOverSpeaker += conversation.Floats.Count(f => f == FalloutFloatSpeaker.Speaker);
        FloatsOverPlayer += conversation.Floats.Count(f => f == FalloutFloatSpeaker.Player);
        FloatsOverOther += conversation.Floats.Count(f => f == FalloutFloatSpeaker.OtherObject);
        MessageWindowLines += conversation.MessageWindowLines;
        if (!conversation.HasReplyOrOption)
        {
            FloatsWithoutConversation += conversation.Floats.Count > 0 ? 1 : 0;
            return;
        }

        WithReplyOrOption++;
        ProceduresWithLine += conversation.ProceduresWithLine.Count;
        NotReached += conversation.NotReached.Count;
        if (!conversation.HasConversation)
        {
            return;
        }

        WithConversation++;
        Listed += conversation.Listed ? 1 : 0;
        Unlisted += conversation.Listed ? 0 : 1;
        Steps += conversation.Steps.Count;
        ChoiceSteps += conversation.ChoiceSteps.Count;
        foreach (var step in conversation.Steps.Concat(conversation.ChoiceSteps))
        {
            StepsCut += step.Cut ? 1 : 0;
            if (step.Kind != FalloutStepKind.Choice || conversation.OptionTargets.Contains(step.Procedure))
            {
                AddStep(step);
            }
        }

        foreach (var outcome in conversation.OptionOutcomes)
        {
            ReachedOptions++;
            switch (outcome)
            {
                case FalloutStepRowKind.Line:
                    ToLine++;
                    break;
                case FalloutStepRowKind.NoNewLine:
                    ToNoNewLine++;
                    break;
                case FalloutStepRowKind.RunTimeCall:
                    ToRunTimeCall++;
                    _runTimeScripts.Add(conversation.Stem);
                    break;
                case FalloutStepRowKind.Float:
                    ToFloatOnly++;
                    break;
                case FalloutStepRowKind.NoReply:
                    ToNothing++;
                    break;
                default:
                    WithoutTarget++;
                    break;
            }
        }
    }

    private void AddStep(FalloutStep step)
    {
        var lines = step.Lines.ToList();
        if (lines.Count == 0)
        {
            return;
        }

        StepsWithLine++;
        var moments = FalloutConversationReader.CountMoments(lines);
        if (lines.Count == 1)
        {
            OneLine++;
        }
        else if (moments == 1)
        {
            Alternatives++;
        }
        else
        {
            Sequences++;
            SequencesWithCalledLine += lines.Exists(line => line.Procedure != step.Procedure) ? 1 : 0;
            var own = lines.Where(line => line.Procedure == step.Procedure).ToList();
            SequencesOfOwnLines += FalloutConversationReader.CountMoments(own) > 1 ? 1 : 0;
        }
    }
}
