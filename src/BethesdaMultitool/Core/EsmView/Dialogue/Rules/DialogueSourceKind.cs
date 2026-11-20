namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     What a load order's dialogue was read from, as the caller knows it: plugins, or a memory dump, which holds only
///     the forms resident in it, so missing earlier responses would turn into false verdicts (DIALOGUE-SYSTEM-RE design
///     A.5, fix list S10). <see cref="DialogueRuleSet.For" /> gives a dump no rule set.
/// </summary>
internal enum DialogueSourceKind
{
    Plugins,
    MemoryDump
}
