using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>
///     Reads a Fallout 4 SCEN record's raw subrecords into a <see cref="SceneRecord" />, with Fallout 76's repeated
///     choices and Starfield-specific handling for its actor rows, action types and repeated choices. The layout is
///     xEdit's (wbDefinitionsFO4 SCEN), and Fallout 76's is the same but for those choices: the scene FNAM,
///     then the phases, each between an HNAM pair (NAM0, start conditions, NEXT, completion conditions, NEXT, WNAM,
///     FNAM, SCQS), then the actor list, then the actions, each between an ANAM pair (the opening ANAM holds the type,
///     the closing one ends the action), then PNAM (the quest) and the rest.
///     <para>
///         Rules carried: phases in index order (Fallout 4 rule 3); a phase's start conditions are those before its
///         first NEXT and its completion conditions those after (rules 5, 6); the walk-away flag is phase FNAM bit 0
///         (rule 5); an action's phase range is SNAM to ENAM (rule 7); the slot order is the stored 4CCs, PTOP NTOP
///         NETO QTOP and NPOT NNGT NNUT NQUT to slots 0 to 3 (rule 8). Inside an action each field is taken from its
///         first occurrence (a Timer's second SNAM is its seconds, not its phase).
///     </para>
///     <para>
///         Not read: the order inside a phase (no rule fixes it), the actor list, and every action field
///         <see cref="SceneAction" /> does not name.
///     </para>
/// </summary>
internal static class Fallout4SceneReader
{
    private static readonly string[] PlayerSlots = ["PTOP", "NTOP", "NETO", "QTOP"];
    private static readonly string[] NpcSlots = ["NPOT", "NNGT", "NNUT", "NQUT"];

    /// <summary>
    ///     Reads one scene. Bounded by the subrecord list; a missing closing HNAM or ANAM still keeps the item.
    /// </summary>
    internal static SceneRecord Read(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subrecords,
        bool isBigEndian, BethesdaGame game = BethesdaGame.Fallout4)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        var phases = new List<ScenePhase>();
        var actions = new List<SceneAction>();
        uint? flags = null;
        uint? quest = null;
        PhaseBuilder? phase = null;
        ActionBuilder? action = null;
        var seenActions = false;
        var actors = new List<SceneActor>();

        foreach (var sub in subrecords)
        {
            if (action is not null)
            {
                if (sub.Signature == "ANAM")
                {
                    actions.Add(action.Build(actions.Count));
                    action = null;
                }
                else
                {
                    action.Add(sub);
                }

                continue;
            }

            if (phase is not null)
            {
                if (sub.Signature == "HNAM")
                {
                    phases.Add(phase.Build(phases.Count));
                    phase = null;
                }
                else
                {
                    phase.Add(sub, isBigEndian, game);
                }

                continue;
            }

            switch (sub.Signature)
            {
                case "HNAM" when !seenActions:
                    phase = new PhaseBuilder();
                    break;
                case "ANAM":
                    seenActions = true;
                    if (sub.Data.Length >= 2)
                    {
                        action = new ActionBuilder(BinaryUtils.ReadUInt16(sub.Data, 0, isBigEndian), isBigEndian, game);
                    }

                    break;
                case "ALID" when game == BethesdaGame.Starfield && !seenActions && sub.Data.Length == 4:
                    actors.Add(new SceneActor { AliasId = BinaryUtils.ReadInt32(sub.Data, 0, isBigEndian) });
                    break;
                case "LNAM" when game == BethesdaGame.Starfield && !seenActions && actors.Count > 0:
                    actors[^1] = actors[^1] with { Flags = ReadFlexibleUInt(sub.Data, isBigEndian) };
                    break;
                case "DNAM" when game == BethesdaGame.Starfield && !seenActions && actors.Count > 0:
                    actors[^1] = actors[^1] with { BehaviourFlags = ReadFlexibleUInt(sub.Data, isBigEndian) };
                    break;
                case "FNAM" when flags is null:
                    flags = ReadFlexibleUInt(sub.Data, isBigEndian) ?? 0;
                    break;
                case "PNAM" when sub.Data.Length >= 4:
                    quest = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
            }
        }

        if (phase is not null)
        {
            phases.Add(phase.Build(phases.Count));
        }

        if (action is not null)
        {
            actions.Add(action.Build(actions.Count));
        }

