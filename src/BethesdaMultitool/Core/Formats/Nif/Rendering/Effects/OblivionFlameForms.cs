using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     The flame models a FlameNode can name: for each FormID the walker's character 9 can produce (0x1E..0x41,
///     <see cref="OblivionFlameNodeName.FormIdOf" />), the MODL of the winning STAT record at that FormID in the
///     selected load order (design OB-FIRE2 rule R3, stated approximation A-2).
///     <para>
///         Read (verifier F2, agreed part): 0x0046B250 is <c>NiTMap::GetAt(0x00B0613C, id)</c>, the global FormID map;
///         Oblivion.esm defines STAT 0x1E..0x27 (FlameNode0..9) with the ten <c>Fire\</c> models; the built-ins
///         0x28..0x32 (FlameNode10..20) are created model-less only when absent (0x0044C2B5..0x0044C33D), and a model
///         path of length 0 attaches nothing (0x004E2810). Stated: a record that is not a STAT, a missing record or an
///         empty MODL attaches nothing (the engine reads +0x28 of a GLOB, WRLD or SKIL form as a model there, which is
///         undefined: Open O-4). Measured (verify/esm.json): the retail table holds 12 entries, the ten fire statics,
///         0x34 XMarkerHeading and 0x3B XMarker.
///     </para>
///     <para>
///         Winner rule: a merged <see cref="RecordCollection" /> holds one STAT per FormID (MergeWith keeps the
///         overlay's record); when a collection holds several, the last one in list order wins, which is the
///         load-order append order.
///     </para>
/// </summary>
internal sealed class OblivionFlameForms
{
    /// <summary>The lowest FormID character 9 can select ('0').</summary>
    public const uint FirstFormId = 0x1E;

    /// <summary>The highest FormID character 9 can select ('z').</summary>
    public const uint LastFormId = 0x41;

    private readonly SortedDictionary<uint, string> _models;

    /// <summary>Creates a table from FormID to model path; each path is normalized to its archive key.</summary>
    /// <param name="models">FormID to authored or normalized model path; FormIDs outside 0x1E..0x41 are ignored.</param>
    internal OblivionFlameForms(IReadOnlyDictionary<uint, string> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        _models = new SortedDictionary<uint, string>();
        foreach (var (formId, path) in models)
        {
            if (formId is >= FirstFormId and <= LastFormId && !string.IsNullOrWhiteSpace(path))
            {
                _models[formId] = ReferenceModelPath.Normalize(path);
            }
        }
    }

    /// <summary>The number of FormIDs with a flame model.</summary>
    public int Count => _models.Count;

    /// <summary>FormID to normalized model path, in FormID order.</summary>
    public IReadOnlyDictionary<uint, string> Models => _models;

    /// <summary>Builds the table from the winning STAT records, or null when no FormID in range has a model.</summary>
    /// <param name="records">The selected (merged) record view; only an Oblivion caller asks.</param>
    /// <returns>The table, or null.</returns>
    public static OblivionFlameForms? Build(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var models = new Dictionary<uint, string>();
        foreach (var record in records.Statics)
        {
            if (record.FormId is < FirstFormId or > LastFormId)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(record.ModelPath))
            {
                // A later empty MODL wins over an earlier model: the winner attaches nothing.
                models.Remove(record.FormId);
            }
            else
            {
                models[record.FormId] = record.ModelPath;
            }
        }

        return models.Count == 0 ? null : new OblivionFlameForms(models);
    }

    /// <summary>The normalized model path of the flame STAT at <paramref name="formId" />.</summary>
    /// <param name="formId">A FormID from <see cref="OblivionFlameNodeName.FormIdOf" />.</param>
    /// <param name="modelPath">The archive-keyed path when found.</param>
    /// <returns>True when the FormID has a flame model.</returns>
    public bool TryGetModel(uint formId, [NotNullWhen(true)] out string? modelPath)
    {
        return _models.TryGetValue(formId, out modelPath);
    }

    /// <summary>
    ///     A content identity of the table for the persistent decoded-mesh key: SHA-256 (first 16 hex characters) over
    ///     the (FormID, path, source identity) triples in FormID order, so a changed flame record or a changed flame
    ///     NIF re-decodes every host.
    /// </summary>
    /// <param name="sourceIdentity">The mesh source's identity of one path (the archive or loose file that wins it).</param>
    /// <returns>Sixteen lowercase hex characters.</returns>
    public string Identity(Func<string, string> sourceIdentity)
    {
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var text = new StringBuilder();
        foreach (var (formId, path) in _models)
        {
            text.Append(formId.ToString("X8", CultureInfo.InvariantCulture)).Append('\t')
                .Append(path.ToLowerInvariant()).Append('\t')
                .Append(sourceIdentity(path)).Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        return Convert.ToHexStringLower(hash)[..16];
    }
}
