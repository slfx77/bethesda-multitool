// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Exact source identities and selected states covered by the original Skyrim pre-event transition trace.</summary>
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
        ["8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d"] = [(288, 1), (608, 13), (2544, 0)]
    };

    /// <summary>Matches the actual graph digest, section, machine address and selected state against the bounded proof.</summary>
    internal static bool MatchesSourceProof(string sourceSha256, Havok2010Address machine, int selectedStateId) =>
        machine.SectionIndex == 2 && QualifiedTransitionStates.TryGetValue(sourceSha256, out var states) &&
        states.Contains((machine.Offset, selectedStateId));
}