        return new SceneRecord
        {
            Game = game,
            Actors = actors,
            FormId = formId,
            EditorId = string.IsNullOrEmpty(editorId) ? null : editorId,
            QuestFormId = quest is > 0 ? quest : null,
            Flags = flags ?? 0,
            Phases = phases,
            Actions = actions,
            IsBigEndian = isBigEndian
        };
    }

    /// <summary>
    ///     A Fallout 4 quest's alias names by alias id: each ALST, ALLS or ALCS id, then the first ALID name after it
    ///     (wbDefinitionsFO4 QUST aliases). The first name of an id wins.
    /// </summary>
    internal static Dictionary<int, string> ReadQuestAliases(IReadOnlyList<RawSubrecord> subrecords, bool isBigEndian,
        BethesdaGame game = BethesdaGame.Fallout4)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        var names = new Dictionary<int, string>();
        int? current = null;
        foreach (var sub in subrecords)
        {
            switch (sub.Signature)
            {
                case "ALCS" when game != BethesdaGame.Starfield && sub.Data.Length >= 4:
                case "ALST" or "ALLS" when sub.Data.Length >= 4:
                    current = BinaryUtils.ReadInt32(sub.Data, 0, isBigEndian);
                    break;
                case "ALED" when game == BethesdaGame.Starfield:
                    current = null;
                    break;
                case "ALID" when current is { } id:
                    var name = EsmStringUtils.ReadNullTermString(sub.Data);
                    if (name.Length > 0)
                    {
                        names.TryAdd(id, name);
                    }

                    if (game == BethesdaGame.Starfield)
                    {
                        current = null;
                    }

                    break;
            }
        }

        return names;
    }

    /// <summary>
    ///     Each scene with its actions' alias names from its quest's aliases (<see cref="ReadQuestAliases" />); a scene
    ///     whose quest is not in <paramref name="questAliases" /> keeps null names.
    /// </summary>
    internal static List<SceneRecord> WithAliasNames(IReadOnlyList<SceneRecord> scenes,
        IReadOnlyDictionary<uint, Dictionary<int, string>> questAliases)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(questAliases);
        var named = new List<SceneRecord>(scenes.Count);
        foreach (var scene in scenes)
        {
            if (scene.QuestFormId is not { } quest || !questAliases.TryGetValue(quest, out var aliases))
            {
                named.Add(scene);
                continue;
            }

            named.Add(scene with
            {
                Actors =
                [
                    .. scene.Actors.Select(actor => aliases.TryGetValue(actor.AliasId, out var name)
                        ? actor with { AliasName = name }
                        : actor)
                ],
                Actions =
                [
                    .. scene.Actions.Select(action => action.AliasId is { } id && aliases.TryGetValue(id, out var name)
                        ? action with { AliasName = name }
                        : action)
                ]
            });
        }

        return named;
    }

    /// <summary>
    ///     A flags field read whatever its stored width: one byte, two (or three) bytes, or four or more; null when
    ///     empty. The master stores the phase FNAM as two bytes (u16; all 217 phase FNAMs, the review's probe), which
    ///     a four-byte-only read misses.
    /// </summary>
    internal static uint? ReadFlexibleUInt(byte[] data, bool isBigEndian)
    {
        return data.Length switch
        {
            0 => null,
            1 => data[0],
            < 4 => BinaryUtils.ReadUInt16(data, 0, isBigEndian),
            _ => BinaryUtils.ReadUInt32(data, 0, isBigEndian)
        };
    }

    private static uint? ReadUInt(Dictionary<string, byte[]> fields, string signature, bool isBigEndian)
    {
        return fields.TryGetValue(signature, out var data) && data.Length >= 4
            ? BinaryUtils.ReadUInt32(data, 0, isBigEndian)
            : null;
    }

    private static int? ReadInt(Dictionary<string, byte[]> fields, string signature, bool isBigEndian)
    {
        return fields.TryGetValue(signature, out var data) && data.Length >= 4
            ? BinaryUtils.ReadInt32(data, 0, isBigEndian)
            : null;
    }

    private static float? ReadFloat(Dictionary<string, byte[]> fields, string signature, bool isBigEndian)
    {
        return fields.TryGetValue(signature, out var data) && data.Length >= 4
            ? BinaryUtils.ReadFloat(data, 0, isBigEndian)
            : null;
    }

    /// <summary>One phase while its subrecords are read.</summary>
    private sealed class PhaseBuilder
    {
        private readonly List<DialogueCondition> _completion = [];
        private readonly List<DialogueCondition> _start = [];
        private uint? _flags;
        private string? _name;
        private int _part;

        internal void Add(RawSubrecord sub, bool isBigEndian, BethesdaGame game)
        {
            switch (sub.Signature)
            {
                case "NAM0" when _name is null:
                    _name = EsmStringUtils.ReadNullTermString(sub.Data);
                    break;
                case "CTDA" when (game != BethesdaGame.Starfield || sub.Data.Length == 32) &&
                                 CtdaParser.TryDecode(sub.Data, isBigEndian, out var condition, out _):
                    (_part == 0 ? _start : _completion).Add(condition);
                    break;
                case "NEXT":
                    _part++;
                    break;
                case "FNAM" when _flags is null:
                    _flags = ReadFlexibleUInt(sub.Data, isBigEndian);
                    break;
            }
        }

        internal ScenePhase Build(int index)
        {
            return new ScenePhase
            {
                Index = index,
                Name = string.IsNullOrEmpty(_name) ? null : _name,
                StartConditions = _start,
                CompletionConditions = _completion,
                Flags = _flags ?? 0
            };
        }
    }

    /// <summary>One action while its subrecords are read: the first occurrence of each field, every LCEP.</summary>
    private sealed class ActionBuilder(ushort type, bool isBigEndian, BethesdaGame game)
    {
        private readonly Dictionary<string, byte[]> _fields = new(StringComparer.Ordinal);
        private readonly List<uint> _startScenes = [];
        private readonly List<StarfieldSceneChoice> _choices = [];
        private readonly List<Fallout76SceneChoice> _fallout76Choices = [];
        private bool _choiceOpen;

        internal void Add(RawSubrecord sub)
        {
            if (game == BethesdaGame.Fallout76 && sub.Signature is "ESCE" or "ESCS")
            {
                AddFallout76Choice(sub);
                return;
            }

            if (game == BethesdaGame.Starfield && type == 3)
            {
                if (sub.Signature == "ESCE")
                {
                    _choices.Add(new StarfieldSceneChoice { PlayerTopicFormId = ChoiceFormId(sub.Data) });
                    _choiceOpen = true;
                    return;
                }

                if (_choiceOpen)
                {
                    var choice = _choices[^1];
                    _choices[^1] = sub.Signature switch
                    {
                        "PPST" => choice with { PlayerSubtypeFormId = ChoiceFormId(sub.Data) },
                        "PNST" => choice with { NpcSubtypeFormId = ChoiceFormId(sub.Data) },
                        "PASP" => choice with { StartSceneFormId = ChoiceFormId(sub.Data) },
                        "PAPI" when sub.Data.Length == 4 =>
                            choice with { PhaseIndex = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian) },
                        "PAPN" => choice with { PhaseName = EsmStringUtils.ReadNullTermString(sub.Data) },
                        "ESCS" => choice with { NpcTopicFormId = ChoiceFormId(sub.Data) },
                        _ => choice
                    };
                    _choiceOpen = sub.Signature != "ESCS";
                }
            }

            if (sub.Signature == "LCEP" || (game == BethesdaGame.Starfield && type == 4 && sub.Signature == "STSC"))
            {
                if (sub.Data.Length >= 4)
                {
                    _startScenes.Add(BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian));
                }

                return;
            }

            _fields.TryAdd(sub.Signature, sub.Data);
        }

        /// <summary>An ESCE opens a choice and the ESCS after it closes it (12,541 pairs, no other order).</summary>
        private void AddFallout76Choice(RawSubrecord sub)
        {
            if (sub.Signature == "ESCE")
            {
                _fallout76Choices.Add(new Fallout76SceneChoice { ExitTopicFormId = ChoiceFormId(sub.Data) });
                _choiceOpen = true;
                return;
            }

            if (!_choiceOpen)
            {
                _fallout76Choices.Add(new Fallout76SceneChoice());
            }

            _fallout76Choices[^1] = _fallout76Choices[^1] with { ChoiceTopicFormId = ChoiceFormId(sub.Data) };
            _choiceOpen = false;
        }

        private uint? ChoiceFormId(byte[] data)
        {
            var id = data.Length == 4 ? BinaryUtils.ReadUInt32(data, 0, isBigEndian) : 0;
            return id == 0 ? null : id;
        }

        private static SceneActionType StarfieldType(ushort storedType) => storedType switch
        {
            <= 4 => (SceneActionType)storedType,
            5 => SceneActionType.Radio,
            6 => SceneActionType.Move,
            7 => SceneActionType.Camera,
            8 => SceneActionType.Effects,
            9 => SceneActionType.Animation,
            10 => SceneActionType.Timeline,
            _ => SceneActionType.Unknown
        };

        internal SceneAction Build(int index)
        {
            var topic = ReadUInt(_fields, "DATA", isBigEndian);
            return new SceneAction
            {
                Index = index,
                StoredIndex = ReadUInt(_fields, "INAM", isBigEndian),
                StoredType = type,
                Type = game == BethesdaGame.Starfield ? StarfieldType(type) : (SceneActionType)type,
                AliasId = ReadInt(_fields, "ALID", isBigEndian),
                StartPhase = ReadUInt(_fields, "SNAM", isBigEndian),
                EndPhase = ReadUInt(_fields, "ENAM", isBigEndian),
                Flags = ReadUInt(_fields, "FNAM", isBigEndian) ?? 0,
                TopicFormId = topic is > 0 && (game != BethesdaGame.Starfield || type is 0 or 5) ? topic : null,
                PlayerTopicFormIds = game == BethesdaGame.Starfield
                    ? []
                    : [.. PlayerSlots.Select(slot => ReadUInt(_fields, slot, isBigEndian) ?? 0)],
                NpcTopicFormIds = game == BethesdaGame.Starfield
                    ? []
                    : [.. NpcSlots.Select(slot => ReadUInt(_fields, slot, isBigEndian) ?? 0)],
                StarfieldChoices = _choices,
                Fallout76Choices = _fallout76Choices,
                DialogueTargetAliasId = ReadInt(_fields, "DTGT", isBigEndian),
                LoopMin = ReadFloat(_fields, "DMIN", isBigEndian),
                LoopMax = ReadFloat(_fields, "DMAX", isBigEndian),
                StartSceneFormIds = _startScenes
            };
        }
    }
}
