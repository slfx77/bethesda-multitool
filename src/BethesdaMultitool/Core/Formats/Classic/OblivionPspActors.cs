using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     What an Oblivion PSP character is drawn from (<see cref="OblivionPspActorBody" />), as its template record
///     (<c>OPTM</c>) states it.
/// </summary>
/// <param name="Body">The body's model address, or null.</param>
/// <param name="BodySet">The set the body was found in, or null when it is the template's own model.</param>
/// <param name="Head">The head's model address, or null.</param>
/// <param name="HeadPart">The head part the template names, or null.</param>
/// <param name="UnavailableReason">Why there is no body, or null.</param>
internal sealed record OblivionPspActorModel(
    string? Body,
    string? BodySet,
    string? Head,
    string? HeadPart,
    string? UnavailableReason)
{
    /// <summary>The template's member, which holds its state list and any clips of its own; null when not stated.</summary>
    internal string? Member { get; init; }

    /// <summary>The member of the set it names for its animations, or null.</summary>
    internal string? AnimationMember { get; init; }
}

/// <summary>
///     The characters of an Oblivion PSP pack: one actor per template record (<c>OPTM</c>) that states a body or why it
///     has none (<see cref="OblivionPspActorBody" />), in record order.
/// </summary>
internal static class OblivionPspActors
{
    /// <summary>The OPTM field holding the body's model address.</summary>
    internal const string BodyField = "ActorBody";

    /// <summary>The OPTM field naming where the body comes from: <see cref="OwnModel" /> or the set's name.</summary>
    internal const string BodySourceField = "ActorBodySource";

    /// <summary>The OPTM field holding the body part name the template stores.</summary>
    internal const string BodyPartField = "ActorBodyPart";

    /// <summary>The OPTM field holding the head's model address.</summary>
    internal const string HeadField = "ActorHead";

    /// <summary>The OPTM field holding the head part name the template stores.</summary>
    internal const string HeadPartField = "ActorHeadPart";

    /// <summary>The OPTM field holding the set the template names for its animations.</summary>
    internal const string AnimationSetField = "ActorAnimationSet";

    /// <summary>The OPTM field holding the template's member name as the pack stores it.</summary>
    internal const string MemberField = "ActorMember";

    /// <summary>The OPTM field naming the member of the animation set.</summary>
    internal const string AnimationMemberField = "ActorAnimationMember";

    /// <summary>The OPTM field saying why the character has no body.</summary>
    internal const string UnavailableField = "ActorBodyUnavailable";

    /// <summary>The <see cref="BodySourceField" /> value of a template's own model.</summary>
    internal const string OwnModel = "own model";

    /// <summary>
    ///     The OPTM fields of a body, in order; empty for a template that is no character. A value that is null is left
    ///     out, never written as empty.
    /// </summary>
    /// <param name="body">The body, or null.</param>
    /// <returns>The fields.</returns>
    internal static IEnumerable<(string Field, string Value)> Fields(OblivionPspActorBody? body)
    {
        if (body is null)
        {
            yield break;
        }

        if (body.BodyAddress is { } address)
        {
            yield return (BodyField, address);
            yield return (BodySourceField, body.BodySet ?? OwnModel);
        }

        if (body.BodyPartName is { } bodyPart)
        {
            yield return (BodyPartField, bodyPart);
        }

        if (body.HeadAddress is { } head)
        {
            yield return (HeadField, head);
        }

        if (body.HeadPartName is { } headPart)
        {
            yield return (HeadPartField, headPart);
        }

        if (body.AnimationSet is { } animationSet)
        {
            yield return (AnimationSetField, animationSet);
        }

        if (body is { BodyAddress: not null, AnimationMember: { } animationMember })
        {
            yield return (AnimationMemberField, animationMember);
        }

        if (body is { BodyAddress: not null, Member: { } member })
        {
            yield return (MemberField, member);
        }

        if (body.UnavailableReason is { } reason)
        {
            yield return (UnavailableField, reason);
        }
    }

    /// <summary>The characters of a pack's records (see the type remarks).</summary>
    /// <param name="records">The pack's records; anything but a template record is ignored.</param>
    /// <param name="gameName">Label for the list.</param>
    /// <returns>The list.</returns>
    internal static ClassicActorList Build(IEnumerable<GenericEsmRecord> records, string gameName)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameName);
        var actors = new List<ClassicActor>();
        foreach (var record in records)
        {
            if (!string.Equals(record.RecordType, OblivionPspRecordSource.TemplateRecordType, StringComparison.Ordinal))
            {
                continue;
            }

            var fields = record.Fields;
            var body = fields.GetValueOrDefault(BodyField) as string;
            var reason = fields.GetValueOrDefault(UnavailableField) as string;
            if (body is null && reason is null)
            {
                continue;
            }

            var source = fields.GetValueOrDefault(BodySourceField) as string;
            var head = fields.GetValueOrDefault(HeadField) as string;
            var headPart = fields.GetValueOrDefault(HeadPartField) as string;
            var stats = new List<ClassicActorStat>
            {
                new("Body", body is null ? "none: " + reason : body + " (" + source + ")", true)
            };
            if (headPart is not null)
            {
                stats.Add(new ClassicActorStat("Head", head is null
                    ? headPart + ": not in set " + OblivionPspActorBody.HeadSet
                    : headPart + " (" + head + ")", true));
            }

            if (fields.GetValueOrDefault(AnimationSetField) is string animationSet)
            {
                stats.Add(new ClassicActorStat("Animation set", animationSet, true));
            }

            var bodySet = body is not null && !string.Equals(source, OwnModel, StringComparison.Ordinal) ? source : null;
            var editorId = record.EditorId ?? string.Empty;
            actors.Add(new ClassicActor(record.FormId, record.FullName ?? editorId, editorId, "Character", stats)
            {
                OblivionPspModel = new OblivionPspActorModel(body, bodySet, head, headPart, reason)
                {
                    Member = fields.GetValueOrDefault(MemberField) as string,
                    AnimationMember = fields.GetValueOrDefault(AnimationMemberField) as string
                }
            });
        }

        return new ClassicActorList(gameName, actors);
    }
}
