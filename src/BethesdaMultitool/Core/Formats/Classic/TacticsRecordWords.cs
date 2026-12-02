namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The words of the Fallout Tactics record views (<see cref="TacticsRecordViews" />): every constant here is a
///     resource key of Strings/en-US/Resources.resw, all of them named "TacticsRecord_" and the constant's name, read
///     from the English catalog through <see cref="ClassicRecordWords.Get" /> and <see cref="ClassicRecordWords.Format" />
///     as every classic record view's words are (the Records model is English throughout). The views also use the
///     shared words of <see cref="ClassicRecordWords" /> (Identity, Form ID, Fields, Version, Yes, No, a size in bytes,
///     the bounds' "from ... to ...").
///     The words are ours: BOS.exe shows none of these records.
/// </summary>
internal static class TacticsRecordWords
{
    internal const string ActorTemplate = "TacticsRecord_ActorTemplate";
    internal const string Actions = "TacticsRecord_Actions";
    internal const string Byte1 = "TacticsRecord_Byte1";
    internal const string Byte2 = "TacticsRecord_Byte2";
    internal const string CharacterFile = "TacticsRecord_CharacterFile";
    internal const string CharacterFlag = "TacticsRecord_CharacterFlag";
    internal const string CheckInterval = "TacticsRecord_CheckInterval";
    internal const string Class = "TacticsRecord_Class";
    internal const string Conditions = "TacticsRecord_Conditions";
    internal const string EntitiesValue = "TacticsRecord_EntitiesValue";
    internal const string EntityTemplate = "TacticsRecord_EntityTemplate";
    internal const string EntityValue = "TacticsRecord_EntityValue";
    internal const string IdCollidesWith = "TacticsRecord_IdCollidesWith";
    internal const string Layer = "TacticsRecord_Layer";
    internal const string Mission = "TacticsRecord_Mission";
    internal const string Name = "TacticsRecord_Name";
    internal const string NextCheck = "TacticsRecord_NextCheck";
    internal const string NotDecoded = "TacticsRecord_NotDecoded";
    internal const string Nothing = "TacticsRecord_Nothing";
    internal const string Note = "TacticsRecord_Note";
    internal const string Order = "TacticsRecord_Order";
    internal const string OpenTrigger = "TacticsRecord_OpenTrigger";
    internal const string Overrides = "TacticsRecord_Overrides";
    internal const string Path = "TacticsRecord_Path";
    internal const string Properties = "TacticsRecord_Properties";
    internal const string Template = "TacticsRecord_Template";
    internal const string TemplateValue = "TacticsRecord_TemplateValue";
    internal const string Templates = "TacticsRecord_Templates";
    internal const string Trigger = "TacticsRecord_Trigger";
    internal const string TriggerValue = "TacticsRecord_TriggerValue";
    internal const string Triggers = "TacticsRecord_Triggers";
}
