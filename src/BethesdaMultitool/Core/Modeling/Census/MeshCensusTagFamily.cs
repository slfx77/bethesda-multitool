namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The family a tag belongs to (plan sections 5 and 5.4): the unit the census marks undecidable for an item and the
///     static vocabulary lists as absent, and the unit an oracle comparison skips. A static NIF tag's family is its name
///     before the first <c>=</c> (<c>blend=ONE/ONE</c> is <c>blend</c>), except <c>normals=nonunit</c>, which has no
///     source in the reader's rows and is its own family; an animation tag's family is its <c>anim:</c> item kind
///     (<c>anim:key</c>, <c>anim:key:negTime</c>, <c>anim:tbc</c>, <c>anim:tbc:cneb</c>, ...); a cell dimension
///     (<c>cell:frames=128+</c>) is <c>cell:frames</c>; the other readers' value tags (<c>normalW:1</c>,
///     <c>probe:Tentative:afterVertexCount</c>) are their prefix, and their flags are themselves.
/// </summary>
internal static class MeshCensusTagFamily
{
    /// <summary>The prefix of every animation tag (the Python probe's <c>ANIMATION_TAG_PREFIX</c>).</summary>
    public const string AnimationPrefix = "anim:";

    /// <summary>The prefix of a cover-cell dimension tag of the gate-2 vocabularies.</summary>
    public const string CellPrefix = "cell:";

    /// <summary>The one static NIF tag whose family is the whole tag.</summary>
    public const string NonUnitNormals = "normals=nonunit";

    /// <summary>The family of a tag (see the type summary).</summary>
    /// <param name="tag">The tag text.</param>
    /// <returns>The family name.</returns>
    public static string Of(string tag)
    {
        ArgumentException.ThrowIfNullOrEmpty(tag);
        if (tag.StartsWith(AnimationPrefix, StringComparison.Ordinal))
        {
            return Animation(tag);
        }

        if (tag.StartsWith(CellPrefix, StringComparison.Ordinal))
        {
            var dimension = tag.IndexOf('=', CellPrefix.Length);
            return dimension < 0 ? tag : tag[..dimension];
        }

        if (string.Equals(tag, NonUnitNormals, StringComparison.Ordinal))
        {
            return NonUnitNormals;
        }

        var equals = tag.IndexOf('=');
        if (equals > 0)
        {
            return tag[..equals];
        }

        var colon = tag.IndexOf(':');
        if (colon > 0)
        {
            var head = tag[..colon];
            if (head is "normalW" or "tangentW" or "probe")
            {
                return head;
            }
        }

        return tag;
    }

    /// <summary>The family of an <c>anim:</c> tag: its item kind.</summary>
    private static string Animation(string tag)
    {
        var body = tag[AnimationPrefix.Length..];
        if (string.Equals(body, "key:negTime", StringComparison.Ordinal))
        {
            return AnimationPrefix + body;
        }

        var colon = body.IndexOf(':');
        var head = colon < 0 ? body : body[..colon];
        switch (head)
        {
            case "tbc":
                return body.EndsWith(":cneb", StringComparison.Ordinal) ? "anim:tbc:cneb" : "anim:tbc";
            case "quad":
                return "anim:quad:fneb";
            case "morph":
                return "anim:morph:embedded";
            case "seq" when colon > 0:
                var rest = body[(colon + 1)..];
                var end = rest.IndexOfAny(['=', ':']);
                return "anim:seq:" + (end < 0 ? rest : rest[..end]);
            default:
                return AnimationPrefix + head;
        }
    }
}
