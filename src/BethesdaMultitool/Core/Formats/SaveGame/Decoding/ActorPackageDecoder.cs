using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the AI package that an actor follows and how far the actor is with it (ActorPackage::SaveGame).
/// </summary>
internal static class ActorPackageDecoder
{
    private const byte None = 0xFF;
    private const uint FirstCreatedRecord = 0xFF000000;

    private static readonly FieldLayout Package = new("", "Package:r");
    private static readonly FieldLayout CreatedType = new("", "CreatedType:b");
    private static readonly FieldLayout DataType = new("", "ProgressType:b");
    private static readonly FieldLayout Common = new("", "Procedure:n StartTime:f Flags:x Target:r");

    private static readonly FieldLayout Escort = new("Escort.", "Package:r");
    private static readonly FieldLayout Guard = new("Guard.", "State:n Timer:f Warnings:n WarnedActor:r");

    private static readonly FieldLayout Patrol = new("Patrol.",
        "State:n TimeAtPoint:f CurrentPoint:n Forward:b Circular:b LoopIndex:n Package:r");

    private static readonly FieldLayout SandBox = new("Sandbox.",
        """
        State:n Procedure:n ProcedureDuration:f LastChange:f TotalTime:f NextLocationChange:n ProcedureDurationAgain:f
        NextWorldScan:n PickNewProcedure:b Food:b Chair:b Bed:b IdleMarkers:n TargetMarker:b TargetChangedAgo:n
        StartDay:n StartHour:f ActivityDuration:f Activity:n ProcedureWeights:s Location:r Target:r PreviousTarget:r
        """);

    /// <summary>
    ///     Reads one package. False when the data cannot be followed any further: a package that the game made during
    ///     play carries its whole definition, which is not read.
    /// </summary>
    internal static bool Read(ref FormDataReader r, DecodedFormData result, string name)
    {
        if (!r.HasData(3))
        {
            return true;
        }

        var start = r.Position;
        var parts = new DecodedFormData();
        Package.Read(ref r, parts);
        var package = (SaveRefId)parts.Fields[0].Value!;
        var complete = package.IsNull || ReadState(ref r, parts, package.ResolveFormId(r.FormIdArray));
        var text = package.IsNull ? "null" : package.ToString();
        result.Fields.Add(new DecodedField
        {
            Name = name,
            Value = package,
            DisplayValue = complete ? text : $"{text}, made during play (its definition is not read)",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = package.IsNull ? null : parts.Fields
        });
        return complete;
    }

    private static bool ReadState(ref FormDataReader r, DecodedFormData parts, uint package)
    {
        if (package >= FirstCreatedRecord && ReadType(ref r, parts, CreatedType) != None)
        {
            return false;
        }

        ReadProgress(ref r, parts);
        Common.Read(ref r, parts);
        return true;
    }

    /// <summary>Reads how far an actor is with a package: the kind of package (FF for none), then its own data.</summary>
    internal static void ReadProgress(ref FormDataReader r, DecodedFormData parts)
    {
        // The numbers of ActorPackageData::CreateActorPackageData. 16 (use weapon) is the last one; it writes nothing.
        switch (ReadType(ref r, parts, DataType))
        {
            case 2:
                Escort.Read(ref r, parts);
                FieldLayout.ReadList(ref r, parts, "Escort.Actors", "r");
                break;
            case 12:
                SandBox.Read(ref r, parts);
                FieldLayout.ReadList(ref r, parts, "Sandbox.Choices", "nnnr");
                break;
            case 13:
                Patrol.Read(ref r, parts);
                FieldLayout.ReadList(ref r, parts, "Patrol.Points", "r");
                break;
            case 14:
                Guard.Read(ref r, parts);
                break;
        }
    }

    private static byte ReadType(ref FormDataReader r, DecodedFormData parts, FieldLayout layout)
    {
        var type = r.HasData(1) ? r.PeekByte() : None;
        layout.Read(ref r, parts);
        return type;
    }
}
