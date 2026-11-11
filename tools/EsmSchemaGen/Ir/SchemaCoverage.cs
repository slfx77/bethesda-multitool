namespace EsmSchemaGen.Ir;

/// <summary>Finds unresolved members at every depth, retaining their record and subrecord context.</summary>
public static class SchemaCoverage
{
    /// <summary>
    ///     Enumerates unresolved struct, array and union members. Only <c>wbRecursive</c> within a
    ///     <c>VMAD</c> subrecord is documented opaque Starfield data (SF-SCHEMA SA-6); callers must opt in
    ///     to that exception. Other unknown members inside VMAD remain unresolved.
    /// </summary>
    public static IEnumerable<(string Path, UnknownMemberDef Member, bool DocumentedOpaque)> FindUnknownMembers(
        RecordDef record, bool allowOpaqueVmad = false)
    {
        foreach (var member in record.Members)
        {
            foreach (var occurrence in Walk(member, record.Signature, inVmad: false, allowOpaqueVmad))
            {
                yield return occurrence;
            }
        }
    }

    private static IEnumerable<(string Path, UnknownMemberDef Member, bool DocumentedOpaque)> Walk(
        MemberDef member, string parentPath, bool inVmad, bool allowOpaqueVmad)
    {
        var path = parentPath + "/" + (member.Signature ?? member.Name ?? member.GetType().Name);
        if (member.Signature is { } signature)
        {
            inVmad = signature == "VMAD";
        }

        if (member is UnknownMemberDef unknown)
        {
            yield return (path, unknown, allowOpaqueVmad && inVmad && unknown.CallName == "wbRecursive");
        }

        IEnumerable<MemberDef> children = member switch
        {
            StructDef structure => structure.Members,
            ArrayDef array => [array.Element],
            UnionDef union => union.Variants,
            _ => []
        };
        foreach (var child in children)
        {
            foreach (var occurrence in Walk(child, path, inVmad, allowOpaqueVmad))
            {
                yield return occurrence;
            }
        }
    }
}
