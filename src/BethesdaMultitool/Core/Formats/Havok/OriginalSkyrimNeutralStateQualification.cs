// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Exact source identities and selected states covered by the original Skyrim and SSE selected-neutral transition traces.</summary>
/// <remarks>
/// This is deliberately not a version-independent state-machine interpreter. Edited files, different selected
/// states and new machines retain static-pose support but require their own continuation qualification.
/// The caller hashes the actual owned graph bytes; filenames never establish qualification.
/// </remarks>
internal static class OriginalSkyrimNeutralStateQualification
{
    // Read-only TESV D90AC0/D95660 trace and the exact selected retail source rows:
    // all 303 unique own/wildcard transitions require nonnegative events; none has interval/end-abutment flags.
    // Empty-hand state0 shares the shield state10 machine/wildcards and identical enter event656; it has no own transitions.
    // This first timed slice does not generalize that proof to edited graphs or different selected states.
    private static readonly Dictionary<string, HashSet<(int Machine, int State)>> QualifiedTransitionStates = new(StringComparer.Ordinal)
    {
        ["e8fc804e5ab87ba83b3aafbeaca3b7b71b14be2718145333f177448839b2a269"] = [(272, 0), (5104, 14), (20528, 0), (21376, 0), (21376, 10)],
        ["f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449"] =
            [(272, 0), (3712, 0), (5104, 0), (7216, 0), (8624, 0), (9296, 1), (159920, 19), (168640, 19)],
        ["8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d"] = [(288, 1), (608, 13), (2544, 0)],
        // SSE original executable 846efccf: AF2690/AF56F0, exact selected records and fresh frozen inputs.
        // All 365 own/wildcard records require nonnegative events, without interval/end-abut flags;
        // special slots are disabled and listeners empty. The startup IdleStop same-state wildcard
        // is rejected by AF5824 (flags 0x0900 lack ALLOW_SELF_TRANSITION 0x0200).
        // The exact SSE PickNewIdle request is qualified separately below; other events remain bounded.
        ["26f797b40b2f40242191876458e6c62dd76534ca827e85cc2bea35d3b47208d5"] =
            [(416, 0), (6896, 14), (27808, 0), (28640, 0), (28640, 10)],
        ["80537910f737cfee24e162765f4b279ea72b12dcbcf9eca10b8ca5dc63832472"] =
            [(416, 0), (6192, 0), (8064, 0), (10640, 0), (12496, 0), (13360, 1), (208032, 19), (219200, 19)],
        ["e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9"] = [(432, 1), (880, 13), (3552, 0)]
    };

    /// <summary>Recognizes the one source-proven external idle request while actor inputs and AI response stay frozen.</summary>
    /// <remarks>
    /// Original TESV D95A50/D90AC0: none of the 303 selected transitions matches PickNewIdle; all selected
    /// special-event slots are disabled and state listeners are empty. Clip handleEvent C52180 is a no-op.
    /// PickNewIdleHandler 8B5970 only requests later AI work through 80D5A0; it does not reset leaf clocks.
    /// SSE 1407CE130 calls only 1406F1280, which updates AI-process flags without touching clip controls.
    /// Its 365 selected transitions do not match PickNewIdle; clip event slot 140AD2150 is a no-op.
    /// The existing selected-state gate must also pass. This does not simulate an eventual AI response.
    /// </remarks>
    /// <param name="graphSha256">Digest of the owned decoded graph bytes.</param>
    /// <param name="animationSha256">Digest of the owned selected idle animation bytes.</param>
    /// <param name="clip">The already admitted unit-speed looping clip.</param>
    /// <param name="triggers">Its complete decoded trigger array.</param>
    /// <param name="duration">The selected source animation duration.</param>
    /// <param name="eventName">Graph-local event name at index two.</param>
    /// <returns>Whether the exact original request is inert for this frozen selected composition.</returns>
    internal static bool MatchesFrozenIdleRequest(string graphSha256, string animationSha256,
        Havok2010ClipGenerator clip, Havok2010ClipTriggerArray triggers, float duration, string? eventName)
    {
        var originalSource = graphSha256 == "8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d" &&
            animationSha256 is "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89" or
                "348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835" &&
            clip.Address == new Havok2010Address(2, 2864) && clip.Triggers == new Havok2010Address(2, 3120);
        var sseSource = graphSha256 == "e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9" &&
            animationSha256 is "18acc5a60644a5a9d3b10c6bfa1d35ce891c7687869084893ab1cc602433c18c" or
                "2a6884e58c6db44c42c710c88476abd88b0fb5847fc2e8e20ac6f0457432e935" &&
            clip.Address == new Havok2010Address(2, 4000) && clip.Triggers == new Havok2010Address(2, 4320);
        if (!(originalSource || sseSource) ||
            triggers.Address != clip.Triggers || triggers.Triggers.Length != 1 || eventName != "PickNewIdle" ||
            clip.CropStartAmountLocalTime != 0 || clip.CropEndAmountLocalTime != 0 || duration != 9.133333206176758f)
            return false;
        var trigger = triggers.Triggers[0];
        return trigger.LocalTime == -2f && trigger.EventId == 2 && trigger.Payload is null &&
            trigger.RelativeToEndOfClip && !trigger.Acyclic && !trigger.IsAnnotation;
    }

    /// <summary>Matches the actual graph digest, section, machine address and selected state against the bounded proof.</summary>
    internal static bool MatchesSourceProof(string sourceSha256, Havok2010Address machine, int selectedStateId) =>
        machine.SectionIndex == 2 && QualifiedTransitionStates.TryGetValue(sourceSha256, out var states) &&
        states.Contains((machine.Offset, selectedStateId));
}
