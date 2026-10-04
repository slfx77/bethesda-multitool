using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>One companion file an XnGine read loaded: the name it asked for, the occurrence that answered, and its bytes.</summary>
/// <param name="RequestedName">The source-native name the reader asked the resolver for (for example <c>TEXTURE.042</c>).</param>
/// <param name="Item">The occurrence the resolver returned; its reference is the companion's identity.</param>
/// <param name="Bytes">The whole file (a BSI entry decompressed).</param>
/// <param name="Sha256">The lowercase SHA-256 of <paramref name="Bytes" />.</param>
internal sealed record XnGineCompanionFile(string RequestedName, ModelSourceItem Item, byte[] Bytes, string Sha256)
{
    /// <summary>The companion's file name as the resolver spells it (the last segment of its reference path).</summary>
    public string FileName => Path.GetFileName(Item.Reference.Path);

    /// <summary>The companion's source identity, as a location records it.</summary>
    public string Identity => Item.Reference.ToString();
}
