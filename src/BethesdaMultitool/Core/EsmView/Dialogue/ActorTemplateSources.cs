namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A speaker's template as the new-game rules read it: its stored ACBS template flags and TPLT (null when the
///     record stores none), and for each group a dialogue condition reads, the record that supplies it
///     (<see cref="ActorGroupSource" />): Traits (flag 0x001: race, class, voice type, the ACBS Female bit), Factions
///     (0x004: the SNAM list) and Inventory (0x100: the CNTO list). New Vegas's program copies a group from the
///     template only when its flag is set (TESNPC::CopyFromTemplateForm, Xbox 360 MemDebug 0x824461A0, tests each
///     bit with TESActorBaseData::GetTemplateUseFlag before its group's copy) and copies nothing when the record
///     names no template. Fallout 3: ours (its program was not read).
/// </summary>
internal sealed record ActorTemplateSources(
    ushort? Flags,
    uint? Template,
    ActorGroupSource Traits,
    ActorGroupSource Factions,
    ActorGroupSource Inventory)
{
    /// <summary>No template: every group is the record's own (Oblivion, and a record without a TPLT).</summary>
    internal static ActorTemplateSources None { get; } =
        new(null, null, ActorGroupSource.Own, ActorGroupSource.Own, ActorGroupSource.Own);
}
