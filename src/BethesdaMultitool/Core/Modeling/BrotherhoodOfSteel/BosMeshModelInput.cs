using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>One object mesh section as both readers load it: its bytes, their SHA-256 and the document name.</summary>
/// <param name="Bytes">The section.</param>
/// <param name="Sha256">The lower-case hex SHA-256 of <paramref name="Bytes" />.</param>
/// <param name="Name">The document name: the entry's file name without its extension (<c>#2DB0C18B</c>).</param>
/// <param name="Provenance">The entry path and <paramref name="Sha256" />.</param>
internal sealed record BosMeshModelInput(byte[] Bytes, string Sha256, string Name, SceneSourceProvenance Provenance)
{
    /// <summary>
    ///     Checks that the item is the context's, the game option and the declared length, then reads the stream once
    ///     under <see cref="BosMeshModelFormat.MaximumSourceBytes" /> and hashes it.
    /// </summary>
    /// <exception cref="ArgumentException">The item is not the context's, or the game option names another game.</exception>
    /// <exception cref="NotSupportedException">The section is past the reader's budget.</exception>
    public static BosMeshModelInput Read(ModelSourceItem item, ModelReadContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        BosMeshModelFormat.RequireBrotherhoodOfSteel(context.AppOptions);
        if (item.Length > BosMeshModelFormat.MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The section declares {item.Length} bytes, more than the reader's {BosMeshModelFormat.MaximumSourceBytes}-byte budget."));
        }

        var bytes = ShadowkeyMeshModelReader.ReadBytes(context.Input, BosMeshModelFormat.MaximumSourceBytes,
            cancellationToken);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var stem = Path.GetFileNameWithoutExtension(item.Reference.Path);
        var name = stem.Length == 0 ? item.Reference.Path : stem;
        return new BosMeshModelInput(bytes, sha256, name, new SceneSourceProvenance(item.Reference.Path, sha256));
    }
}
